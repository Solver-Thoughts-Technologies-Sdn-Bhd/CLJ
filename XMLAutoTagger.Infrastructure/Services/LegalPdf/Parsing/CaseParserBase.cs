using System.Text.RegularExpressions;
using System.Xml;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Parsing;

public abstract class CaseParserBase(ILogger? logger=null):ICaseParser {
 protected ILogger Logger {get;}=logger??NullLogger.Instance;
 public abstract string FileType {get;}
 public CaseRuleMetadata ParsePdf(byte[] pdf,string documentId,string language=DocumentLanguages.Auto,CancellationToken cancellationToken=default) {
  if(pdf.Length==0||pdf.Length>20*1024*1024)throw new ConversionException("Upload a non-empty PDF up to 20 MiB.");
  cancellationToken.ThrowIfCancellationRequested();using var source=PdfDocument.Open(pdf);
  if(source.NumberOfPages>200)throw new ConversionException("Maximum 200 pages per PDF.");
  var pages=new List<string>();
  foreach(var page in source.GetPages()){cancellationToken.ThrowIfCancellationRequested();pages.Add(PdfTextCleaner.CleanPage(ContentOrderTextExtractor.GetText(page)));}
  return ParseDocument(new(documentId,pages,language),cancellationToken);
 }
 public CaseRuleMetadata ParseText(string text,string documentId,string language=DocumentLanguages.Auto,CancellationToken cancellationToken=default)=>ParseDocument(new(documentId,text.Replace("\r\n","\n").Replace('\r','\n').Split('\f').Select(PdfTextCleaner.CleanPage).ToArray(),language),cancellationToken);
 public CaseRuleMetadata ParseDocument(CaseTextDocument document,CancellationToken cancellationToken=default) {
  cancellationToken.ThrowIfCancellationRequested();
  try{XmlConvert.VerifyNCName(document.DocumentId);}catch(XmlException){throw new ConversionException("Document ID must be an XML-safe name.");}
  if(document.DocumentId.Length>100)throw new ConversionException("Document ID must not exceed 100 characters.");
  if(document.Text.Length>4_000_000)throw new ConversionException("Extracted text exceeds the 4 million character parser limit.");
  var warnings=new List<string>();CaseRuleMetadata result;
  try{result=Extract(document,warnings,cancellationToken);}
  catch(RegexMatchTimeoutException){warnings.Add($"{FileType}: regex time budget exceeded; fields left empty for review.");result=new();}
  if(!result.IsPlaceholder)foreach(var field in new[]{("Case number",result.CaseNumberDisplay),("Party title",result.Title),("Court",result.Court),("Judge",result.Judge),("Judgment date",result.JudgementDate)})if(string.IsNullOrWhiteSpace(field.Item2))warnings.Add($"{FileType}: {field.Item1} was not identified; review the source document.");
  foreach(var warning in warnings)Logger.LogWarning("{ParserType}: {Warning}",FileType,warning);
  // Never log raw legal text, party details or PDF bytes.
  return result with{DocumentId=document.DocumentId,FileType=FileType,Warnings=warnings.Distinct().ToList()};
 }
 protected abstract CaseRuleMetadata Extract(CaseTextDocument document,List<string> warnings,CancellationToken cancellationToken);
}
internal static class ParserText {
 internal static readonly TimeSpan Timeout=TimeSpan.FromSeconds(1);
 internal static Match Match(string text,string pattern)=>Regex.Match(text,pattern,RegexOptions.IgnoreCase|RegexOptions.Multiline|RegexOptions.CultureInvariant,Timeout);
 internal static string Replace(string text,string pattern,string replacement)=>Regex.Replace(text,pattern,replacement,RegexOptions.IgnoreCase|RegexOptions.Multiline|RegexOptions.CultureInvariant,Timeout);
 internal static string Clean(string text)=>Regex.Replace(text,@"\s+"," ",RegexOptions.CultureInvariant,Timeout).Trim();
 internal static string Name(string text) {
  text=Replace(text,@"^[ \t]*(?:BETWEEN|ANTARA|AND|DAN)[ \t]*$","");
  text=Replace(text,@"[…\.]{1,}\s*(?:PLAINTIFFS?|DEFENDANTS?|APPELLANTS?|RESPONDENTS?|PERAYU|RESPONDEN|PLAINTIF|DEFENDAN(?:-DEFENDAN)?|CLAIMANT|COMPANY|PENUNTUT|SYARIKAT)\b[\s\S]*","");
  text=Replace(text,@"\(\s*(?:Company\s+No|Registration\s+No|No\.?\s+Pendaftaran|No\.?\s*K/P)[\s\S]*","");
  text=Replace(text,@"\bYang beramal[\s\S]*","");
  text=Replace(text,@"\s*(?:&\s*(?:ANOR|ORS)|&\s*YANG LAIN)\s*$","");
  text=Clean(text).Trim(' ','(',')');
  text=Replace(text,@"\bSDN\.\s*BHD\.","SDN BHD");text=Replace(text,@"\bCO\.\s*LTD\b","CO LTD");
  return text;
 }
 internal static string[] Names(string text)=>Regex.Split(text,@"^[ \t]*(?:\d+[.)]|\(\d+\))[ \t\n]*",RegexOptions.Multiline,Timeout).Select(Name).Where(s=>s.Length>0).ToArray();
 internal static string PrimaryCaption(string header,bool industrial) {
  // Bound the primary caption: lower-court captions and quoted precedents are not new defendants.
  var stop=Match(header,industrial?@"^\s*(?:AWARD\s+NO|BEFORE|SEBELUM|DI HADAPAN|REFERENCE)\b":@"^\s*(?:\[\s*Dalam Mahkamah|GROUNDS OF|JUDGMENTS?\b|JUDGEMENTS?\b|CORAM|KORAM|JUDGE|JUDICIAL COMMISSIONER|HAKIM|PESURUHJAYA KEHAKIMAN|DATED|BERTARIKH|ALASAN PENGHAKIMAN)\b");
  return stop.Success?header[..stop.Index]:header;
 }
 internal static (string[] Left,string[] Right) Parties(string header,bool industrial) {
  var caption=PrimaryCaption(header,industrial);
  var between=Match(caption,@"^\s*(?:BETWEEN|ANTARA)\s*$");
  if(between.Success) {
   var sides=Regex.Split(caption[(between.Index+between.Length)..],@"^[ \t]*(?:AND|DAN|V\.?|LWN\.?)[ \t]*$",RegexOptions.IgnoreCase|RegexOptions.Multiline,Timeout);
   if(sides.Length>=2)return(Names(sides[0]),Names(string.Join("\n",sides.Skip(1))));
  }
  var separate=Match(caption,@"^[ \t]*(?<a>[^\n]+)\n[ \t]*(?:v\.?|lwn\.?)[ \t]*\n[ \t]*(?<b>[^\n]+)");
  if(separate.Success)return([Name(separate.Groups["a"].Value)],[Name(separate.Groups["b"].Value)]);
  var versus=Match(caption,@"^[ \t]*(?<a>[^\n]+?)\s+(?:v\.?|lwn\.?)\s+(?<b>[^\n]+?)[ \t]*$");
  if(versus.Success)return([Name(versus.Groups["a"].Value)],[Name(versus.Groups["b"].Value)]);
  return([],[]);
 }
 internal static string JudgeName(string text) {
  text=Replace(text,@"^\s*(?:\d+[.)]|[-•])\s*","");
  text=Replace(text,@"^\s*(?:Y\.?\s*A\.?\s*A?\.?|The Honourable|Yang Arif)\s+","");
  text=Replace(text,@"\s*[-,]?\s*(?:(?:Judicial Commissioner|Pesuruhjaya Kehakiman|Judge|Hakim|Chairman|Pengerusi)\b.*|JCA|FCJ|JC|J|PK|H)\s*$","");
  return Clean(text).Trim('(',')',' ',':',',').ToUpperInvariant();
 }
}
