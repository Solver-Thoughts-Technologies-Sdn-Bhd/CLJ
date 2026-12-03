using System.Text.RegularExpressions;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf;

/// <summary>Separate translated cover from body. Retains cover text rather than feeding it
/// into a body-language party parser. The existing monolingual formatting remains unchanged.</summary>
public static class MixedJudgmentFormatter
{
 public static XElement Format(CaseMetadata metadata,IReadOnlyList<string> pages)
 {
  var text=string.Join("\n",pages);
  var heading=MetadataExtractor.Match(text,@"^\s*(?:GROUNDS OF JUDG(?:MENT|EMENT)|ALASAN PENGHAKIMAN)\s*$");
  var primary=metadata.Language==DocumentLanguages.BahasaMalaysia?"ms":"en";
  var expectedTitle=LegalKeywordCatalog.For(primary).JudgmentTitle;
  string cover,body,displayTitle;
  if(heading.Success) {cover=text[..heading.Index];body=text[(heading.Index+heading.Length)..];displayTitle=heading.Value.Trim();}
  else {cover=pages[0];body=string.Join("\n",pages.Skip(1));displayTitle=expectedTitle;}
  var parsed=primary=="ms"?new BahasaJudgmentFormatter().Format(metadata,[expectedTitle+"\n"+body]):new JudgmentFormatter().Format(metadata,[expectedTitle+"\n"+body]);
  // Synthetic body-only input must not create a second party table from cover metadata.
  foreach(var node in parsed.Elements().Where(e=>e.Name=="TITLEPARTY"||e.Name=="table").ToList())node.Remove();
  var title=parsed.Elements("p").FirstOrDefault(p=>p.Element("b")?.Value==expectedTitle);
  if(title?.Element("b") is { } bold)bold.Value=displayTitle;
  parsed.AddFirst(new XElement("cover",new XAttribute("language",metadata.HeaderLanguage),new XElement("p",cover.Trim())));
  metadata.Warnings.Add("Translated cover is preserved in JUDGEMENT/cover; the body is parsed using the primary-language strategy. Review cover typography manually.");
  return parsed;
 }
}
