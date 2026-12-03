using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf;
public class MetadataExtractor {
 public static Match Match(string input, string pattern) => Regex.Match(input, pattern, RegexOptions.IgnoreCase | RegexOptions.Multiline, TimeSpan.FromSeconds(2));
 public static string Clean(string s) => Regex.Replace(s, @"\s+", " ", RegexOptions.None, TimeSpan.FromSeconds(2)).Trim();
 public CaseMetadata Extract(string header, string tail, string id, string language = DocumentLanguages.English) {
  if (language == DocumentLanguages.BahasaMalaysia) return new BahasaMetadataExtractor().Extract(header,tail,id);
  if (language != DocumentLanguages.English) throw new ArgumentException("Unsupported language.", nameof(language));
  var m = new CaseMetadata { DocumentId=id };
  var caseMatch=LegalKeywordCatalog.For("en").CaseNumber.Match(header);
  m.CaseNumber=caseMatch.Groups["v"].Value;
  if(caseMatch.Success) m.CaseNumberLabel=Clean(caseMatch.Groups["label"].Value);
  if(Match(header,@"^\s*DALAM MAHKAMAH").Success) m.Warnings.Add("The PDF appears to be Bahasa Malaysia but English was selected. Re-upload with Bahasa Malaysia for correct parsing.");
  var court=Match(header,@"^\s*IN THE (?<v>[^\n]*COURT[^\n]*)").Groups["v"].Value;
  m.Court=Clean(court).Replace(" OF "," ").Replace(" IN ",", ");
  var block=Match(header,@"\bBETWEEN\b(?<v>[\s\S]*?)(?:GROUNDS OF|JUDGMENT|JUDGEMENT|ALASAN PENGHAKIMAN)").Groups["v"].Value;
  var sides=Regex.Split(block,@"(?im)^\s*AND\s*$",RegexOptions.None,TimeSpan.FromSeconds(2));
  if(sides.Length>=2) {
   m.Parties.AddRange(ParseParties(sides[0],"PLAINTIFF"));
   m.Parties.AddRange(ParseParties(string.Join("\nAND\n",sides.Skip(1)),"DEFENDANT"));
  }
  var plaintiffs=m.Parties.Where(p=>p.Role=="PLAINTIFF").ToList();
  var defendants=m.Parties.Where(p=>p.Role=="DEFENDANT").ToList();
  if(plaintiffs.Count>0 && defendants.Count>0) m.Title=plaintiffs[0].Name+" v. "+defendants[0].Name+(defendants.Count==2?" & ANOR":defendants.Count>2?" & ORS":"");
  m.JudgmentDate=Clean(Match(tail,@"\bDated\s*:?\s*(?<v>\d{1,2}\s+[A-Za-z]+\s+\d{4})").Groups["v"].Value).ToUpperInvariant();
  m.Judge=Clean(Match(tail,@"^\s*\(?(?<v>[A-Z][A-Z .@'’/-]+)\)?\s*\n\s*Judge\b").Groups["v"].Value);
  if(m.Judge.Length>0) m.Judge+=" J";
  m.Counsel=Match(tail,@"\bCounsel\s*:\s*(?<v>[\s\S]*)").Groups["v"].Value.Trim();
  foreach(var field in new[]{("Case number",m.CaseNumber),("Party title",m.Title),("Court",m.Court),("Judge",m.Judge),("Judgment date",m.JudgmentDate),("Counsel",m.Counsel)})
   if(string.IsNullOrWhiteSpace(field.Item2)) m.Warnings.Add(field.Item1+" was not identified. Review the PDF before publishing.");
  m.Warnings.Add("Language follows automatic detection or the selected override. Publication category, country and website list are configured defaults, not inferred legal facts. Citation is derived from the document ID when it matches a supported CLJU/ILRU/SMCU publication ID.");
  return m;
 }
 private static IEnumerable<Party> ParseParties(string s,string role) {
  s=Regex.Replace(s,@"[…\.]+\s*(?:PLAINTIFFS?|DEFENDANTS?|APPELLANTS?|RESPONDENTS?)\b","",RegexOptions.IgnoreCase,TimeSpan.FromSeconds(2));
  var entries=Regex.Split(s,@"(?m)^\s*\d+\.\s*",RegexOptions.None,TimeSpan.FromSeconds(2));
  foreach(var entry in entries) {
   if(string.IsNullOrWhiteSpace(entry)) continue;
   // Balance the outer Company No. parentheses; do not strip the inner (4086-K).
   var company = "";
   var start = Match(entry, @"\(Company\s+No\.?\s*:\s*");
   if (start.Success) {
    var depth = 1; var end = start.Index + start.Length;
    for (; end < entry.Length; end++) {
     if (entry[end] == '(') depth++;
     if (entry[end] == ')' && --depth == 0) break;
    }
    company = Clean(entry[(start.Index + start.Length)..end]);
   }
   var name=Clean(Regex.Replace(entry,@"\(Company\s+No\.?[\s\S]*","",RegexOptions.IgnoreCase,TimeSpan.FromSeconds(2)));
   name=Regex.Replace(name,@"\bSDN\.\s*BHD\.","SDN BHD",RegexOptions.IgnoreCase,TimeSpan.FromSeconds(2));
   if(name.Length>0) yield return new Party(name,role,company);
  }
 }
}
