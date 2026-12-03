namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Parsing;

/// <summary>Whitespace/case-insensitive dictionary for exact editorial forms plus conservative court-line fallbacks.</summary>
public static class CourtNameNormalizer {
 public static IReadOnlyDictionary<string,string> Mappings {get;}=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
  ["IN THE HIGH COURT OF MALAYA IN KUALA LUMPUR"]="HIGH COURT MALAYA, KUALA LUMPUR",
  ["DALAM MAHKAMAH TINGGI MALAYA DI SHAH ALAM"]="MAHKAMAH TINGGI MALAYA, SHAH ALAM"
 };
 public static string NormalizeClju(string text) {
  foreach(var mapping in Mappings) {
   var pattern=@"^[ \t]*"+string.Join(@"\s+",mapping.Key.Split(' ').Select(System.Text.RegularExpressions.Regex.Escape))+@"[ \t]*(?:$|\n)";
   if(ParserText.Match(text,pattern).Success)return mapping.Value;
  }
  var lines=text.Split('\n').Select(ParserText.Clean).ToArray();
  for(var i=0;i<lines.Length;i++) {
   var line=lines[i];if(!ParserText.Match(line,@"^(?:IN\s+THE\s+.*COURT|DALAM\s+MAHKAMAH)\b").Success)continue;
   if(i+1<lines.Length&&ParserText.Match(lines[i+1],@"^(?:IN|DI)\s+(?!THE\s+STATE\b|NEGERI\b)").Success)line+=" "+lines[i+1];
   line=ParserText.Clean(line);
   if(Mappings.TryGetValue(line,out var mapped))return mapped;
   line=ParserText.Replace(line,@"^IN THE\s+","");line=ParserText.Replace(line,@"^DALAM\s+","");
   line=ParserText.Replace(line,@"\bOF MALAYA\b","MALAYA");line=ParserText.Replace(line,@"\s+(?:IN|DI)\s+",", ");
   return line.ToUpperInvariant();
  }
  return "";
 }
 private static readonly (string Pattern,string Name)[] Branches=[
  (@"\b(?:KUALA\s+LUMPUR|K\.?L\.?)\b","KUALA LUMPUR"),(@"\b(?:PULAU\s+PINANG|PENANG|GEORGE\s*TOWN)\b","PULAU PINANG"),
  (@"\bJOHOR\s+BAHRU\b","JOHOR BAHRU"),(@"\bSHAH\s+ALAM\b","SHAH ALAM"),(@"\bIPOH\b","IPOH"),(@"\bMELAKA\b","MELAKA"),(@"\bSEREMBAN\b","SEREMBAN"),(@"\bKOTA\s+KINABALU\b","KOTA KINABALU"),(@"\bKUCHING\b","KUCHING"),(@"\bALOR\s+SETAR\b","ALOR SETAR"),(@"\bKOTA\s+BHARU\b","KOTA BHARU"),(@"\bKUALA\s+TERENGGANU\b","KUALA TERENGGANU")];
 public static string NormalizeIndustrial(CaseTextDocument document,List<string> warnings) {
  var text=document.Header+"\n"+document.Bottom;var bm=document.IsMalay;
  if(!ParserText.Match(text,@"\b(?:INDUSTRIAL\s+COURT|MAHKAMAH\s+PERUSAHAAN)\b").Success)return "";
  var lines=text.Split('\n').Select(ParserText.Clean).Where(s=>s.Length>0).ToArray();
  var explicitVenues=new List<string>();var courtLines=new List<string>();
  for(var i=0;i<lines.Length;i++) {
   var line=lines[i];
   if(ParserText.Match(line,@"^(?:Venue|Tempat|Lokasi|Cawangan)\b").Success)explicitVenues.Add(line+" "+(i+1<lines.Length?lines[i+1]:""));
   if(ParserText.Match(line,@"(?:INDUSTRIAL\s+COURT|MAHKAMAH\s+PERUSAHAAN)").Success)courtLines.Add(line+" "+(i+1<lines.Length?lines[i+1]:""));
  }
  string? Find(IEnumerable<string> candidates)=>candidates.SelectMany(l=>Branches.Where(b=>ParserText.Match(l,b.Pattern).Success).Select(b=>b.Name)).FirstOrDefault();
  var branch=Find(explicitVenues)??Find(courtLines);
  var root=bm?"MAHKAMAH PERUSAHAAN":"INDUSTRIAL COURT";
  if(branch!=null)return root+", "+branch;
  if(bm){warnings.Add("ILRU: no explicit BM court branch was found; MAHKAMAH PERUSAHAAN returned without an invented city.");return root;}
  warnings.Add("ILRU: industrial court branch missing; Kuala Lumpur applied as the configured English default.");return root+", KUALA LUMPUR";
 }
}
