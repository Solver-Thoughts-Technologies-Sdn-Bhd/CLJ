using System.Text.RegularExpressions;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;
public static class CellTextCleaner
{
 private static readonly TimeSpan Timeout=TimeSpan.FromSeconds(1);
 private static readonly string[] DomainWords={"PART","SYARIKAT","PERNIAGAAN","BAHAGIAN","SEKSYEN","PERTUDUHAN","BERKAITAN","DENGAN","PENDAKWAAN","PEMBAYARAN","JUMLAH","EKSHIBIT","SAKSI","KES","PENANDATANGAN","KONTRAKTOR"};
 private static readonly (string Word,Regex Pattern)[] DomainPatterns=DomainWords.Select(word=>(word,
  new Regex(@"(?<!\p{L})"+string.Join(@"\s*",word.Select(c=>Regex.Escape(c.ToString())))+@"(?!\p{L})",RegexOptions.Compiled|RegexOptions.IgnoreCase,Timeout))).ToArray();
 public static string Clean(string s) {
  s=s.Normalize(System.Text.NormalizationForm.FormC).Replace("\u00ad","");
  s=Regex.Replace(s,@"(?<a>\p{L}+)-[ \t]*\n[ \t]*(?<b>\p{L}+)",m=>{
   var joined=m.Groups["a"].Value+m.Groups["b"].Value;
   return DomainWords.Contains(joined.ToUpperInvariant())?joined:m.Groups["a"].Value+"-"+m.Groups["b"].Value;
  },RegexOptions.None,Timeout);
  s=Regex.Replace(s,@"\s+"," ",RegexOptions.None,Timeout).Trim();
  foreach(var (word,pattern) in DomainPatterns) {
   s=pattern.Replace(s,m=>{
    var letters=Regex.Replace(m.Value,@"\s+","",RegexOptions.None,Timeout);
    if(letters.All(char.IsUpper))return word;
    if(char.IsUpper(letters[0]))return char.ToUpperInvariant(word[0])+word[1..].ToLowerInvariant();
    return word.ToLowerInvariant();
   });
  }
  s=Regex.Replace(s,@"(?<!\p{L})(?:\p{Lu} ){3,}\p{Lu}(?!\p{L})",m=>m.Value.Replace(" ",""),RegexOptions.None,Timeout);
  s=Regex.Replace(s,@"\s+([,.;:])","$1",RegexOptions.None,Timeout);
  s=Regex.Replace(s,@"(?<=\d)\s*/\s*(?=\d)","/",RegexOptions.None,Timeout);
  s=Regex.Replace(s,@"(?<=\d),\s+(?=\d{3}(?:[.,\s]|$))",",",RegexOptions.None,Timeout);
  s=Regex.Replace(s,@"(?<=\d)\s*\.\s*(?=\d)",".",RegexOptions.None,Timeout);
  s=Regex.Replace(s,@"(?<=\d{2}/\d{2}/\d{2})\s+(?=\d{2}\b)","",RegexOptions.None,Timeout);
  s=Regex.Replace(s,@"\b(NA|BA)\s*-\s*", "$1-",RegexOptions.None,Timeout);
  s=Regex.Replace(s,@"\b(?:NA|BA)-[A-Z0-9()\s-]+/\d{4}",m=>Regex.Replace(m.Value,@"\s+","",RegexOptions.None,Timeout),RegexOptions.None,Timeout);
  return s;
 }
}
