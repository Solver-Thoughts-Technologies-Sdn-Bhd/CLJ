using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Parsing;

/// <summary>CLJU primary-caption metadata. Does not infer defendants from body allegations or cited cases.</summary>
public sealed class CLJUParser(ILogger<CLJUParser>? logger=null):CaseParserBase(logger) {
 public override string FileType=>"CLJU";
 protected override CaseRuleMetadata Extract(CaseTextDocument document,List<string> warnings,CancellationToken cancellationToken) {
  var header=document.Header;var tail=document.Bottom;var parties=ParserText.Parties(header,false);
  var number=ExtractCaseNumber(header);var title=GenerateTitle(parties.Left,parties.Right,document.IsMalay,ParserText.PrimaryCaption(header,false));
  cancellationToken.ThrowIfCancellationRequested();
  return new(){CaseNumber=number.Number,CaseNumberDisplay=number.Display,Title=title,Court=CourtNameNormalizer.NormalizeClju(header),Judge=ExtractJudges(header,tail,warnings),JudgementDate=ParserText.Clean(ParserText.Match(tail,@"\b(?:Dated|Bertarikh(?:\s+pada)?)\s*:?\s*(?<v>\d{1,2}\s+[\p{L}]+\s+\d{4})").Groups["v"].Value).ToUpperInvariant()};
 }
 public static (string Number,string Display) ExtractCaseNumber(string text) {
  var m=ParserText.Match(text,@"\[?\s*(?<label>(?:SUIT|CIVIL\s+SUIT|CASE|APPEAL|RAYUAN|GUAMAN|KES)\s+NO\.?\s*:?)[ \t]*(?<number>[A-Z0-9][A-Z0-9()./\-]*(?:[ \t]*-[ \t]*[A-Z0-9()./\-]+)*)");
  if(!m.Success)return("","");
  var number=ParserText.Clean(m.Groups["number"].Value);number=ParserText.Replace(number,@"\s*-\s*","-");
  var label=ParserText.Clean(m.Groups["label"].Value).ToUpperInvariant();label=ParserText.Replace(label,@"\s*:\s*$",":");if(!label.EndsWith(':'))label+=":";
  return(number,"["+label+" "+number+"]");
 }
 public static string GenerateTitle(IReadOnlyList<string> plaintiffs,IReadOnlyList<string> defendants,bool malay,string caption="") {
  if(plaintiffs.Count==0||defendants.Count==0)return "";
  // ANOR is intentionally used for every count > 1, as requested (never ORS).
  var multiple=defendants.Count>1||ParserText.Match(caption,@"(?:&\s*(?:ANOR|ORS)|&\s*YANG LAIN)\s*(?:\n|$)").Success;
  return plaintiffs[0]+(malay?" lwn. ":" v. ")+defendants[0]+(multiple?" & ANOR":"");
 }
 private static string SignatureName(string name,string role) {
  var cleaned=ParserText.JudgeName(name);
  if(role.StartsWith("Pesuruhjaya",StringComparison.OrdinalIgnoreCase)||role.Equals("Hakim",StringComparison.OrdinalIgnoreCase))cleaned=ParserText.Replace(cleaned,@"\b(?:BIN|BINTI)\s+","");
  return cleaned+(role.StartsWith("Pesuruhjaya",StringComparison.OrdinalIgnoreCase)?" PK":role.StartsWith("Judicial",StringComparison.OrdinalIgnoreCase)?" JC":role.Equals("Hakim",StringComparison.OrdinalIgnoreCase)?" H":" J");
 }
 public static string ExtractJudges(string header,string tail,List<string>? warnings=null) {
  var coram=ParserText.Match(header,@"^[ \t]*(?:CORAM|KORAM)\s*:?[ \t]*(?<v>[^\n]*)");
  if(coram.Success) {
   var rest=coram.Groups["v"].Value+"\n"+header[(coram.Index+coram.Length)..];
   var stop=ParserText.Match(rest,@"^\s*(?:BETWEEN|ANTARA|SUIT\s+NO|RAYUAN\s+NO|CASE\s+NO|COUNSEL|PEGUAM|GROUNDS\s+OF|JUDGMENT|JUDGEMENT|ALASAN|BEFORE|DATED|BERTARIKH)\b");if(stop.Success)rest=rest[..stop.Index];
   var names=Regex.Split(rest,@"\n|;|,",RegexOptions.None,ParserText.Timeout).Select(ParserText.JudgeName).Where(n=>n.Length>1&&n.Any(char.IsLetter)&&!ParserText.Match(n,@"^(?:HAKIM|JUDGE|JCA|FCJ|PANEL|MAHKAMAH|COURT)\b").Success).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToArray();
   if(names.Length>0)return string.Join(", ",names);
   warnings?.Add("CLJU: Coram/Koram section exists but no bench names were identified.");
  }
  // Closing signature is preferred to names appearing in cover quotations or counsel lists.
  foreach(var region in new[]{tail,header}) {
   var before=ParserText.Match(region,@"^[ \t]*\(?(?<name>[\p{L}][\p{L} .@'’/\-]+)\)?[ \t]*\n[ \t]*(?<role>Judge|Judicial\s+Commissioner|Hakim|Pesuruhjaya\s+Kehakiman)\b");
   if(before.Success)return SignatureName(before.Groups["name"].Value,before.Groups["role"].Value);
   var after=ParserText.Match(region,@"^[ \t]*(?<role>Judicial\s+Commissioner|Judge|Pesuruhjaya\s+Kehakiman|Hakim)\s*:[ \t]*(?<name>[^\n]+)");
   if(after.Success)return SignatureName(after.Groups["name"].Value,after.Groups["role"].Value);
  }
  return "";
 }
}
