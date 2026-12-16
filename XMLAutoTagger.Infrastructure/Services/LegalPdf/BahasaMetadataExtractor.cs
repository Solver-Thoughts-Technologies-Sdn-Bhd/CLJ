using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf;

/// <summary>Rules for Malay judgments; main appeal and originating suit are kept separate.</summary>
public class BahasaMetadataExtractor
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    private static Match M(string s,string pattern) => MetadataExtractor.Match(s,pattern);
    private static string C(string s) => MetadataExtractor.Clean(s);
    public CaseMetadata Extract(string header,string tail,string id)
    {
        var m=new CaseMetadata { DocumentId=id,Language=DocumentLanguages.BahasaMalaysia,CaseNumberLabel="RAYUAN NO:" };
        var number=LegalKeywordCatalog.For("ms").CaseNumber.Match(header);
        m.CaseNumber=number.Groups["v"].Value;
        if(number.Success) m.CaseNumberLabel=C(number.Groups["label"].Value).ToUpperInvariant();
        m.Court=C(M(header,@"^\s*DALAM\s+(?<v>MAHKAMAH[^\n]+)").Groups["v"].Value).Replace(" DI ",", ");
        var opening=M(header,@"\bANTARA\b(?<v>[\s\S]*?)(?=\[\s*Dalam Mahkamah|ALASAN PENGHAKIMAN|\z)").Groups["v"].Value;
        m.Parties=ParsePartyBlock(opening);
        var roles=m.Parties.Select(p=>p.Role).Distinct().ToList();
        if(roles.Count>=2) {
            var first=m.Parties.First(p=>p.Role==roles[0]); var second=m.Parties.First(p=>p.Role==roles[1]);
            var count=m.Parties.Count(p=>p.Role==roles[1]);
            m.Title=first.Name+" lwn. "+second.Name+(count>1?" & YANG LAIN":"");
        }
        if(string.IsNullOrWhiteSpace(m.Title)) {
            var criminal=M(header,@"(?m)^\s*(?<p1>PENDAKWA RAYA|PUBLIC PROSECUTOR|[A-Z][A-Z0-9 .,'&/-]{2,80})\s*\r?\n\s*(?:v\.?|lwn\.?)\s*\r?\n\s*(?<p2>[A-Z][A-Z0-9 .,'&/-]{2,80})\s*$");
            if(criminal.Success) {
                var p1=C(criminal.Groups["p1"].Value);
                var p2=C(criminal.Groups["p2"].Value);
                m.Title=$"{p1} lwn. {p2}";
                if(m.Parties.Count==0) {
                    m.Parties.Add(new Party(p1, "PENDAKWA RAYA", "", "", ""));
                    m.Parties.Add(new Party(p2, "TERTUDUH", "", "", ""));
                }
            } else {
                var topLine=M(header,@"^\s*(?<p1>[^\n\[]+?)\s+(?:v\.?|lwn\.?)\s+(?<p2>[^\n\[]+)");
                if(topLine.Success)
                    m.Title=$"{C(topLine.Groups["p1"].Value)} lwn. {C(topLine.Groups["p2"].Value)}";
            }
        }
        var lower=M(header,@"\[\s*Dalam Mahkamah(?<v>[\s\S]*?)(?=ALASAN PENGHAKIMAN|\z)");
        if(lower.Success) {
            var text="[Dalam Mahkamah"+lower.Groups["v"].Value;
            var caseLine=M(text,@"^\s*Guaman\s+No\.?\s*:\s*[^\n]+");
            if(caseLine.Success) {
                m.LowerCourtHeadings=text[..(caseLine.Index+caseLine.Length)].Split('\n').Select(C).Where(s=>s.Length>0).ToList();
                var rest=text[(caseLine.Index+caseLine.Length)..];
                var decision=M(rest,@"Yang diputuskan[\s\S]*");
                if(decision.Success) m.LowerCourtDecision=C(decision.Value);
                m.LowerCourtParties=ParsePartyBlock(decision.Success?rest[..decision.Index]:rest);
            }
        }
        m.JudgmentDate=C(M(tail,@"\bBertarikh\s*(?:pada\s*)?:?\s*(?<v>\d{1,2}\s+[A-Za-z]+\s+\d{4})").Groups["v"].Value).ToUpperInvariant();
        var judge=M(tail,@"^\s*\(?(?<name>[A-Za-z][A-Za-z .@'’/-]+)\)?\s*\n\s*(?<role>Pesuruhjaya Kehakiman|Hakim(?: Mahkamah [A-Za-z ]+)?)\s*(?:\n|$)");
        var name=C(judge.Groups["name"].Value);
        // Editorial judge-name normalization only; the source signature remains verbatim in JUDGEMENT.
        name=Regex.Replace(name,@"\b(?:bin|binti)\s+","",RegexOptions.IgnoreCase,Timeout);
        if(judge.Success) m.Judge=name.ToUpperInvariant()+(judge.Groups["role"].Value.StartsWith("Pesuruhjaya",StringComparison.OrdinalIgnoreCase)?" PK":" H");
        var counsel=M(tail,@"^\s*(?:\d+\.\s*)?Bagi\s+Pihak\s+(?:Plaintif|Defendan|Perayu|Responden)\b[\s\S]*");
        m.Counsel=counsel.Success?counsel.Value.Trim():"";
        foreach(var field in new[]{("Case number",m.CaseNumber),("Party title",m.Title),("Court",m.Court),("Judge",m.Judge),("Judgment date",m.JudgmentDate),("Counsel",m.Counsel)})
            if(string.IsNullOrWhiteSpace(field.Item2)) m.Warnings.Add(field.Item1+" was not identified. Review the PDF before publishing.");
        if(M(header,@"^\s*IN THE .*COURT").Success) m.Warnings.Add("The PDF appears to be English but Bahasa Malaysia was selected. Re-upload with English for correct parsing.");
        m.Warnings.Add("Language follows automatic detection or the selected override. Publication category, country and website list are publication defaults; citation is derived from a supported publication document ID.");
        return m;
    }

    public static List<Party> ParsePartyBlock(string text)
    {
        var result=new List<Party>();
        // Capture through each ellipsis-role marker, rather than splitting on DAN in a name.
        var roles=Regex.Matches(text,@"(?<entry>[\s\S]*?)[….]{1,}\s*(?<role>PERAYU|RESPONDEN|PLAINTIF|DEFENDAN(?:-DEFENDAN)?)\b",RegexOptions.IgnoreCase,Timeout);
        foreach(Match group in roles) {
            var entry=Regex.Replace(group.Groups["entry"].Value,@"(?m)^\s*(?:ANTARA|DAN)\s*$","",RegexOptions.IgnoreCase,Timeout);
            var entries=Regex.Split(entry,@"(?m)^\s*\d+\.\s*",RegexOptions.None,Timeout);
            foreach(var part in entries.Where(e=>!string.IsNullOrWhiteSpace(e))) {
                var registration=M(part,@"\(\s*(?<label>No\.?\s+Pendaftaran\s+Syarikat(?:\s+Negara\s+China)?)\s*:\s*");
                var details=""; var company="";
                var label=registration.Success?C(registration.Groups["label"].Value):"No. Pendaftaran Syarikat";
                var name=registration.Success?part[..registration.Index]:part;
                if(registration.Success) {
                    var start=registration.Index+registration.Length; var end=start; var depth=1;
                    for(;end<part.Length;end++) { if(part[end]=='(')depth++; if(part[end]==')'&&--depth==0)break; }
                    company=C(part[start..end]);
                    if(end<part.Length) details=C(part[(end+1)..]);
                } else {
                    var detail=M(name,@"Yang beramal[\s\S]*");
                    if(detail.Success) { details=C(detail.Value); name=name[..detail.Index]; }
                }
                name=C(name);
                name=Regex.Replace(name,@"\bCO\.\s*LTD\b","CO LTD",RegexOptions.IgnoreCase,Timeout);
                name=Regex.Replace(name,@"\bSDN\.\s*BHD\.","SDN BHD",RegexOptions.IgnoreCase,Timeout);
                if(name.Length>0) result.Add(new Party(name,group.Groups["role"].Value.ToUpperInvariant().Replace("-DEFENDAN",""),company,label,details));
            }
        }
        return result;
    }
}
