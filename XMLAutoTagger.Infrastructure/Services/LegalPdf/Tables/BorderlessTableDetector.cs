using System.Text.RegularExpressions;
using UglyToad.PdfPig.Content;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;

internal static class BorderlessTableDetector
{
 private static readonly TimeSpan Timeout=TimeSpan.FromSeconds(1);
 private static readonly Regex Speaker=new(@"^(?<label>DC(?:\s+[A-Z][A-Z ]{1,30})?|DPP|TPR|SP\d+|SD\d+|PW\d+|DW\d+)\s*:",RegexOptions.Compiled,Timeout);
 private static readonly Regex Key=new(@"^(?<label>Before|Venue|Date of Reference|Dates? of Mention|Date of Mediation|Representation)\s*:",RegexOptions.Compiled|RegexOptions.IgnoreCase,Timeout);
 public static IEnumerable<ExtractedTable> Extract(Page page,IReadOnlyList<ExtractedTable> ruled)
 {
  var result=new List<ExtractedTable>();ExtractedTable? active=null;List<string>? content=null;var contentBold=false;
  void FinishRow() {
   if(active==null||content==null||active.Rows.Count==0)return;
   var row=active.Rows[^1];var last=row.Cells[^1];var value=CellTextCleaner.Clean(string.Join("\n",content));
   var breaks=active.Method=="key-value"&&row.Cells[0].Text=="Representation";
   if(breaks)value=Regex.Replace(value,@"\s+(?=For the company)","\n",RegexOptions.IgnoreCase,Timeout);
   row.Cells[^1]=last with{Text=value,PreserveBreaks=breaks,Bold=contentBold};content=null;
  }
  void Finish() {FinishRow();if(active!=null&&active.Rows.Count>=2)result.Add(active);active=null;}
  foreach(var line in GeometricTableExtractor.TextLines(page.Letters)) {
   var y=line.Average(l=>l.StartBaseLine.Y);var x=line.Min(l=>l.StartBaseLine.X);
   if(y<35||y>page.Height-55)continue;
   if(ruled.Any(t=>y<t.Top&&y>t.Bottom&&x>=t.Left-2&&x<=t.Right+2)){Finish();continue;}
   var text=GeometricTableExtractor.ReadLine(line).Trim();
   var allBold=line.Where(l=>!string.IsNullOrWhiteSpace(l.Value)).All(l=>(l.FontName??"").Contains("Bold",StringComparison.OrdinalIgnoreCase));
   if(Regex.IsMatch(text,@"^\d+$|^\[\d{4}\].*(?:SMCU|CLJU)|^Legal Network Series$",RegexOptions.IgnoreCase,Timeout))continue;
   var speaker=Speaker.Match(text);var key=Key.Match(text);var match=speaker.Success?speaker:key;
   if(match.Success) {
    var method=speaker.Success?"dialogue":"key-value";
    if(active!=null&&active.Method!=method)Finish();
    active??=new ExtractedTable{FirstPage=page.Number,LastPage=page.Number,ColumnCount=method=="dialogue"?2:3,Left=x,Right=line.Max(l=>l.EndBaseLine.X),Top=y+12,Bottom=y-4,Method=method};
    FinishRow();var label=match.Groups["label"].Value.Trim();
    var cells=method=="dialogue"?new List<TableCell>{new(0,1,1,label+":",Bold:allBold),new(1,1,1,"")}:new List<TableCell>{new(0,1,1,label),new(1,1,1,":"),new(2,1,1,"")};
    active.Rows.Add(new(false,cells));content=[text[match.Length..].Trim()];contentBold=allBold;active.Bottom=y-4;
   } else if(active!=null) {
    if(Regex.IsMatch(text,@"^\[\d+\]|^(?:REFERENCE|AWARD|ALASAN PENGHAKIMAN)$",RegexOptions.IgnoreCase,Timeout)){Finish();continue;}
    if(Regex.IsMatch(text,@"^[….]+$",RegexOptions.None,Timeout)) {
     FinishRow();active.Rows.Add(new(false,[new(0,1,1,text),new(1,1,1,"")]));
    } else {
     if(content==null){content=[];contentBold=allBold;}else contentBold&=allBold;content.Add(text);
    }
    active.Bottom=y-4;active.Right=Math.Max(active.Right,line.Max(l=>l.EndBaseLine.X));
   }
  }
  Finish();return result;
 }
}
