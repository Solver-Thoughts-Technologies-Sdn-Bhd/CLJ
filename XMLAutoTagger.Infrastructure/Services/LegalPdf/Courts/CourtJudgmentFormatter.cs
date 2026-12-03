using System.Xml.Linq;
using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Courts;

public static class CourtJudgmentFormatter
{
 private static string C(string s)=>MetadataExtractor.Clean(s);
 private static XElement P(string s,bool bold=false,bool center=false) {
  var p=new XElement("p",bold?new XElement("b",s):s);if(center)p.SetAttributeValue("align","center");return p;
 }
 public static XElement Industrial(CaseMetadata m,IReadOnlyList<string> pages)
 {
  var text=string.Join("\n",pages);var j=new XElement("JUDGEMENT");
  j.Add(P("INDUSTRIAL COURT OF MALAYSIA",true,true),P("[CASE NO: "+m.CaseNumber+"]",true,true));
  if(m.Parties.Count>=2)j.Add(P("Between",true,true),P(m.Parties[0].Name,true,true),P("And",true,true),P(m.Parties[1].Name,true,true));
  var award=MetadataExtractor.Match(text,@"AWARD NO\.\s*\d+\s+OF\s+\d{4}");if(award.Success)j.Add(P(C(award.Value),true,true));
  var reference=MetadataExtractor.Match(text,@"^\s*REFERENCE\s*\n(?<v>[\s\S]*?)(?=^\s*AWARD\s*$)");
  if(reference.Success)j.Add(P("REFERENCE",true),P(C(reference.Groups["v"].Value)));
  j.Add(P("AWARD",true,true));
  var signature=MetadataExtractor.Match(text,@"^\s*HANDED DOWN AND DATED[\s\S]*");
  var end=signature.Success?signature.Index:text.Length;
  var main=text[..end];var paragraphs=Regex.Matches(main,@"(?m)^\s*\[(?<n>\d+)\]\s*(?<v>[\s\S]*?)(?=^\s*\[\d+\]|\z)",RegexOptions.None,TimeSpan.FromSeconds(2));
  foreach(Match paragraph in paragraphs)j.Add(new XElement("p",new XElement("b","["+paragraph.Groups["n"].Value+"]")," "+C(paragraph.Groups["v"].Value)));
  if(signature.Success)foreach(var line in signature.Value.Split('\n').Select(C).Where(s=>s.Length>0))j.Add(P(line,line.StartsWith("HANDED")||line.StartsWith('('),true));
  return j;
 }
 public static XElement CriminalMalay(CaseMetadata m,IReadOnlyList<string> pages)=>CriminalEditorialFormatter.Format(m,pages);
}
