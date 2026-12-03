using System.Text.RegularExpressions;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Courts;
public record CourtOption(string Id,string Family,string Name,string Pattern);
public static class CourtCatalog
{
 public static readonly IReadOnlyList<CourtOption> All = new CourtOption[] {
  new("federal","Civil Courts","Federal Court",@"FEDERAL COURT|MAHKAMAH PERSEKUTUAN"),
  new("appeal","Civil Courts","Court of Appeal",@"(?<!SYARIAH )COURT OF APPEAL|MAHKAMAH RAYUAN(?! SYARIAH)"),
  new("high","Civil Courts","High Court",@"(?<!SYARIAH )HIGH COURT|MAHKAMAH TINGGI(?! SYARIAH)"),
  new("sessions","Civil Courts","Sessions Court",@"SESSIONS? COURT|MAHKAMAH SESYEN"),
  new("magistrates","Civil Courts","Magistrates' Court",@"MAGISTRATES?[’']? COURT|MAHKAMAH MAJISTRET"),
  new("syariah-appeal","Syariah Courts","Syariah Court of Appeal",@"SYARIAH COURT OF APPEAL|MAHKAMAH RAYUAN SYARIAH"),
  new("syariah-high","Syariah Courts","Syariah High Court",@"SYARIAH HIGH COURT|MAHKAMAH TINGGI SYARIAH"),
  new("syariah-lower","Syariah Courts","Syariah Lower Court",@"SYARIAH (?:LOWER|SUBORDINATE) COURT|MAHKAMAH RENDAH SYARIAH"),
  new("industrial","Industrial Court","Industrial Court",@"INDUSTRIAL COURT|MAHKAMAH PERUSAHAAN"),
  new("international","International","International",@"INTERNATIONAL COURT OF JUSTICE|INTERNATIONAL CRIMINAL COURT|SUPREME COURT OF (?:SINGAPORE|THE UNITED KINGDOM)|HIGH COURT OF (?:SINGAPORE|AUSTRALIA)|FEDERAL COURT OF AUSTRALIA|(?:HIGH|SUPREME|FEDERAL) COURT OF (?:INDIA|CANADA|NEW ZEALAND|SOUTH AFRICA)|SUPREME COURT OF THE UNITED STATES|COURT OF JUSTICE OF THE EUROPEAN UNION")
 };
 public static CourtOption? Find(string? id)=>All.FirstOrDefault(c=>c.Id==id);
}
public record CourtClassification(string? CourtId,string? TrialType,string? PublicationType,
 string Evidence,string? DetectedCourtId=null,string Source="detected")
{
 public bool NeedsReview=>CourtCatalog.Find(CourtId)==null || TrialType is not ("CIVIL" or "CRIMINAL") || PublicationType is not ("REPORT" or "UNREPORTED");
}
public sealed class CourtDetectionService
{
 private static readonly TimeSpan Timeout=TimeSpan.FromSeconds(2);
 public CourtClassification Detect(string opening,string documentId)
 {
  // Prefer the actual caption/heading; never a lower court mentioned in reasoning.
  var cutoff=Regex.Match(opening,@"(?im)^\s*(?:ALASAN PENGHAKIMAN|GROUNDS OF JUDGMENT|\[1\])",RegexOptions.None,Timeout);
  var caption=cutoff.Success?opening[..cutoff.Index]:opening[..Math.Min(opening.Length,2200)];
  var candidates=CourtCatalog.All.Select(c=>(Court:c,Match:Regex.Match(caption,c.Pattern,RegexOptions.IgnoreCase,Timeout)))
   .Where(x=>x.Match.Success).OrderBy(x=>x.Match.Index).ThenByDescending(x=>x.Match.Length).ToList();
  var best=candidates.FirstOrDefault();var id=best.Court?.Id;
  string? trial=null;
  if(Regex.IsMatch(caption,@"\bPENDAKWA (?:RAYA|SYARIE)\b|\bPUBLIC PROSECUTOR\b|\bPP\s+(?:v\.?|lwn\.?)|KES\s+TANGKAP",RegexOptions.IgnoreCase,Timeout))trial="CRIMINAL";
  else if(Regex.IsMatch(caption,@"\bPLAINTIFFS?\b|\bPLAINTIF\b|\bCLAIMANT\b|\bPERAYU\b",RegexOptions.IgnoreCase,Timeout)) {
   // An appeal alone does not distinguish civil/criminal.
   if(!Regex.IsMatch(caption,@"\bPERAYU\b",RegexOptions.IgnoreCase,Timeout) || Regex.IsMatch(opening,@"\bPLAINTIF\b",RegexOptions.IgnoreCase,Timeout)) trial="CIVIL";
  }
  string? publication=null;
  if(Regex.IsMatch(caption,@"\bUNREPORTED\b|\bNOT\s+REPORTED\b|TIDAK DILAPORKAN",RegexOptions.IgnoreCase,Timeout))publication="UNREPORTED";
  else if(Regex.IsMatch(caption,@"\bREPORTED\b|KES DILAPORKAN",RegexOptions.IgnoreCase,Timeout))publication="REPORT";
  else if(Regex.IsMatch(documentId,@"^(?:CLJU|ILRU|SMCU)_",RegexOptions.IgnoreCase,Timeout))publication="UNREPORTED";
  return new(id,trial,publication,best.Match?.Value??"No supported court heading identified.",id);
 }
}
