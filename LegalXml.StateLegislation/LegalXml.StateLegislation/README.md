# LegalXML State Legislation Extractor

A .NET 10 solution for extracting structured XML from searchable Malaysian state legislation PDFs. The repository contains three independent parsers and a Blazor Server review UI.

## Supported profiles

| Taxonomy | Profile | Parser |
|---|---|---|
| `STATE.1` | State enactments | `StateEnactmentParser` |
| `STATE.2` | Amending state enactments | `StateEnactmentAmendmentParser` |
| `STATE.4` | Subsidiary legislation / by-laws | `StateSubsidiaryParser` |

Rules and sample-specific output profiles are kept in `config/`. Metadata sidecars supply document IDs and intake fields that cannot be inferred from the PDF. See [Config Update Guide](docs/Config-Update-Guide.md).

## Run the web studio

Requirements: .NET SDK 10.0.

```bash
dotnet restore LegalXml.StateLegislation.slnx
dotnet run --project src/LegalXml.Web --urls http://0.0.0.0:5191
```

Open `http://localhost:5191`. Choose a taxonomy and output language, upload a searchable PDF, and optionally upload its metadata JSON sidecar. Use one of the **Try included sample** buttons to run a bundled fixture end-to-end, or upload your own PDF. For the three checked-in sample PDFs, the matching sidecar is selected automatically when the uploaded filename matches the sample. The studio previews each output XML and can download individual XML files or a ZIP containing `xml/`, `manifest.json`, and (when present) `diagnostics.json`.

This build uses PdfPig's digital text/layout stream. It does **not** run OCR on image-only scans and does not yet extract figures/charts; OCR engine choices are shown as unavailable rather than silently approximated. Upload a searchable/text-based PDF.

## Build and test

```bash
dotnet build LegalXml.StateLegislation.slnx -c Release
dotnet test tests/LegalXml.Tests/LegalXml.Tests.csproj -c Release
```

The tests run the checked-in SOA, A88 and all four P.U. 9/P.U. 10 English/Malay variants through the parsers, then compare each output byte-for-byte with `samples/golden/`.

## Recon utility

`tools/Recon` runs a configured parser over a sample and reports exact golden comparisons. Example:

```bash
dotnet run --project tools/Recon -- golden \
  "samples/pdf/Kn. P.U. 9 - 10 of 2026.pdf" \
  config/state-subsidiary.rules.json \
  "samples/metadata/Kn. P.U. 9 - 10 of 2026.meta.json" \
  samples/golden /tmp/out-subsidiary
```

For STATE.1 and STATE.2, substitute the corresponding PDF, rules and metadata sidecar. `Recon` also has `dump` and `lines` modes for inspecting extracted page layout.

## Output and privacy

Uploaded PDFs and metadata sidecars are staged in the server's temporary directory, removed when the extraction ends, and are not written into the project tree. The downloadable result ZIP contains XML output and a manifest; it does not include the source PDF or metadata sidecar. Deploy behind an authenticated service if the documents are confidential.
