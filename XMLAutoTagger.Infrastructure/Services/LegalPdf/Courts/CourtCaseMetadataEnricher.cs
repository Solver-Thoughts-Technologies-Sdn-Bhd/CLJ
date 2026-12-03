using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Courts;
public static class CourtCaseMetadataEnricher
{
 private static string C(string s)=>MetadataExtractor.Clean(s);
 private static Match M(string s,string pattern)=>MetadataExtractor.Match(s,pattern);
 public static void Enrich(CaseMetadata m,string header,string tail,CourtClassification classification)
 {
  m.Country="MALAYSIA";
  if(classification.CourtId=="international") {
   var evidence=classification.Evidence.ToUpperInvariant();
   m.Country=new[]{"SINGAPORE","AUSTRALIA","INDIA","CANADA","NEW ZEALAND","SOUTH AFRICA","UNITED KINGDOM","UNITED STATES"}.FirstOrDefault(evidence.Contains)??"";
   if(m.Country.Length==0)m.Warnings.Add("International jurisdiction identified, but no country was established from the court heading. Country left empty; review jurisdiction metadata.");
  }
  if(string.IsNullOrEmpty(m.Court)&&CourtCatalog.Find(classification.CourtId)!=null)m.Court=classification.Evidence.ToUpperInvariant();
  if(classification.CourtId=="industrial") {
   var parties=M(header,@"\bBetween\s+(?<a>[\s\S]*?)\s+And\s+(?<b>[\s\S]*?)\s+AWARD\s+NO\.");
   if(parties.Success) {
    var claimant=C(parties.Groups["a"].Value);var company=C(parties.Groups["b"].Value);
    m.Parties=[new(claimant,"CLAIMANT",""),new(company,"COMPANY","")];m.Title=claimant+" v. "+company;
   }
   m.Court=C(M(header,@"Venue\s*:\s*(?<v>[^\n]+)").Groups["v"].Value).Replace("Industrial Court Malaysia","INDUSTRIAL COURT",StringComparison.OrdinalIgnoreCase).ToUpperInvariant();
   if(m.Court.Length==0)m.Court="INDUSTRIAL COURT";
   m.Judge=C(M(header,@"Before\s*:\s*(?:Y\.A\.\s*)?(?:Puan\s*|Tuan\s*)?(?<v>[^\n]+?)\s*[-–]\s*Chairman").Groups["v"].Value).ToUpperInvariant();
   m.CaseNumber=M(header,@"CASE NO\s*:\s*(?<v>[^\]\r\n]+)").Groups["v"].Value;m.CaseNumberLabel="CASE NO:";
   var award=C(M(header,@"AWARD NO\.\s*\d+\s+OF\s+\d{4}").Value);
   m.CaseNumberDisplay=award+" [CASE NO: "+m.CaseNumber+"]";
   var date=M(tail,@"DATED THIS\s+(?<day>\d{1,2})\s*(?:st|nd|rd|th)?\s+DAY OF\s+(?<month>[A-Z]+)\s+(?<year>\d{4})");
   if(date.Success)m.JudgmentDate=date.Groups["day"].Value.PadLeft(2,'0')+" "+date.Groups["month"].Value.ToUpperInvariant()+" "+date.Groups["year"].Value;
   m.Counsel=M(header,@"Representation\s*:\s*(?<v>[\s\S]*?)(?=\bREFERENCE\b)").Groups["v"].Value.Trim();
  }
  if(classification.TrialType=="CRIMINAL"&&m.Language==DocumentLanguages.BahasaMalaysia) {
   var numbers=Regex.Matches(header,@"\[KES\s+TANGKAP[^\]]+\]",RegexOptions.IgnoreCase,TimeSpan.FromSeconds(2)).Select(x=>C(x.Value).Trim('[',']')).Distinct().ToArray();
   if(numbers.Length>0) {
    m.CaseNumber=string.Join(" & ",numbers.Select(n=>M(n,@"NO:\s*(?<v>.*)").Groups["v"].Value));
    m.CaseNumberLabel="KES TANGKAP: NO:";
    m.CaseNumberDisplay="["+string.Join(" & ",numbers.Select(n=>Regex.Replace(n,@"KES TANGKAP\s*:?\s*NO:","KES TANGKAP: NO:",RegexOptions.IgnoreCase,TimeSpan.FromSeconds(1))))+"]";
   }
   var accused=C(M(header,@"\bANTARA\s+PENDAKWA\s+RAYA\s+lwn\.?\s+(?<v>[^\[\n]+)").Groups["v"].Value);
   if(accused.Length>0){m.Parties=[new("PENDAKWA RAYA","PENDAKWA",""),new(accused,"TERTUDUH","")];m.Title="PP lwn. "+accused;}
   var court=C(M(header,@"DALAM\s+(?<v>MAHKAMAH SESYEN[^\n]+)").Groups["v"].Value);
   if(court.Length>0)m.Court=court.Replace(" DI ",", ");
   var judge=C(M(tail,@"\((?<v>[^)\n]+)\)\s*\n\s*Hakim Mahkamah Sesyen").Groups["v"].Value);
   if(judge.Length>0)m.Judge=judge.ToUpperInvariant()+" HS";
   m.Counsel=""; // No counsel block in supplied criminal judgment; never invent names.
  }
  foreach(var f in new[]{("Case number",m.CaseNumber),("Party title",m.Title),("Court",m.Court),("Judge",m.Judge),("Judgment date",m.JudgmentDate),("Counsel",m.Counsel)})
   if(f.Item2.Length>0)m.Warnings.RemoveAll(w=>w.StartsWith(f.Item1+" was not identified"));
 }
}
