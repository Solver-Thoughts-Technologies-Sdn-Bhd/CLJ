using System.Globalization;
using Microsoft.Extensions.Logging;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Parsing;

/// <summary>Industrial awards. Closing signature/date rules are deliberately independent of the cover's Before field.</summary>
public sealed class ILRUParser(ILogger<ILRUParser>? logger=null):CaseParserBase(logger) {
 public override string FileType=>"ILRU";
 protected override CaseRuleMetadata Extract(CaseTextDocument document,List<string> warnings,CancellationToken cancellationToken) {
  var parties=ParserText.Parties(document.Header,true);var number=ExtractCaseNumber(document.Header,warnings);
  var date=ExtractJudgementDate(document.Bottom,warnings);
  cancellationToken.ThrowIfCancellationRequested();
  return new(){CaseNumber=number.Number,CaseNumberDisplay=number.Display,
   Title=parties.Left.Length>0&&parties.Right.Length>0?parties.Left[0]+(document.IsMalay?" lwn. ":" v. ")+parties.Right[0]:"",
   Court=CourtNameNormalizer.NormalizeIndustrial(document,warnings),Judge=ExtractChairman(document.Bottom),JudgementDate=date};
 }
 public static (string Number,string Display) ExtractCaseNumber(string text,List<string>? warnings=null) {
  var award=ParserText.Match(text,@"\bAWARD\s+NO\.?\s*:?\s*(?<number>[\d/\-]+)\s+(?<connector>OF|TAHUN)\s+(?<year>\d{4})\b");
  var file=ParserText.Match(text,@"\[?\s*(?<label>CASE|KES)\s+NO\.?\s*:\s*(?<number>[^\]\n]+)\]?");
  var raw=ParserText.Clean(file.Groups["number"].Value);
  var bm=award.Success?award.Groups["connector"].Value.Equals("TAHUN",StringComparison.OrdinalIgnoreCase):file.Groups["label"].Value.Equals("KES",StringComparison.OrdinalIgnoreCase);
  var left=award.Success?(bm?$"AWARD NO. {award.Groups["number"].Value} TAHUN {award.Groups["year"].Value}":$"Award No {award.Groups["number"].Value} of {award.Groups["year"].Value}"):"";
  var right=file.Success?(bm?$"[KES NO: {raw}]":$"[Case No: {raw}]"):"";
  if(!award.Success)warnings?.Add("ILRU: award number/year was not identified; available case number retained.");
  if(!file.Success)warnings?.Add("ILRU: Case No/Kes No was not identified; available award number retained.");
  return(raw,string.Join(" ",new[]{left,right}.Where(s=>s.Length>0)));
 }
 public static string ExtractChairman(string bottom) {
  var signature=ParserText.Match(bottom,@"^[ \t]*\(?(?<name>[\p{L}][\p{L} .@'’/\-]+)\)?[ \t]*\n[ \t]*(?:Chairman|Pengerusi)\b");
  if(signature.Success)return ParserText.JudgeName(signature.Groups["name"].Value);
  var inline=ParserText.Match(bottom,@"^[ \t]*\(?(?<name>[\p{L}][\p{L} .@'’/\-]+?)\)?[ \t]+[-–][ \t]*(?:Chairman|Pengerusi)\b");
  return inline.Success?ParserText.JudgeName(inline.Groups["name"].Value):"";
 }
 private static readonly Dictionary<string,int> Months=new(StringComparer.OrdinalIgnoreCase) {
  ["JANUARY"]=1,["FEBRUARY"]=2,["MARCH"]=3,["APRIL"]=4,["MAY"]=5,["JUNE"]=6,["JULY"]=7,["AUGUST"]=8,["SEPTEMBER"]=9,["OCTOBER"]=10,["NOVEMBER"]=11,["DECEMBER"]=12,
  ["JANUARI"]=1,["FEBRUARI"]=2,["MAC"]=3,["MEI"]=5,["JUN"]=6,["JULAI"]=7,["OGOS"]=8,["OKTOBER"]=10,["DISEMBER"]=12
 };
 public static string ExtractJudgementDate(string bottom,List<string>? warnings=null) {
  var trigger=ParserText.Match(bottom,@"\b(?:HANDED\s+DOWN\s+AND\s+DATED\s+THIS|DITURUNKAN\s+DAN\s+BERTARIKH(?:\s+(?:PADA|PADA\s+HARI\s+INI))?)\s*:?\s*(?<date>[^\n]*(?:\n[^\n]+){0,2})");
  if(!trigger.Success){warnings?.Add("ILRU: closing judgment-date trigger was not identified.");return "";}
  var date=ParserText.Match(trigger.Groups["date"].Value,@"^\s*(?<day>\d{1,2})(?:ST|ND|RD|TH|HB)?\s*(?:(?:DAY\s+OF|HARI\s+BULAN|HARIBULAN)\s+)?(?<month>[\p{L}]+)\s+(?<year>\d{4})\b");
  if(date.Success&&Months.TryGetValue(date.Groups["month"].Value,out var month)&&int.TryParse(date.Groups["day"].Value,out var day)&&int.TryParse(date.Groups["year"].Value,out var year)&&year>=1&&year<=9999&&day>=1&&day<=DateTime.DaysInMonth(year,month))return day.ToString("00",CultureInfo.InvariantCulture)+" "+date.Groups["month"].Value.ToUpperInvariant()+" "+year.ToString("0000",CultureInfo.InvariantCulture);
  warnings?.Add("ILRU: date after closing trigger is missing or invalid; no date was invented.");return "";
 }
}
