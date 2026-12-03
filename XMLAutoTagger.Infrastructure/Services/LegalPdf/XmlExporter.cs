using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Courts;
using System.Globalization;
using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf;
public class XmlExporter {
 public string Export(CaseMetadata m, IReadOnlyList<string> pages) {
  var root=new XElement(m.DocumentId);
  var citation=Regex.Match(m.DocumentId,@"^(CLJU|ILRU|SMCU)_(\d{4})_(\d+)$",RegexOptions.None,TimeSpan.FromSeconds(2));
  root.Add(citation.Success?new XElement("CITATION","[",new XElement("YEAR",citation.Groups[2].Value),"]",new XElement("DB",citation.Groups[1].Value),citation.Groups[3].Value):new XElement("CITATION"));
  root.Add(new XElement("PDF",@"pdf\"+m.DocumentId+".pdf"),new XElement("CATEGORY","MYLAWBOX,CLJCOM"),new XElement("LANGUAGE",m.Language),new XElement("COUNTRY",m.Country),new XElement("WEBSITELIST",m.Classification?.CourtId=="industrial"?"CLJLAW,CLJPRIME,LABOURLAWBOX":"CLJLAW,CLJPRIME"),
   new XElement("TITLE",m.Title),new XElement("COURT",m.Court),new XElement("JUDGE",m.Judge),new XElement("CASENUMBER",m.CaseNumberDisplay ?? (m.CaseNumber.Length>0?"["+m.CaseNumberLabel+" "+m.CaseNumber+"]":"")),new XElement("JUDGEMENTDATE",m.JudgmentDate),
   new XElement("HEADNOTES",new XElement("CATCHWORDS",new XElement("SUBJECT")),CounselFormatter.Format(m.Counsel,m.Detection==null?m.Language:m.CounselLanguage)));
  var code=m.Language==DocumentLanguages.BahasaMalaysia?"ms":"en";
  var detection=m.Detection;
  var metadata=new XElement("metadata",new XAttribute("primaryLanguage",code),
   new XAttribute("coverLanguage",detection?.CoverLanguage??code),
   new XAttribute("coverMethod",detection?.CoverMethod??"unspecified"),
   new XAttribute("coverFallback",(detection?.CoverIsFallback??false)?"true":"false"),
   new XAttribute("detectedPrimaryLanguage",detection?.PrimaryLanguage??code),
   new XAttribute("mode",detection==null?"unspecified":m.LanguageOverridden?"override":"automatic"),
   new XAttribute("confidence",(detection?.Confidence??0).ToString("0.0000",CultureInfo.InvariantCulture)),
   new XAttribute("mixed",(detection?.IsMixed??false)?"true":"false"),
   new XAttribute("fallback",(detection?.IsFallback??false)?"true":"false"),new XElement("language",code));
  if(m.ActNumber!=null)metadata.Add(new XElement("actNumber",m.ActNumber));
  if(m.Classification is {} classification) {
   if(classification.CourtId!=null){metadata.SetAttributeValue("courtId",classification.CourtId);metadata.SetAttributeValue("courtFamily",CourtCatalog.Find(classification.CourtId)?.Family);}
   if(classification.TrialType!=null)metadata.SetAttributeValue("trialType",classification.TrialType);
   if(classification.PublicationType!=null)metadata.SetAttributeValue("publicationType",classification.PublicationType);
   metadata.SetAttributeValue("classificationStatus",classification.NeedsReview?"needs-review":classification.Source);
  }
  var editorialCriminal=m.Classification?.TrialType=="CRIMINAL"&&m.Language==DocumentLanguages.BahasaMalaysia;
  if(!editorialCriminal)root.Add(metadata);
  if(!editorialCriminal&&m.ExtractedTables.Count>0)root.Add(XElement.Parse(TableXmlExporter.Export(m.ExtractedTables)));
  if(!editorialCriminal&&m.Structures.Count>0)root.Add(new XElement("structure",m.Structures.Select(s=>new XElement(s.Type,
   new XAttribute("number",s.Number),new XAttribute("sourcePage",s.Page),s.Title))));
  if(m.Classification?.CourtId=="industrial")root.Add(CourtJudgmentFormatter.Industrial(m,pages));
  else if(m.Classification?.TrialType=="CRIMINAL"&&m.Language==DocumentLanguages.BahasaMalaysia)root.Add(CourtJudgmentFormatter.CriminalMalay(m,pages));
  else if(m.Detection!=null && m.HeaderLanguage!=code) root.Add(MixedJudgmentFormatter.Format(m,pages));
  else root.Add(m.Language == DocumentLanguages.BahasaMalaysia ? new BahasaJudgmentFormatter().Format(m,pages) : new JudgmentFormatter().Format(m,pages));
  // XElement escapes PDF text; only application-created inline markup is emitted.
  return editorialCriminal?SmcuPublicationContract.Serialize(root):"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n"+root.ToString();
 }
}
