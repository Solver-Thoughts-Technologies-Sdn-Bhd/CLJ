import os
import sys
import json
import re
from pathlib import Path
import pypdfium2 as pdfium
from PIL import Image

# Suppress PaddlePaddle PIR executor verbose instructions on Windows CPU
os.environ["FLAGS_enable_pir_api"] = "0"
os.environ["FLAGS_enable_pir_in_executor"] = "0"
os.environ["PADDLE_PDX_DISABLE_MODEL_SOURCE_CHECK"] = "True"


def clean_xml_text(text: str) -> str:
    """Escapes XML special characters and normalizes Unicode quotation marks/dashes."""
    replacements = {
        "&": "&amp;",
        "<": "&lt;",
        ">": "&gt;",
        '"': "&quot;",
        "“": '"',
        "”": '"',
        "’": "'",
        "‘": "'",
        "–": "&ndash;",
        "—": "&mdash;",
        "\ufffd": "-",
    }
    for k, v in replacements.items():
        text = text.replace(k, v)
    return text


def is_header_or_noise(line: str) -> bool:
    s = line.strip()
    if not s:
        return True
    if re.match(r"^\[\d{4}\]\s+(CLJU|RESEARCH REVIEW)", s, re.IGNORECASE):
        return True
    if re.match(r"^Demonstration article\b", s, re.IGNORECASE):
        return True
    if s in ("CLJ", "RR"):
        return True
    return False


def process_article_pdf(
    pdf_path_str: str, 
    output_dir_str: str = "", 
    server_prefix: str = "cases",
    mode: str = "instant",
    text_json_path: str = "",
    pdf_type: str = "text_with_image"
) -> dict:
    pdf_path = Path(pdf_path_str).resolve()
    if not pdf_path.is_file():
        raise FileNotFoundError(f"PDF file not found: {pdf_path}")

    if not output_dir_str:
        output_dir = pdf_path.parent
    else:
        output_dir = Path(output_dir_str).resolve()

    output_dir.mkdir(parents=True, exist_ok=True)
    cases_dir = output_dir / "cases"
    cases_dir.mkdir(parents=True, exist_ok=True)
    casesxml_dir = output_dir / "casesxml"
    casesxml_dir.mkdir(parents=True, exist_ok=True)

    base_name = pdf_path.stem  # e.g., A_2026_CLJU(A)_i
    m = re.match(r"A_(\d{4})_CLJU\(A\)_([a-zA-Z0-9]+)", base_name, re.IGNORECASE)
    if m:
        year = m.group(1)
        citation_num = m.group(2)
        citation_text = f"[{year}] CLJU(A) {citation_num}"
        root_tag = f"A_{year}_CLJU_{citation_num}"
        pdf_rel = f"pdfarticle\\{root_tag}.pdf"
    else:
        year = "2026"
        citation_text = base_name
        root_tag = base_name.replace("(", "_").replace(")", "").replace("-", "_")
        if root_tag and root_tag[0].isdigit():
            root_tag = f"doc_{root_tag}"
        pdf_rel = f"pdfarticle\\{base_name}.pdf"

    pdf = pdfium.PdfDocument(str(pdf_path))
    total_pages = len(pdf)

    # 1. Extract Images in Reading Order (Top-Down per page)
    # Extracts both Raster Bitmaps and Vector Drawn Charts/Diagrams ONLY when pdf_type is 'text_with_image'.
    # When pdf_type is 'raw_text' or 'image_pdf' (pure scanned document), no images are saved as charts.
    page_images_map = {}
    img_counter = 0
    should_extract_images = (pdf_type.lower() == "text_with_image")

    if should_extract_images:
        for p_idx in range(total_pages):
            page = pdf[p_idx]
            page_w, page_h = page.get_size()
            page_figures = []
            rendered_page_cache = None

            # A. Raster images (Bitmaps)
            raster_rects = []
            for obj in page.get_objects():
                if isinstance(obj, pdfium.PdfImage):
                    rect = obj.get_bounds()  # (left, bottom, right, top)
                    w = rect[2] - rect[0]
                    h = rect[3] - rect[1]
                    # Filter out header logos (y >= 700) and full-page background scans (w >= 90% and h >= 85%)
                    if rect[1] < 700 and w > 100 and not (w >= page_w * 0.9 and h >= page_h * 0.85):
                        bm = obj.get_bitmap()
                        pil_img = bm.to_pil().convert("RGB")
                        page_figures.append((rect, pil_img))
                        raster_rects.append(rect)

            # B. Vector Drawn Charts & Diagrams (Pie charts, flowcharts, vector bar graphs)
            vector_rects = []
            for obj in page.get_objects():
                if not isinstance(obj, (pdfium.PdfImage, pdfium.PdfTextObj)):
                    rect = obj.get_bounds()
                    w = rect[2] - rect[0]
                    h = rect[3] - rect[1]
                    # Exclude header/footer background banners
                    if rect[1] >= 700 and w >= page_w * 0.8:
                        continue
                    if h <= 2 and w >= page_w * 0.7:
                        continue
                    # Exclude full-width table row background boxes
                    if w >= 440 and h <= 40:
                        continue
                    # Substantive vector chart component
                    if (w >= 30 and h >= 20) or (w >= 50 and h >= 15):
                        covered = any(
                            (r[0] <= rect[0] and r[1] <= rect[1] and r[2] >= rect[2] and r[3] >= rect[3])
                            for r in raster_rects
                        )
                        if not covered:
                            vector_rects.append(rect)

            if vector_rects:
                clusters = []
                for r in vector_rects:
                    matched = False
                    for c in clusters:
                        if not (r[1] > c['top'] + 45 or r[3] < c['bottom'] - 45):
                            c['left'] = min(c['left'], r[0])
                            c['bottom'] = min(c['bottom'], r[1])
                            c['right'] = max(c['right'], r[2])
                            c['top'] = max(c['top'], r[3])
                            matched = True
                            break
                    if not matched:
                        clusters.append({
                            'left': r[0], 'bottom': r[1], 'right': r[2], 'top': r[3]
                        })

                for c in clusters:
                    cw = c['right'] - c['left']
                    ch = c['top'] - c['bottom']
                    if cw >= 80 and ch >= 35 and c['bottom'] < 700:
                        if rendered_page_cache is None:
                            rendered_page_cache = page.render(scale=2.0).to_pil().convert("RGB")

                        pad = 12
                        x0 = max(0, int((c['left'] - pad) * 2.0))
                        y0 = max(0, int((page_h - (c['top'] + pad)) * 2.0))
                        x1 = min(rendered_page_cache.width, int((c['right'] + pad) * 2.0))
                        y1 = min(rendered_page_cache.height, int((page_h - (c['bottom'] - pad)) * 2.0))

                        cropped_img = rendered_page_cache.crop((x0, y0, x1, y1))
                        page_figures.append(((c['left'], c['bottom'], c['right'], c['top']), cropped_img))

            # Sort top-down per page
            page_figures.sort(key=lambda item: item[0][3], reverse=True)

            for rect, pil_img in page_figures:
                img_counter += 1
                img_filename = f"{base_name}_IMG{img_counter}.jpg"
                img_disk_path = cases_dir / img_filename
                pil_img.save(str(img_disk_path), "JPEG", quality=95)

                w_px, h_px = pil_img.size
                display_w = "700" if (w_px / max(h_px, 1)) < 2.0 and img_counter == 6 else "650"
                if img_counter == 4:
                    display_w = "550"

                img_entry = {
                    "id": img_counter,
                    "filename": img_filename,
                    "server_path": f"{server_prefix}/{img_filename}",
                    "disk_path": str(img_disk_path),
                    "rect": rect,
                    "top_y": rect[3],
                    "bottom_y": rect[1],
                    "display_width": display_w,
                }
                page_images_map.setdefault(p_idx, []).append(img_entry)

    # 2. Extract Document Text based on chosen Mode
    doc_pages_lines = []
    engine_name = "Instant Digital Stream (< 0.1s)"

    if mode == "tesseract" and text_json_path and os.path.exists(text_json_path):
        engine_name = "Tesseract Native C++ Engine (~1-2s)"
        with open(text_json_path, "r", encoding="utf-8") as f:
            raw_pages = json.load(f)
        for page_lines in raw_pages:
            cleaned = []
            for line in page_lines:
                l_str = clean_xml_text(line.strip())
                if l_str and not is_header_or_noise(l_str):
                    cleaned.append(l_str)
            doc_pages_lines.append(cleaned)

    elif mode in ("fast_paddle", "deep_paddle"):
        from paddleocr import PaddleOCR
        scale = 1.1 if mode == "fast_paddle" else 2.0
        engine_name = f"PaddleOCR ({'Fast Optimized ~30s' if mode == 'fast_paddle' else 'Full Deep Model ~3m'})"
        
        ocr = PaddleOCR(
            lang="en",
            use_doc_orientation_classify=False,
            use_doc_unwarping=False,
            use_textline_orientation=False,
            enable_mkldnn=False,
            cpu_threads=4,
        )

        temp_dir = Path("D:/temp")
        temp_dir.mkdir(parents=True, exist_ok=True)

        for p_idx in range(total_pages):
            page = pdf[p_idx]
            rendered_image = page.render(scale=scale).to_pil()
            temp_page_img = temp_dir / f"paddle_page_{p_idx+1}_{base_name}.jpg"
            rendered_image.save(str(temp_page_img), "JPEG")

            results = ocr.predict(input=str(temp_page_img))
            try:
                temp_page_img.unlink()
            except Exception:
                pass

            ocr_lines = []
            for result in results:
                data = getattr(result, "json", None)
                if callable(data):
                    data = data()
                if isinstance(data, dict) and "res" in data:
                    data = data["res"]
                if isinstance(data, dict):
                    texts = data.get("rec_texts", []) or []
                    ocr_lines.extend(texts)
                else:
                    try:
                        texts = result.get("rec_texts", []) or []
                        ocr_lines.extend(texts)
                    except Exception:
                        pass

            cleaned_lines = []
            for line in ocr_lines:
                l_str = clean_xml_text(line.strip())
                if l_str and not is_header_or_noise(l_str):
                    cleaned_lines.append(l_str)

            doc_pages_lines.append(cleaned_lines)

    else:
        # Default: Instant Digital Extraction (< 0.1s)
        engine_name = "Instant Digital Stream (< 0.1s)"
        for p_idx in range(total_pages):
            page = pdf[p_idx]
            tp = page.get_textpage()
            raw_text = tp.get_text_range()
            cleaned_lines = []
            for line in raw_text.splitlines():
                l_str = clean_xml_text(line.strip())
                if l_str and not is_header_or_noise(l_str):
                    cleaned_lines.append(l_str)
            doc_pages_lines.append(cleaned_lines)

    # 3. Detect Metadata (Title, Author) from Page 1 recognized lines
    p1_lines = doc_pages_lines[0] if doc_pages_lines else []
    title_parts = []
    author_text = ""
    start_body_idx = 0

    by_index = -1
    for idx, line in enumerate(p1_lines):
        if line.lower() == "by":
            by_index = idx
            break

    if by_index != -1:
        title_candidates = [l for l in p1_lines[:by_index] if not is_header_or_noise(l)]
        title_parts = title_candidates if title_candidates else [p1_lines[0]]
        if by_index + 1 < len(p1_lines):
            author_text = p1_lines[by_index + 1]
            start_body_idx = by_index + 2
    else:
        title_parts = [p1_lines[0]] if p1_lines else [""]
        start_body_idx = 1

    head_title = " ".join(title_parts).strip()

    # 4. Build XML Content
    xml_lines = []
    xml_lines.append(f"<{root_tag}>")
    xml_lines.append(f"<CITATION>[<YEAR>{year}</YEAR>] CLJU(A) {citation_num if m else base_name}</CITATION>")
    xml_lines.append(f"<PDF>{pdf_rel}</PDF>")
    xml_lines.append("<LANGUAGE>ENGLISH</LANGUAGE>")
    xml_lines.append("<CATEGORY>CLJLAW, MYLAWBOX</CATEGORY>")
    xml_lines.append("<TITLE>CLJ Legal Network - Articles</TITLE>")
    xml_lines.append("")
    xml_lines.append(f"<HEAD>{head_title}</HEAD>")
    xml_lines.append("")
    xml_lines.append('<p ALIGN="CENTER"><i>by</i></p>')
    xml_lines.append("")
    xml_lines.append(f'<p ALIGN="CENTER"><i><AUTHOR>{author_text}</AUTHOR></i></p>')
    xml_lines.append("")
    xml_lines.append("<SUBJECT></SUBJECT>")
    xml_lines.append("")
    xml_lines.append("<COUNTRY>MALAYSIA</COUNTRY>")
    xml_lines.append("")
    xml_lines.append("<WEBSITELIST>CLJLAW,MYLAWBOX,CLJPRIME</WEBSITELIST>")
    xml_lines.append("")

    footnotes = []
    inserted_charts = set()
    page_stats = []
    has_article_break = False

    for p_idx in range(total_pages):
        page_num = p_idx + 1
        lines = doc_pages_lines[p_idx]
        if p_idx == 0:
            lines = lines[start_body_idx:]

        p_imgs = page_images_map.get(p_idx, [])

        raw_paras = []
        current_para = []

        for line in lines:
            if re.match(r"^Chart\s+\d+", line, re.IGNORECASE):
                if current_para:
                    raw_paras.append(" ".join(current_para))
                    current_para = []
                raw_paras.append(line)
            elif re.match(r"^(CONCLUSION|INTRODUCTION|PRE-|DECISION|RETROSPECTIVE|BOOKING|BRIEF)\b", line):
                if current_para:
                    raw_paras.append(" ".join(current_para))
                    current_para = []
                raw_paras.append(f"<b>{line}</b>")
            else:
                current_para.append(line)
                if line.endswith(".") or line.endswith(")") or line.endswith(":"):
                    raw_paras.append(" ".join(current_para))
                    current_para = []

        if current_para:
            raw_paras.append(" ".join(current_para))

        page_xml_content = []
        charts_in_page = 0
        paras_in_page = 0

        for para in raw_paras:
            m_chart = re.match(r"^Chart\s+(\d+)(.*)", para, re.IGNORECASE)
            if m_chart:
                chart_num = int(m_chart.group(1))
                if chart_num not in inserted_charts:
                    matching_img = None
                    for img_info in p_imgs:
                        if img_info["id"] == chart_num:
                            matching_img = img_info
                            break

                    if matching_img:
                        page_xml_content.append(f'  <p align="center"><img src="{matching_img["server_path"]}" width="{matching_img["display_width"]}" border="0" /></p>')
                        inserted_charts.add(chart_num)
                        charts_in_page += 1

                page_xml_content.append(f'  <p align="center"><i>{para}</i></p>')
                page_xml_content.append("")
            else:
                if "*University" in para or "Drhakimahyaacob" in para or "Swiss Finance Institute" in para or "Endnotes:" in para:
                    footnotes.append(para)
                else:
                    page_xml_content.append(f"  <p>{para}</p>")
                    paras_in_page += 1
                    if p_idx == 0 and not has_article_break:
                        page_xml_content.append("  <ARTICLEBREAK />")
                        page_xml_content.append("")
                        has_article_break = True

        # Insert any substantive images on this page that were not matched to an explicit 'Chart N' caption
        for img_info in p_imgs:
            if img_info["id"] not in inserted_charts:
                page_xml_content.append(f'  <p align="center"><img src="{img_info["server_path"]}" width="{img_info["display_width"]}" border="0" /></p>')
                page_xml_content.append("")
                inserted_charts.add(img_info["id"])
                charts_in_page += 1

        if page_xml_content:
            xml_lines.append(f'<PAGE number="{page_num}">')
            xml_lines.extend(page_xml_content)
            xml_lines.append("</PAGE>")
            xml_lines.append("")

        page_stats.append(f"Page {page_num}: {paras_in_page} paragraphs, {charts_in_page} charts")

    if footnotes:
        xml_lines.append("<hr />")
        xml_lines.append("<FOOTNOTES>")
        xml_lines.append("<small>")
        xml_lines.append("")
        for fn in footnotes:
            xml_lines.append(f"<p>{fn}</p>")
            xml_lines.append("")
        xml_lines.append("</small>")
        xml_lines.append("</FOOTNOTES>")

    xml_lines.append(f"</{root_tag}>")

    xml_output_content = "\n".join(xml_lines)
    xml_file_path = casesxml_dir / f"{base_name}.xml"
    with open(xml_file_path, "w", encoding="utf-8") as f:
        f.write(xml_output_content)

    root_xml_path = output_dir / f"{base_name}.xml"
    with open(root_xml_path, "w", encoding="utf-8") as f:
        f.write(xml_output_content)

    return {
        "xml_path": str(xml_file_path),
        "total_images": img_counter,
        "cases_dir": str(cases_dir),
        "casesxml_dir": str(casesxml_dir),
        "root_tag": root_tag,
        "engine": engine_name,
        "page_stats": page_stats,
    }


def main():
    if len(sys.argv) < 2:
        print("Usage: extract_article_xml.py <input-pdf> [output-dir] [server-prefix] [mode] [text-json-path] [pdf-type]", file=sys.stderr)
        return 1

    pdf_in = sys.argv[1]
    out_dir = sys.argv[2] if len(sys.argv) > 2 else ""
    srv_prefix = sys.argv[3] if len(sys.argv) > 3 else "cases"
    mode = sys.argv[4] if len(sys.argv) > 4 else "instant"
    text_json = sys.argv[5] if len(sys.argv) > 5 else ""
    if text_json.lower() == "none":
        text_json = ""
    pdf_type = sys.argv[6] if len(sys.argv) > 6 else "text_with_image"

    res = process_article_pdf(pdf_in, out_dir, srv_prefix, mode, text_json, pdf_type)
    print("SUCCESS")
    print(f"XML: {res['xml_path']}")
    print(f"Engine: {res['engine']}")
    print(f"CasesXML: {res['casesxml_dir']}")
    print(f"Total Images: {res['total_images']}")
    print(f"Cases Directory: {res['cases_dir']}")
    for stat in res.get("page_stats", []):
        print(f"PageStat: {stat}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
