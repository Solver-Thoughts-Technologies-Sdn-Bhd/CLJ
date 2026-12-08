# Document Extraction & Tagging Scope — Task Tracker

> Scope checklist comparing **Document Extraction & Tagging Scope** against the current `XMLAutoTagger` project status.

---

## 1. Cases

| Done | # | Item | Status | Where in This Project |
| :---: | --- | --- | --- | --- |
| [x] | 1 | **CLJU** | Done | Legal (`/Legal/Converter`, `/api/legal-pdf/convert`) — `CLJUParser` |
| [x] | 2 | **ILRU** | Done | Legal (`/Legal/Converter`, `/api/legal-pdf/convert`) — `ILRUParser` |
| [x] | 3 | **SMCU** | Done | Legal (`/Legal/Converter`) — `SMCUParser`, `CriminalEditorialFormatter`, `SmcuPublicationContract`, `PageAwareTableExtractionService` *(note: `SMCUParser` metadata plugin is marked as placeholder while SMCU publication & table XML are implemented)* |
| [x] | 4 | **ARTICLES** | Done | Article & OCR Extractor (`/ArticleExtractor`, `/api/article-extractor/*`) — supports Text with image, Raw text PDF, and Image PDF |

---

## 2. Legislation — Federal

| Done | # | Item | Status | Details / Gap |
| :---: | --- | --- | --- | --- |
| [ ] | 1 | **Act / 1.a. Versioning** | Partial | Legislation (`/Legislation`, `/api/legislation/*`) converts large Acts (tuned for Act 828 / National Land Code). In Gazette & Act Tagger (`/PdfTagging`), `PrincipalAct` is listed (`implemented: false` — parser not created yet). **1.a. Versioning** is Not Done. |
| [ ] | 2 | **Amendment / 2.a. Act A1633 (Include/Del. Act)** | Partial | `AmendmentListParser` exists inside `/Legislation` for amendment lists, and `AmendingActParser` in `/PdfTagging` handles State amending enactments (`Enactment A88`). **2.a. Federal Act A1633 include/delete act logic** is Not Done. |
| [ ] | 3 | **Arabic & Chinese characters** | Not Done | Current parsers, NTextCat (`EnglishMalay.profile.xml`), Hunspell, `TextRepairService` (`english.tsv`, `malay.tsv`), and Tesseract (`"eng"` only) only support English & Bahasa Malaysia. |
| [ ] | 4 | **PU(A) / 4.a. Table Formats** | Done / Partial | `PuAParser` is Done in `/PdfTagging`. Basic `TableExtractor` is present; **4.a. complex PU(A) table formats** need sample verification. |
| [ ] | 5 | **PU(B) / 5.b. Table Formats** | Done / Partial | `PuBParser` is Done in `/PdfTagging` *(note in `DocumentCatalog`: "Based on the PU(A) rules - verify against a real PU(B) sample")*. **5.b. Table Formats** need verification. |
| [ ] | 6 | **Term 1, 2 & 3** | Not Done | No parser or tagging logic exists for Term 1, 2 & 3. |
| [ ] | 7 | **Scanned PDF** | Partial | **7.a. Only text**: Done in `/ArticleExtractor` (Tesseract + PaddleOCR), Not Done in `/Legal`, `/Legislation`, `/PdfTagging` (PdfPig requires vector text).<br>**7.b. Tables**: Not Done for scanned PDFs.<br>**7.c. Forms**: Not Done.<br>**7.d. Images**: Not Done for scanned PDFs (chart extraction only runs on digital Text with image articles). |
| [ ] | 8 | **OCR / 8.a. Left & Right Sections** | Not Done | Current OCR reads full-page text linearly; dual-column / Left & Right section splitting (e.g., bilingual side-by-side columns) is Not Done. |
| [ ] | 9 | **Tables & Versioning (9.a. Applications, 9.b. Complex Tables)** | Partial | **9.a. Applications**: Not Done.<br>**9.b. Complex Tables**: Done for digital Cases (`GeometricTableExtractor`, `BorderlessTableDetector`, `PageAwareTableExtractionService` with merged cells & multi-page continuations), Not Done for Legislation / Scanned PDFs / Versioning. |

---

## 3. Legislation — State

| Done | # | Item | Status | Details / Gap |
| :---: | --- | --- | --- | --- |
| [x] | 1 | **Amendment / 1.a. Enactment** | Done | `AmendingActParser` in Gazette & Act Tagger (`/PdfTagging`) handles State amending enactments (`Enactment A88` / `Enakmen A88` → `MY_BE_SOB_{year}_{number}`). |
| [ ] | 2 | **Enactment** | Not Done | Principal State Enactment parser is not implemented (only amending enactments). |
| [ ] | 3 | **Constitution files** | Not Done | No parser/tagger exists for State Constitution files. |
| [ ] | 4 | **Subsidiary (4.a. Forms, 4.b. Application)** | Not Done | No parser/tagger exists for State Subsidiary Forms or Applications. |
