import os
import sys
import json
import re
from pathlib import Path
import numpy as np
import cv2
import pypdfium2 as pdfium
from PIL import Image

os.environ["FLAGS_enable_pir_api"] = "0"
os.environ["FLAGS_enable_pir_in_executor"] = "0"
os.environ["PADDLE_PDX_DISABLE_MODEL_SOURCE_CHECK"] = "True"

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
if hasattr(sys.stderr, "reconfigure"):
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")


def clean_xml_text(text: str) -> str:
    text = re.sub(r"[\x00-\x08\x0B\x0C\x0E-\x1F]", "", text or "")
    replacements = {
        "&": "&amp;",
        "<": "&lt;",
        ">": "&gt;",
        '"': "&quot;",
        "“": '"',
        "”": '"',
        "’": "'",
        "‘": "'",
        "–": "-",
        "—": "-",
        "\ufffd": "-",
    }
    for k, v in replacements.items():
        text = text.replace(k, v)
    return text


def render_page_bgr(page, target_w=None, target_h=None, scale=1.5):
    if target_w and target_h:
        pw, ph = page.get_size()
        s = target_w / max(pw, 1)
        pil_img = page.render(scale=s).to_pil().convert("RGB")
        if pil_img.size != (target_w, target_h):
            pil_img = pil_img.resize((target_w, target_h), Image.BILINEAR)
    else:
        pil_img = page.render(scale=scale).to_pil().convert("RGB")
    arr = np.array(pil_img)
    return cv2.cvtColor(arr, cv2.COLOR_RGB2BGR), pil_img


def run_paddle_ocr_on_pages(pdf, scale=1.2, lang="en", dual_col=False):
    from paddleocr import PaddleOCR

    lang_norm = (lang or "en").lower()
    is_multi = lang_norm == "multi"
    paddle_lang = {
        "ar": "ar",
        "zh": "ch",
        "ch": "ch",
        "ms": "en",
        "en": "en",
        "multi": "ch",
    }.get(lang_norm, "en")

    def make_ocr(code):
        return PaddleOCR(
            lang=code,
            use_doc_orientation_classify=False,
            use_doc_unwarping=False,
            use_textline_orientation=False,
            enable_mkldnn=False,
            cpu_threads=4,
        )

    ocr = make_ocr(paddle_lang)
    ocr_ar = make_ocr("ar") if is_multi else None

    temp_dir = Path("D:/temp")
    temp_dir.mkdir(parents=True, exist_ok=True)
    pages_data = []

    def parse_paddle_results(results, x_offset=0):
        slice_lines = []
        slice_words = []
        for res in results:
            data = getattr(res, "json", None)
            if callable(data):
                data = data()
            if isinstance(data, dict) and "res" in data:
                data = data["res"]
            if not isinstance(data, dict):
                continue

            rec_texts = data.get("rec_texts", []) or []
            dt_polys = data.get("dt_polys", []) or data.get("rec_polys", []) or []
            for idx, txt in enumerate(rec_texts):
                t = str(txt).strip()
                if not t:
                    continue
                slice_lines.append(t)
                if idx < len(dt_polys):
                    poly = dt_polys[idx]
                    xs = [int(pt[0]) + x_offset for pt in poly]
                    ys = [int(pt[1]) for pt in poly]
                    slice_words.append({
                        "Text": t,
                        "X1": min(xs), "Y1": min(ys),
                        "X2": max(xs), "Y2": max(ys),
                    })
        return slice_lines, slice_words

    def ocr_pil_slice(pil_slice, suffix, x_offset=0):
        tmp_img = temp_dir / f"scan_paddle_{suffix}_{os.getpid()}.jpg"
        pil_slice.save(str(tmp_img), "JPEG")
        try:
            results = ocr.predict(input=str(tmp_img))
            slice_lines, slice_words = parse_paddle_results(results, x_offset)
            if ocr_ar is not None:
                ar_results = ocr_ar.predict(input=str(tmp_img))
                ar_lines, ar_words = parse_paddle_results(ar_results, x_offset)
                # Keep Arabic-script lines detected by the dedicated Arabic model
                existing_boxes = [(w["Y1"], w["Y2"]) for w in slice_words]
                for i_ar, ln in enumerate(ar_lines):
                    if re.search(r"[\u0600-\u06FF\u0750-\u077F\uFB50-\uFDFF\uFE70-\uFEFF]", ln):
                        slice_lines.append(ln)
                        if i_ar < len(ar_words):
                            w_ar = ar_words[i_ar]
                            if not any(abs(w_ar["Y1"] - y1) <= 8 for y1, _ in existing_boxes):
                                slice_words.append(w_ar)
        finally:
            try:
                tmp_img.unlink()
            except Exception:
                pass
        return slice_lines, slice_words

    for p_idx in range(len(pdf)):
        page = pdf[p_idx]
        pil_img = page.render(scale=scale).to_pil().convert("RGB")
        w, h = pil_img.size

        if dual_col and w > 40:
            mid = w // 2
            left_lines, left_words = ocr_pil_slice(pil_img.crop((0, 0, mid, h)), f"p{p_idx+1}_L", 0)
            right_lines, right_words = ocr_pil_slice(pil_img.crop((mid, 0, w, h)), f"p{p_idx+1}_R", mid)
            lines = left_lines + right_lines
            words = left_words + right_words
        else:
            lines, words = ocr_pil_slice(pil_img, f"p{p_idx+1}", 0)

        pages_data.append({
            "PageNumber": p_idx + 1,
            "Width": w,
            "Height": h,
            "Lines": lines,
            "Words": words,
        })

    return pages_data


def detect_table_grids(bgr_img):
    """Uses OpenCV morphological line detection to locate grid tables and cells."""
    gray = cv2.cvtColor(bgr_img, cv2.COLOR_BGR2GRAY)
    h_img, w_img = gray.shape
    thresh = cv2.adaptiveThreshold(~gray, 255, cv2.ADAPTIVE_THRESH_MEAN_C, cv2.THRESH_BINARY, 15, -2)

    h_kernel_len = max(25, w_img // 25)
    v_kernel_len = max(25, h_img // 25)

    horiz_kernel = cv2.getStructuringElement(cv2.MORPH_RECT, (h_kernel_len, 1))
    vert_kernel = cv2.getStructuringElement(cv2.MORPH_RECT, (1, v_kernel_len))

    horiz_lines = cv2.dilate(cv2.erode(thresh, horiz_kernel, iterations=1), horiz_kernel, iterations=2)
    vert_lines = cv2.dilate(cv2.erode(thresh, vert_kernel, iterations=1), vert_kernel, iterations=2)

    grid = cv2.add(horiz_lines, vert_lines)
    contours, _ = cv2.findContours(grid, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)

    tables = []
    for cnt in contours:
        x, y, w, h = cv2.boundingRect(cnt)
        if w < w_img * 0.25 or h < 50:
            continue

        roi_h = horiz_lines[y:y+h, x:x+w]
        roi_v = vert_lines[y:y+h, x:x+w]

        h_proj = np.where(np.sum(roi_h > 0, axis=1) > w * 0.35)[0]
        v_proj = np.where(np.sum(roi_v > 0, axis=0) > h * 0.35)[0]

        y_lines = cluster_coords(h_proj, gap=8)
        x_lines = cluster_coords(v_proj, gap=8)

        if len(y_lines) >= 2 and len(x_lines) >= 2:
            rows = []
            for r in range(len(y_lines) - 1):
                row_cells = []
                for c in range(len(x_lines) - 1):
                    row_cells.append((
                        x + x_lines[c],
                        y + y_lines[r],
                        x + x_lines[c + 1],
                        y + y_lines[r + 1],
                    ))
                rows.append(row_cells)
            tables.append({
                "bbox": (x, y, x + w, y + h),
                "rows": rows,
            })

    tables.sort(key=lambda t: t["bbox"][1])
    return tables


def cluster_coords(coords, gap=8):
    if len(coords) == 0:
        return []
    groups = [[int(coords[0])]]
    for c in coords[1:]:
        if int(c) - groups[-1][-1] <= gap:
            groups[-1].append(int(c))
        else:
            groups.append([int(c)])
    return [int(sum(g) / len(g)) for g in groups]


def words_in_box(words, box, pad=4):
    bx1, by1, bx2, by2 = box
    matched = []
    for w in words:
        cx = (w["X1"] + w["X2"]) / 2.0
        cy = (w["Y1"] + w["Y2"]) / 2.0
        if (bx1 - pad) <= cx <= (bx2 + pad) and (by1 - pad) <= cy <= (by2 + pad):
            matched.append(w)
    matched.sort(key=lambda w: (round(w["Y1"] / 12.0), w["X1"]))
    return " ".join(w["Text"] for w in matched).strip()


def detect_borderless_tables(words, page_w):
    """Fallback detector for borderless scanned tables aligned into >= 2 vertical columns."""
    if not words or page_w <= 0:
        return []

    sorted_w = sorted(words, key=lambda w: (w["Y1"], w["X1"]))
    rows = []
    cur = [sorted_w[0]]
    for w in sorted_w[1:]:
        if abs(w["Y1"] - cur[-1]["Y1"]) <= 10:
            cur.append(w)
        else:
            cur.sort(key=lambda x: x["X1"])
            rows.append(cur)
            cur = [w]
    if cur:
        cur.sort(key=lambda x: x["X1"])
        rows.append(cur)

    col_gap = max(24.0, page_w * 0.035)
    row_cells_list = []
    for r in rows:
        cells = [[r[0]]]
        for w in r[1:]:
            if w["X1"] - cells[-1][-1]["X2"] >= col_gap:
                cells.append([w])
            else:
                cells[-1].append(w)
        row_cells_list.append(cells)

    tables_html = []
    i = 0
    while i < len(row_cells_list):
        if len(row_cells_list[i]) >= 2:
            j = i
            col_counts = []
            while j < len(row_cells_list) and len(row_cells_list[j]) >= 2:
                col_counts.append(len(row_cells_list[j]))
                j += 1
            if (j - i) >= 3:
                max_cols = max(col_counts)
                lines = ['<table border="1" cellspacing="0" cellpadding="4">']
                for r_idx in range(i, j):
                    tag = "th" if r_idx == i else "td"
                    lines.append("  <tr>")
                    cells = row_cells_list[r_idx]
                    for c_idx in range(max_cols):
                        txt = " ".join(w["Text"] for w in cells[c_idx]) if c_idx < len(cells) else ""
                        lines.append(f"    <{tag}>{clean_xml_text(txt)}</{tag}>")
                    lines.append("  </tr>")
                lines.append("</table>")
                tables_html.append("\n".join(lines))
            i = j
        else:
            i += 1

    return tables_html


def table_to_html(table, words):
    lines = ['<table border="1" cellspacing="0" cellpadding="4">']
    for r_idx, row in enumerate(table["rows"]):
        lines.append("  <tr>")
        tag = "th" if r_idx == 0 else "td"
        for cell_box in row:
            cell_txt = clean_xml_text(words_in_box(words, cell_box))
            lines.append(f"    <{tag}>{cell_txt}</{tag}>")
        lines.append("  </tr>")
    lines.append("</table>")
    return "\n".join(lines)


def detect_figure_boxes(bgr_img, words):
    """Detects non-text graphical chart/diagram regions on a scanned page."""
    gray = cv2.cvtColor(bgr_img, cv2.COLOR_BGR2GRAY)
    h_img, w_img = gray.shape
    _, inv = cv2.threshold(gray, 235, 255, cv2.THRESH_BINARY_INV)

    # Mask out OCR word regions so text lines are not mistaken for figures
    for w in words:
        x1 = max(0, w["X1"] - 6)
        y1 = max(0, w["Y1"] - 6)
        x2 = min(w_img, w["X2"] + 6)
        y2 = min(h_img, w["Y2"] + 6)
        inv[y1:y2, x1:x2] = 0

    kernel = cv2.getStructuringElement(cv2.MORPH_RECT, (18, 18))
    closed = cv2.morphologyEx(inv, cv2.MORPH_CLOSE, kernel)
    contours, _ = cv2.findContours(closed, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)

    figures = []
    for cnt in contours:
        x, y, w, h = cv2.boundingRect(cnt)
        # Skip thin divider lines, page edges, and full-page frames
        if w < 90 or h < 70:
            continue
        if w >= w_img * 0.92 and h >= h_img * 0.88:
            continue
        if h <= 14 or w <= 14:
            continue
        # Skip full-width header/footer banners (e.g. top 18% or bottom 12% of page)
        if w >= w_img * 0.75 and (y + h <= h_img * 0.18 or y >= h_img * 0.88):
            continue
        figures.append((x, y, x + w, y + h))

    figures.sort(key=lambda b: b[1])
    return figures


def find_column_gutter(words, page_w):
    """Finds the vertical whitespace gutter near the center of the page."""
    if not words or page_w <= 0:
        return page_w / 2.0
    bins = max(20, int(page_w // 8))
    hist = [0] * bins
    for w in words:
        x1 = max(0, min(bins - 1, int(w["X1"] / page_w * bins)))
        x2 = max(0, min(bins - 1, int(w["X2"] / page_w * bins)))
        for b in range(x1, x2 + 1):
            hist[b] += 1
    lo = int(bins * 0.38)
    hi = int(bins * 0.62)
    best_b = bins // 2
    best_val = 10**9
    for b in range(lo, hi + 1):
        if hist[b] < best_val:
            best_val = hist[b]
            best_b = b
    return (best_b + 0.5) / bins * page_w


def looks_like_dual_column(words, page_w):
    """Returns True when words form two distinct Left & Right columns around a center gutter."""
    if not words or page_w <= 0 or len(words) < 12:
        return False
    mid = find_column_gutter(words, page_w)
    margin = page_w * 0.03
    left_words = [w for w in words if w["X2"] < mid - margin * 0.3]
    right_words = [w for w in words if w["X1"] > mid + margin * 0.3]
    crossing = [w for w in words if w["X1"] < mid - 4 and w["X2"] > mid + 4]
    if len(left_words) < 6 or len(right_words) < 6:
        return False
    if len(crossing) / max(1, len(words)) > 0.12:
        return False
    return True


def should_split_dual_column(page_data, dual_col_mode):
    if not page_data.get("Words"):
        return False
    if dual_col_mode == "true":
        return True
    if dual_col_mode == "false":
        return False
    return looks_like_dual_column(page_data["Words"], page_data["Width"])


def split_dual_column_lines(words, page_w):
    """Splits words into Left column then Right column for bilingual scanned pages."""
    mid = find_column_gutter(words, page_w)
    left_words = [w for w in words if (w["X1"] + w["X2"]) / 2.0 < mid]
    right_words = [w for w in words if (w["X1"] + w["X2"]) / 2.0 >= mid]

    def group_lines(wlist):
        if not wlist:
            return []
        wlist.sort(key=lambda w: (w["Y1"], w["X1"]))
        lines = []
        cur = [wlist[0]]
        for w in wlist[1:]:
            if abs(w["Y1"] - cur[-1]["Y1"]) <= 12:
                cur.append(w)
            else:
                cur.sort(key=lambda x: x["X1"])
                lines.append(" ".join(x["Text"] for x in cur))
                cur = [w]
        if cur:
            cur.sort(key=lambda x: x["X1"])
            lines.append(" ".join(x["Text"] for x in cur))
        return lines

    return group_lines(left_words), group_lines(right_words)


def extract_form_xml(pages_data, root_tag, pdf=None, dual_col_mode="false"):
    xml = [f"<{root_tag}>", '  <TYPE>SCANNED_FORM</TYPE>']
    form_count = 0
    table_count = 0
    page_stats = []

    for p in pages_data:
        pnum = p["PageNumber"]
        if should_split_dual_column(p, dual_col_mode):
            l_lines, r_lines = split_dual_column_lines(p["Words"], p["Width"])
            lines = l_lines + r_lines
        else:
            lines = p["Lines"]
        fields = []
        checkboxes = []
        signatures = []
        body_lines = []

        for l in lines:
            # Checkboxes like [ ] or [x] or ( ) or ☐ / ☑
            cb_m = re.match(r"^(\[[ xX✓✔]?\]|☐|☑|□|■)\s*(.+)$", l)
            if cb_m:
                checked = "true" if any(ch in cb_m.group(1) for ch in ("x", "X", "✓", "✔", "☑", "■")) else "false"
                checkboxes.append((checked, cb_m.group(2).strip()))
                continue

            # Signature / official stamp blocks
            if re.search(r"(\b(Tandatangan|Signature|Cop\s*Rasmi|Official\s*Stamp|Disahkan\s*oleh|Witness)\b|التوقيع|签名|签章)", l, re.IGNORECASE):
                signatures.append(l)
                continue

            # Key : Value or Key ： Value (supports Latin, Malay, Arabic, Chinese)
            kv_m = re.match(r"^([\w\u0600-\u06FF\u4E00-\u9FFF\s/().,'-]{1,60})\s*[:：]\s*(.*)$", l)
            if kv_m:
                fields.append((kv_m.group(1).strip(), kv_m.group(2).strip()))
                continue

            blank_m = re.match(r"^([\w\u0600-\u06FF\u4E00-\u9FFF\s/().,'-]{1,60})\s*(?:_{3,}|\.{4,})(.*)$", l)
            if blank_m:
                fields.append((blank_m.group(1).strip(), blank_m.group(2).strip()))
                continue

            body_lines.append(l)

        is_form_header = any(
            re.search(r"(\b(BORANG|FORM|PERMOHONAN|APPLICATION|No\.\s*\d+)\b|نموذج|استمارة|表格|申请表)", l, re.IGNORECASE)
            for l in lines[:8]
        )
        page_tables = []
        if pdf is not None:
            bgr, _ = render_page_bgr(pdf[p["PageNumber"] - 1], target_w=p["Width"], target_h=p["Height"])
            for t in detect_table_grids(bgr):
                page_tables.append(table_to_html(t, p["Words"]))
                table_count += 1
        if not page_tables and p.get("Words"):
            for html_tbl in detect_borderless_tables(p["Words"], p["Width"]):
                page_tables.append(html_tbl)
                table_count += 1

        if is_form_header or fields or checkboxes or signatures or page_tables:
            form_count += 1

        xml.append(f'  <PAGE number="{pnum}">')
        xml.append("    <FORM>")
        for l in body_lines[:3]:
            if re.search(r"(\b(BORANG|FORM|No\.\s*\d+)\b|نموذج|استمارة|表格|申请表)", l, re.IGNORECASE):
                xml.append(f"      <FORMNO>{clean_xml_text(l)}</FORMNO>")
            else:
                xml.append(f"      <HEAD>{clean_xml_text(l)}</HEAD>")
        for tbl_html in page_tables:
            xml.append(tbl_html)
        for lbl, val in fields:
            xml.append(f'      <FIELD label="{clean_xml_text(lbl)}">{clean_xml_text(val)}</FIELD>')
        for chk, lbl in checkboxes:
            xml.append(f'      <CHECKBOX checked="{chk}">{clean_xml_text(lbl)}</CHECKBOX>')
        for sig in signatures:
            xml.append(f"      <SIGNATURE>{clean_xml_text(sig)}</SIGNATURE>")
        for l in body_lines[3:]:
            xml.append(f"      <p>{clean_xml_text(l)}</p>")
        xml.append("    </FORM>")
        xml.append("  </PAGE>")
        page_stats.append(f"Page {pnum}: {len(fields)} fields, {len(checkboxes)} checkboxes, {len(page_tables)} tables")

    xml.append(f"</{root_tag}>")
    return "\n".join(xml), form_count, table_count, page_stats


def auto_detect_type(pdf, pages_data):
    checks = []
    if not pages_data:
        return "only_text", checks

    sample_joined = "\n".join("\n".join(p["Lines"]) for p in pages_data[:3])
    p1 = pages_data[0]
    bgr, _ = render_page_bgr(pdf[0], target_w=p1["Width"], target_h=p1["Height"])

    is_act = bool(re.search(r"\b(LAWS\s+OF\s+MALAYSIA|UNDANG-UNDANG\s+MALAYSIA|ARRANGEMENT\s+OF\s+SECTIONS)\b", sample_joined, re.IGNORECASE))
    checks.append({"code": "principal_act", "name": "Principal Act", "matched": is_act, "detail": "Matched Laws of Malaysia / Arrangement of Sections" if is_act else "No Principal Act cover found"})
    if is_act:
        return "principal_act", checks

    is_pua = bool(re.search(r"P\.?\s*U\.?\s*\(A\)", sample_joined, re.IGNORECASE))
    checks.append({"code": "pu_a", "name": "PU(A)", "matched": is_pua, "detail": "Matched P.U. (A) gazette heading" if is_pua else "No P.U. (A) heading found"})
    if is_pua:
        return "pu_a", checks

    is_pub = bool(re.search(r"P\.?\s*U\.?\s*\(B\)", sample_joined, re.IGNORECASE))
    checks.append({"code": "pu_b", "name": "PU(B)", "matched": is_pub, "detail": "Matched P.U. (B) gazette heading" if is_pub else "No P.U. (B) heading found"})
    if is_pub:
        return "pu_b", checks

    is_form = bool(
        re.search(r"(\b(BORANG|FORM|PERMOHONAN|APPLICATION|No\.\s*\d+)\b|نموذج|استمارة|表格|申请表)", sample_joined, re.IGNORECASE)
        and re.search(r"_{3,}|\.{4,}|[:：]\s*|\[[ xX]?\]|☐|□", sample_joined)
    )
    checks.append({"code": "forms", "name": "Forms", "matched": is_form, "detail": "Matched Form header + blanks/checkboxes" if is_form else "No Form markers found"})
    if is_form:
        return "forms", checks

    has_figs = bool(detect_figure_boxes(bgr, p1["Words"]))
    checks.append({"code": "images", "name": "Image with Article", "matched": has_figs, "detail": "Detected embedded figure/chart regions" if has_figs else "No figure regions detected"})
    if has_figs:
        return "images", checks

    checks.append({"code": "only_text", "name": "Article (Only Text)", "matched": True, "detail": "Fallback to Article OCR text extraction"})
    return "only_text", checks


def main():
    if len(sys.argv) < 6:
        print("Usage: scanned_pdf_processor.py <pdf> <output_dir> <scan_type> <mode> <dual_col> [ocr_json]", file=sys.stderr)
        return 1

    pdf_path = Path(sys.argv[1]).resolve()
    output_dir = Path(sys.argv[2]).resolve()
    scan_type = sys.argv[3].lower()
    mode = sys.argv[4].lower()
    dual_col_arg = sys.argv[5].lower()
    dual_col_mode = dual_col_arg if dual_col_arg in ("true", "false", "auto") else "false"
    dual_col = dual_col_mode == "true"
    ocr_json_path = sys.argv[6] if len(sys.argv) > 6 and sys.argv[6].lower() != "none" else ""
    language = sys.argv[7].lower() if len(sys.argv) > 7 else "en"

    cases_dir = output_dir / "cases"
    cases_dir.mkdir(parents=True, exist_ok=True)
    casesxml_dir = output_dir / "casesxml"
    casesxml_dir.mkdir(parents=True, exist_ok=True)

    base_name = pdf_path.stem
    root_tag = re.sub(r"[^A-Za-z0-9_]", "_", base_name)
    if not root_tag or root_tag[0].isdigit():
        root_tag = f"doc_{root_tag}"

    pdf = pdfium.PdfDocument(str(pdf_path))
    total_pages = len(pdf)

    if mode == "paddle":
        pages_data = run_paddle_ocr_on_pages(pdf, scale=1.2, lang=language, dual_col=dual_col)
        engine_name = f"PaddleOCR ({language.upper()} Deep Neural Network)"
    else:
        with open(ocr_json_path, "r", encoding="utf-8-sig") as f:
            pages_data = json.load(f)
        engine_name = "Tesseract Native C++ Engine"

    if scan_type == "auto":
        detected_type, parser_checks = auto_detect_type(pdf, pages_data)
    else:
        detected_type = scan_type
        parser_checks = [{"code": scan_type, "name": scan_type.upper(), "matched": True, "detail": "Explicitly selected by user"}]

    images_out = []
    tables_html_per_page = {}
    total_tables = 0
    total_forms = 0
    page_stats = []
    xml_content = ""

    if detected_type in ("tables", "pu_a", "pu_b"):
        xml_lines = [f"<{root_tag}>", "  <TYPE>SCANNED_TABLES</TYPE>"]
        for idx, p in enumerate(pages_data):
            pnum = p["PageNumber"]
            bgr, _ = render_page_bgr(pdf[idx], target_w=p["Width"], target_h=p["Height"])
            tables = detect_table_grids(bgr)
            page_tables = []
            for t in tables:
                html_tbl = table_to_html(t, p["Words"])
                page_tables.append(html_tbl)
                total_tables += 1
            if not page_tables and p.get("Words"):
                for html_tbl in detect_borderless_tables(p["Words"], p["Width"]):
                    page_tables.append(html_tbl)
                    total_tables += 1
            tables_html_per_page[str(pnum)] = page_tables

            xml_lines.append(f'  <PAGE number="{pnum}">')
            for html_tbl in page_tables:
                xml_lines.append(html_tbl)
            if should_split_dual_column(p, dual_col_mode):
                left_lines, right_lines = split_dual_column_lines(p["Words"], p["Width"])
                xml_lines.append("    <LEFT_SECTION>")
                for l in left_lines:
                    xml_lines.append(f"      <p>{clean_xml_text(l)}</p>")
                xml_lines.append("    </LEFT_SECTION>")
                xml_lines.append("    <RIGHT_SECTION>")
                for l in right_lines:
                    xml_lines.append(f"      <p>{clean_xml_text(l)}</p>")
                xml_lines.append("    </RIGHT_SECTION>")
            else:
                for l in p["Lines"]:
                    xml_lines.append(f"    <p>{clean_xml_text(l)}</p>")
            xml_lines.append("  </PAGE>")
            page_stats.append(f"Page {pnum}: {len(page_tables)} tables, {len(p['Lines'])} lines")
        xml_lines.append(f"</{root_tag}>")
        xml_content = "\n".join(xml_lines)

    elif detected_type == "forms":
        xml_content, total_forms, total_tables, page_stats = extract_form_xml(pages_data, root_tag, pdf=pdf, dual_col_mode=dual_col_mode)

    elif detected_type == "images":
        xml_lines = [f"<{root_tag}>", "  <TYPE>SCANNED_WITH_IMAGES</TYPE>"]
        img_counter = 0
        for idx, p in enumerate(pages_data):
            pnum = p["PageNumber"]
            bgr, pil_img = render_page_bgr(pdf[idx], target_w=p["Width"], target_h=p["Height"])
            figs = detect_figure_boxes(bgr, p["Words"])
            xml_lines.append(f'  <PAGE number="{pnum}">')

            for (x1, y1, x2, y2) in figs:
                img_counter += 1
                fname = f"{base_name}_IMG{img_counter}.jpg"
                fpath = cases_dir / fname
                crop = pil_img.crop((max(0, x1 - 6), max(0, y1 - 6), min(pil_img.width, x2 + 6), min(pil_img.height, y2 + 6)))
                crop.save(str(fpath), "JPEG", quality=95)
                images_out.append({
                    "id": img_counter,
                    "fileName": fname,
                    "url": f"/cases/{fname}",
                    "displayWidth": "650",
                })
                xml_lines.append(f'    <p align="center"><img src="cases/{fname}" width="650" border="0" /></p>')

            if should_split_dual_column(p, dual_col_mode):
                left_lines, right_lines = split_dual_column_lines(p["Words"], p["Width"])
                xml_lines.append("    <LEFT_SECTION>")
                for l in left_lines:
                    xml_lines.append(f"      <p>{clean_xml_text(l)}</p>")
                xml_lines.append("    </LEFT_SECTION>")
                xml_lines.append("    <RIGHT_SECTION>")
                for l in right_lines:
                    xml_lines.append(f"      <p>{clean_xml_text(l)}</p>")
                xml_lines.append("    </RIGHT_SECTION>")
            else:
                for l in p["Lines"]:
                    xml_lines.append(f"    <p>{clean_xml_text(l)}</p>")

            xml_lines.append("  </PAGE>")
            page_stats.append(f"Page {pnum}: {len(figs)} figures, {len(p['Lines'])} lines")

        xml_lines.append(f"</{root_tag}>")
        xml_content = "\n".join(xml_lines)

    else:
        # only_text
        xml_lines = [f"<{root_tag}>", "  <TYPE>SCANNED_ONLY_TEXT</TYPE>"]
        for p in pages_data:
            pnum = p["PageNumber"]
            xml_lines.append(f'  <PAGE number="{pnum}">')
            if should_split_dual_column(p, dual_col_mode):
                left_lines, right_lines = split_dual_column_lines(p["Words"], p["Width"])
                xml_lines.append("    <LEFT_SECTION>")
                for l in left_lines:
                    xml_lines.append(f"      <p>{clean_xml_text(l)}</p>")
                xml_lines.append("    </LEFT_SECTION>")
                xml_lines.append("    <RIGHT_SECTION>")
                for l in right_lines:
                    xml_lines.append(f"      <p>{clean_xml_text(l)}</p>")
                xml_lines.append("    </RIGHT_SECTION>")
            else:
                for l in p["Lines"]:
                    xml_lines.append(f"      <p>{clean_xml_text(l)}</p>")
            xml_lines.append("  </PAGE>")
            page_stats.append(f"Page {pnum}: {len(p['Lines'])} lines")
        xml_lines.append(f"</{root_tag}>")
        xml_content = "\n".join(xml_lines)

    xml_file = casesxml_dir / f"{base_name}_scanned.xml"
    with open(xml_file, "w", encoding="utf-8") as f:
        f.write(xml_content)

    out_payload = {
        "detectedType": detected_type,
        "engine": engine_name,
        "pageCount": total_pages,
        "xmlFileName": xml_file.name,
        "xmlFilePath": str(xml_file),
        "xmlContent": xml_content,
        "totalImagesExtracted": len(images_out),
        "totalTablesExtracted": total_tables,
        "totalFormsExtracted": total_forms,
        "images": images_out,
        "pageStats": page_stats,
        "tablesByPage": tables_html_per_page,
        "pageLines": [p["Lines"] for p in pages_data],
        "parserChecks": parser_checks,
    }

    print(json.dumps(out_payload, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main())
