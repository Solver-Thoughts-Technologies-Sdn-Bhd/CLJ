using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;
using UglyToad.PdfPig;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;

/// <summary>Raw PDF to structured page-aware table XML. Language-neutral geometric extraction
/// preserves English/Bahasa Malaysia text without translation. Diagnostics remain out of XML.</summary>
public sealed class PageAwareTableExtractionService(ILogger<PageAwareTableExtractionService>? logger=null)
{
 public PageAwareTableResult Extract(byte[] pdfBytes,CancellationToken cancellationToken=default)
 {
  ArgumentNullException.ThrowIfNull(pdfBytes);
  if(pdfBytes.Length==0||pdfBytes.Length>20*1024*1024)throw new ConversionException("Upload a non-empty PDF up to 20 MiB.");
  cancellationToken.ThrowIfCancellationRequested();
  using var pdf=PdfDocument.Open(pdfBytes);
  if(pdf.NumberOfPages<1||pdf.NumberOfPages>200)throw new ConversionException("PDF must contain 1 to 200 pages.");
  var extracted=new GeometricTableExtractor().Extract(pdf,cancellationToken);
  var warnings=extracted.Warnings.ToList();
  foreach(var page in pdf.GetPages()) {
   cancellationToken.ThrowIfCancellationRequested();
   if(page.Letters.Count==0)warnings.Add($"Page {page.Number}: no text layer; scanned/image tables require OCR and manual review.");
  }
  if(extracted.Tables.Count==0)warnings.Add("No supported vector/aligned-text tables detected. This does not prove the document has no tables; review image or irregular layouts manually.");
  foreach(var warning in warnings)logger?.LogWarning("Page-aware table extraction: {Warning}",warning);
  return new(PageAwareTableExporter.Export(extracted.Tables,pdf.NumberOfPages,cancellationToken),pdf.NumberOfPages,extracted.Tables,warnings);
 }
}

/// <summary>Xml is a standalone Pages tree. Tables retain physical fragments for downstream audits.</summary>
public sealed record PageAwareTableResult(XElement Xml,int PageCount,IReadOnlyList<ExtractedTable> Tables,IReadOnlyList<string> Warnings);
