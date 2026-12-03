using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Parsing;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Courts;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.LanguageDetection;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf;

public class PdfConversionService(MetadataExtractor extractor, XmlExporter exporter, ILanguageDetectionService? languageDetector = null, CaseParserRegistry? caseParsers = null)
{
 public ConversionResult Convert(byte[] bytes,string id,string language = DocumentLanguages.Auto,CancellationToken cancellationToken=default)
 {
  if(language!=DocumentLanguages.Auto && !DocumentLanguages.IsSupported(language))
   throw new ConversionException("Unsupported document language. Choose Auto, English or Bahasa Malaysia.");
  cancellationToken.ThrowIfCancellationRequested();
  if(bytes.Length==0||bytes.Length>20*1024*1024)throw new ConversionException("Upload a non-empty PDF up to 20 MiB.");
  if(!System.Text.RegularExpressions.Regex.IsMatch(id,@"^[A-Za-z_][A-Za-z0-9_.-]{0,99}$",System.Text.RegularExpressions.RegexOptions.None,TimeSpan.FromSeconds(1)))throw new ConversionException("Document ID must be an XML-safe name, maximum 100 characters.");
  using var pdf=PdfDocument.Open(bytes);
  if(pdf.NumberOfPages>200) throw new ConversionException("Maximum 200 pages per PDF.");
  // The printed publication citation is authoritative, not a stale upload/form ID.
  var printed=System.Text.RegularExpressions.Regex.Match(ContentOrderTextExtractor.GetText(pdf.GetPage(1)),@"\[(?<year>20\d{2})\]\s*SMCU\s+(?<number>\d+)",System.Text.RegularExpressions.RegexOptions.None,TimeSpan.FromSeconds(1));
  var suppliedId=id;
  if(printed.Success)id=$"SMCU_{printed.Groups["year"].Value}_{printed.Groups["number"].Value}";
  var cache=new Dictionary<int,string>();
  string Read(int n) {
   cancellationToken.ThrowIfCancellationRequested();
   if(!cache.TryGetValue(n,out var text)) cache[n]=text=PdfTextCleaner.CleanPage(ContentOrderTextExtractor.GetText(pdf.GetPage(n)));
   return text;
  }
  // Detection is bounded and precedes whole-document extraction/structural parsing.
  var detection=(languageDetector??NTextCatLanguageDetectionService.Shared).Detect(pdf,Read,cancellationToken);
  var primary=language==DocumentLanguages.Auto?detection.PrimaryLanguage:language==DocumentLanguages.BahasaMalaysia?"ms":"en";
  var profile=LegalKeywordCatalog.For(primary); // cached compiled regexes loaded before heavy parsing
  var effective=primary=="ms"?DocumentLanguages.BahasaMalaysia:DocumentLanguages.English;
  var pages=Enumerable.Range(1,pdf.NumberOfPages).Select(Read).ToList();
  if(pages.Count==0 || string.Join("",pages.Take(3)).Count(char.IsLetter)<40)
   throw new ConversionException("No usable text layer on the opening pages. This PDF needs OCR before conversion; PdfPig does not perform OCR.");
  var header=string.Join("\n",pages.Take(3)); var tail=string.Join("\n",pages.TakeLast(2));
  // Use each region's own legal markers for metadata, independent of a translated cover/body.
  var headerCode=language==DocumentLanguages.Auto?detection.CoverLanguage:primary;
  if(language==DocumentLanguages.Auto) {
   if(MetadataExtractor.Match(header,@"^\s*DALAM MAHKAMAH").Success)headerCode="ms";
   else if(MetadataExtractor.Match(header,@"^\s*IN THE .*COURT").Success)headerCode="en";
  }
  var headerLanguage=headerCode=="ms"?DocumentLanguages.BahasaMalaysia:DocumentLanguages.English;
  var meta=extractor.Extract(header,tail,id,headerLanguage);
  var closing=headerLanguage==effective?meta:extractor.Extract(header,tail,id,effective);
  if(string.IsNullOrWhiteSpace(meta.Judge))meta.Judge=closing.Judge;
  if(string.IsNullOrWhiteSpace(meta.JudgmentDate))meta.JudgmentDate=closing.JudgmentDate;
  if(string.IsNullOrWhiteSpace(meta.Counsel))meta.Counsel=closing.Counsel;
  meta.Warnings.RemoveAll(w=>(w.StartsWith("Judge was")&&meta.Judge.Length>0)||(w.StartsWith("Judgment date was")&&meta.JudgmentDate.Length>0)||(w.StartsWith("Counsel was")&&meta.Counsel.Length>0));
  meta.Classification=new CourtDetectionService().Detect(header,id);
  CourtCaseMetadataEnricher.Enrich(meta,header,tail,meta.Classification);
  (caseParsers??new CaseParserRegistry()).Parse(new(id,pages,headerLanguage),cancellationToken)?.ApplyTo(meta);
  var tableExtraction=new GeometricTableExtractor().Extract(pdf,cancellationToken);
  meta.ExtractedTables=tableExtraction.Tables.ToList();meta.Warnings.AddRange(tableExtraction.Warnings);
  if(id!=suppliedId)meta.Warnings.Add($"Document ID '{suppliedId}' replaced by printed source citation '{id}'.");
  if(effective==DocumentLanguages.BahasaMalaysia) {
   var preceding=0;var emphasisParagraph=0;
   foreach(var page in pdf.GetPages()) {
    cancellationToken.ThrowIfCancellationRequested();
    var lines=GeometricTableExtractor.TextLines(page.Letters);
    foreach(var table in meta.ExtractedTables.Where(t=>t.FirstPage==page.Number)) {
     var above=string.Join("\n",lines.Where(l=>l.Average(x=>x.StartBaseLine.Y)>table.Top).Select(GeometricTableExtractor.ReadLine));
     var nums=System.Text.RegularExpressions.Regex.Matches(above,@"(?m)^\s*\[(\d{1,3})\]",System.Text.RegularExpressions.RegexOptions.None,TimeSpan.FromSeconds(1));
     table.AfterParagraph=nums.Count>0?int.Parse(nums[^1].Groups[1].Value):preceding;
    }
    var allNums=System.Text.RegularExpressions.Regex.Matches(pages[page.Number-1],@"(?m)^\s*\[(\d{1,3})\]",System.Text.RegularExpressions.RegexOptions.None,TimeSpan.FromSeconds(1));
    if(allNums.Count>0)preceding=int.Parse(allNums[^1].Groups[1].Value);
    foreach(var line in lines) {
     var marker=System.Text.RegularExpressions.Regex.Match(GeometricTableExtractor.ReadLine(line),@"^\s*\[(\d{1,3})\]",System.Text.RegularExpressions.RegexOptions.None,TimeSpan.FromSeconds(1));
     if(marker.Success)emphasisParagraph=int.Parse(marker.Groups[1].Value);
     var run=new List<UglyToad.PdfPig.Content.Letter>();bool bold=false,italic=false;
     void Flush() {if(run.Count>0&&(bold||italic)){var value=CellTextCleaner.Clean(GeometricTableExtractor.ReadLine(run));if(value.Length>1) {
      var fullLine=CellTextCleaner.Clean(GeometricTableExtractor.ReadLine(line));var at=fullLine.IndexOf(value,StringComparison.Ordinal);
      var before=at>=0?fullLine[..at]:"";var after=at>=0?fullLine[(at+value.Length)..]:"";
      meta.SourceEmphasis.Add(new(value,bold,italic,emphasisParagraph,before.Length>20?before[^20..]:before,after.Length>20?after[..20]:after));
     }}run.Clear();}
     foreach(var letter in line.OrderBy(l=>l.StartBaseLine.X)) {
      var b=(letter.FontName??"").Contains("Bold",StringComparison.OrdinalIgnoreCase);
      var it=(letter.FontName??"").Contains("Italic",StringComparison.OrdinalIgnoreCase)||(letter.FontName??"").Contains("Oblique",StringComparison.OrdinalIgnoreCase);
      if(run.Count>0&&(b!=bold||it!=italic))Flush();bold=b;italic=it;run.Add(letter);
     }
     Flush();
    }
   }
   meta.SourceEmphasis=meta.SourceEmphasis.Distinct().ToList();
  }
  if(meta.Classification.NeedsReview)meta.Warnings.Add("Court, trial or publication classification needs user confirmation before publication.");
  meta.Language=effective;meta.HeaderLanguage=headerCode;meta.Detection=detection;
  meta.LanguageOverridden=language!=DocumentLanguages.Auto;
  meta.CounselLanguage=MetadataExtractor.Match(meta.Counsel,@"Bagi\s+Pihak").Success?DocumentLanguages.BahasaMalaysia:effective;
  var structures=LegalStructureExtractor.Extract(pages,primary).ToList();
  if(headerCode!=primary) structures.AddRange(LegalStructureExtractor.Extract(pages.Take(2).ToList(),headerCode));
  meta.Structures=structures.Distinct().OrderBy(s=>s.Page).ToArray();
  meta.ActNumber=meta.Structures.FirstOrDefault(s=>s.Type=="act"&&s.Page<=2)?.Number;
  if(detection.IsFallback)meta.Warnings.Add("Body language could not be confidently detected; automatic fallback is English. Review the language or select an override.");
  if(detection.IsMixed)meta.Warnings.Add("Mixed-language content detected. Body strategy follows the primary language; header and closing metadata are handled independently.");
  if(meta.LanguageOverridden && primary!=detection.PrimaryLanguage)meta.Warnings.Add("Manual language override differs from detected body language. Both are recorded in XML metadata.");
  if(pages.Any(p=>p.Count(char.IsLetter)<20))meta.Warnings.Add("One or more pages have little text. Scanned pages or embedded images may be omitted; OCR/manual review is required.");
  meta.Warnings.Add("Structural tagging uses sample-oriented rules. The Malay criminal publication profile recovers source emphasis and links explicit mapped citations; unmapped citations, images and editorial changes require review.");
  var bodyPages=pages.ToList();
  foreach(var physical in meta.ExtractedTables.SelectMany(t=>t.Regions).GroupBy(r=>r.Page)) {
   cancellationToken.ThrowIfCancellationRequested();
   var regions=physical.ToArray();var page=pdf.GetPage(physical.Key);
   var letters=page.Letters.Where(l=>!regions.Any(r=>GeometricTableExtractor.CenterX(l)>=r.Left-0.2&&GeometricTableExtractor.CenterX(l)<=r.Right+0.2&&GeometricTableExtractor.CenterY(l)>=r.Bottom-0.2&&GeometricTableExtractor.CenterY(l)<=r.Top+0.2));
   bodyPages[physical.Key-1]=PdfTextCleaner.CleanPage(string.Join("\n",GeometricTableExtractor.TextLines(letters).Select(GeometricTableExtractor.ReadLine)));
  }
  cancellationToken.ThrowIfCancellationRequested();
  return new(meta,exporter.Export(meta,bodyPages),pdf.NumberOfPages,TableXmlExporter.Export(meta.ExtractedTables),new(header,tail,bodyPages)) {PageTablesXml=PageAwareTableExporter.Export(meta.ExtractedTables,pdf.NumberOfPages,cancellationToken).ToString()};
 }
 public ConversionResult ConfirmClassification(ConversionResult result,string courtId,string trialType,string publicationType) {
  var selected=CourtCatalog.Find(courtId);
  if(selected==null||trialType is not ("CIVIL" or "CRIMINAL")||publicationType is not ("REPORT" or "UNREPORTED"))throw new ConversionException("Select a valid court, trial type and publication type.");
  var metadata=result.Metadata;var original=metadata.Classification;
  metadata.Classification=new(courtId,trialType,publicationType,original?.Evidence??"User selection",original?.DetectedCourtId,"user-confirmed");
  if(original?.CourtId!=courtId)metadata.Court=selected.Name;
  if(result.Context is {} context) {
   var confirmedCourt=metadata.Court;
   CourtCaseMetadataEnricher.Enrich(metadata,context.Header,context.Tail,metadata.Classification);
   (caseParsers??new CaseParserRegistry()).Parse(new(metadata.DocumentId,new[]{context.Header,context.Tail},metadata.HeaderLanguage=="ms"?DocumentLanguages.BahasaMalaysia:DocumentLanguages.English))?.ApplyTo(metadata,includeCourt:false);
   metadata.Court=confirmedCourt;
   metadata.Warnings.RemoveAll(w=>w.StartsWith("Court, trial or publication classification needs"));
   return result with{Xml=exporter.Export(metadata,context.BodyPages)};
  }
  throw new ConversionException("Review state lacks extraction context. Please upload the PDF again.");
 }

}
