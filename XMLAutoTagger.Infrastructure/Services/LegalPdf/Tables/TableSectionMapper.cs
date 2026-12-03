using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig.Content;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;

/// <summary>Reading-order context tracker. It never changes PDF page numbers or table cells.
/// Explicit source headings are preferred; a preceding-paragraph topic is the fallback.</summary>
public sealed class TableSectionMapper
{
 private static readonly TimeSpan Timeout=TimeSpan.FromSeconds(1);
 private string? heading;
 private string headingSource="heading";
 private readonly StringBuilder paragraph=new();
 private ContextLine? previous;
 private bool previousWasHeading;
 private sealed record ContextLine(string Text,double Y,double Left,double Right,double Size,bool Bold,int Page);
 private static readonly Regex Numbered=new(@"^\[\d{1,3}\]\s*",RegexOptions.Compiled,Timeout);
 private static readonly Regex TopicHeading=new(@"^(?:Saksi-saksi\b|Senarai\b|Butiran\b|Pertuduhan (?:ke atas|terhadap)\b|Latar Belakang\b|Kes Predikat\b|Dapatan Mahkamah\b|Kesimpulan\b|Pendahuluan\b|PENDAHULUAN\b|FAKTA MATERIAL\b|REFERENCE$|AWARD(?: NO\.)?\b|(?:SECTION|PART|SCHEDULE|SEKSYEN|BAHAGIAN|JADUAL)\s+\w+|(?:Witnesses|Background|Findings|Conclusion|Introduction|Evidence)\b)",RegexOptions.Compiled|RegexOptions.IgnoreCase,Timeout);

 public void Map(Page page,IReadOnlyList<ExtractedTable> tables)
 {
  var regions=tables.Select(t=>new TableRegion(page.Number,t.Left,t.Bottom,t.Right,t.Top)).ToArray();
  var outside=page.Letters.Where(l=>!regions.Any(r=>GeometricTableExtractor.CenterX(l)>=r.Left-.2&&GeometricTableExtractor.CenterX(l)<=r.Right+.2&&GeometricTableExtractor.CenterY(l)>=r.Bottom-.2&&GeometricTableExtractor.CenterY(l)<=r.Top+.2));
  var lines=GeometricTableExtractor.TextLines(outside).Select(letters=>{
   var size=letters.Average(l=>l.PointSize);
   var bold=letters.Count(l=>(l.FontName??"").Contains("Bold",StringComparison.OrdinalIgnoreCase))/(double)letters.Count>.65;
   return new ContextLine(CellTextCleaner.Clean(GeometricTableExtractor.ReadLine(letters)),letters.Average(l=>l.StartBaseLine.Y),letters.Min(l=>l.StartBaseLine.X),letters.Max(l=>l.EndBaseLine.X),size,bold,page.Number);
  }).Where(l=>l.Y>35&&l.Y<page.Height-35&&!Artifact(l.Text)).OrderByDescending(l=>l.Y).ToList();
  var ordered=tables.OrderByDescending(t=>t.Top).ThenBy(t=>t.Left).ToArray();var cursor=0;
  foreach(var table in ordered) {
   while(cursor<lines.Count&&lines[cursor].Y>table.Top){Observe(lines[cursor],cursor+1<lines.Count?lines[cursor+1]:null,page.Width);cursor++;}
   if(!string.IsNullOrWhiteSpace(heading)){table.SectionTitle=heading;table.SectionSource=headingSource;}
   else if(paragraph.Length>0){table.SectionTitle=CoreTopic(paragraph.ToString());table.SectionSource="preceding-paragraph";}
   else {table.SectionTitle="General";table.SectionSource="general";}
   // Table content is not section context for the next table.
   previousWasHeading=false;
  }
  while(cursor<lines.Count){Observe(lines[cursor],cursor+1<lines.Count?lines[cursor+1]:null,page.Width);cursor++;}
 }
 private static bool Artifact(string text)=>text.Length==0||Regex.IsMatch(text,@"^\d+$|^\[\d{4}\]\s*(?:CLJU|ILRU|SMCU)\b|^Legal Network Series$|^S/N\b|^\*\*Note|^Kand\.|^\d{2}/\d{2}/\d{4}\s+\d{2}:",RegexOptions.IgnoreCase,Timeout);
 private void Observe(ContextLine line,ContextLine? next,double pageWidth)
 {
  var text=line.Text;var numbered=Numbered.IsMatch(text);
  var words=text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length;
  var endsSentence=Regex.IsMatch(text,@"[.;:?!]$",RegexOptions.None,Timeout);
  var gap=previous!=null&&previous.Page==line.Page?previous.Y-line.Y:double.PositiveInfinity;
  var continuingProse=previous!=null&&!previousWasHeading&&previous.Page==line.Page&&gap<line.Size*1.8&&!Regex.IsMatch(previous.Text,@"[.;:?!]$",RegexOptions.None,Timeout);
  var known=TopicHeading.IsMatch(text)&&words<=26&&!endsSentence&&!numbered&&char.IsUpper(text[0]);
  var isolated=gap>line.Size*1.65&&(next==null||line.Y-next.Y>line.Size*1.65);
  var upper=text.Any(char.IsLetter)&&text.Where(char.IsLetter).All(char.IsUpper);
  var looksHeading=!numbered&&!endsSentence&&words<=26&&(known||line.Bold&&!continuingProse||upper&&!continuingProse);
  var wrap=previousWasHeading&&previous!=null&&previous.Page==line.Page&&gap<line.Size*1.9&&
   (line.Bold&&previous.Bold||char.IsLower(text[0])&&words<=8)&&!numbered&&!endsSentence&&
   (heading+" "+text).Split(' ',StringSplitOptions.RemoveEmptyEntries).Length<=26;
  if(wrap) {
   heading=CellTextCleaner.Clean(heading+" "+text);paragraph.Clear();previousWasHeading=true;
  } else if(looksHeading) {
   heading=text;headingSource=line.Bold?"font-heading":"layout-heading";paragraph.Clear();previousWasHeading=true;
  } else {
   if(numbered||gap>line.Size*2.1)paragraph.Clear();
   if(paragraph.Length>0)paragraph.Append(' ');paragraph.Append(Numbered.Replace(text,""));previousWasHeading=false;
  }
  previous=line;
 }
 private static string CoreTopic(string text)
 {
  text=CellTextCleaner.Clean(text);
  text=Regex.Replace(text,@"^(?:Berikut\s+adalah\s+|The following\s+(?:is|are)\s+)","",RegexOptions.IgnoreCase,Timeout);
  text=Regex.Replace(text,@"\s+(?:adalah\s+seperti\s+yang\s+berikut|are\s+as\s+follows)\s*:?$","",RegexOptions.IgnoreCase,Timeout).Trim().TrimEnd(':','.',';');
  var sentence=Regex.Match(text,@"^.*?(?=[.!?](?:\s|$)|$)",RegexOptions.None,Timeout).Value;
  if(sentence.Length>0)text=sentence;
  var words=text.Split(' ',StringSplitOptions.RemoveEmptyEntries);
  if(words.Length>24)text=string.Join(" ",words.Take(24));
  return string.IsNullOrWhiteSpace(text)?"General":text;
 }
}
