using System.Text.RegularExpressions;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf;

public sealed record LegalLanguageProfile(string Code,string Act,string Section,string Schedule,string Part,
    string CaseLabelWords,string Between,string And,string JudgmentTitle,string Dated)
{
    public Regex CaseNumber { get; } = new(@"(?<label>(?:"+CaseLabelWords+@")\s+(?:NO\.?|NUMBER|NOMBOR)\s*[:：]?)\s*(?<v>[A-Z0-9][A-Z0-9/().-]+)",RegexOptions.Compiled|RegexOptions.IgnoreCase,TimeSpan.FromSeconds(2));
    public Regex ParagraphNumber { get; } = new(@"^[ \t]*\[(?<n>\d{1,3})\]\s*",RegexOptions.Compiled|RegexOptions.Multiline,TimeSpan.FromSeconds(2));
    public Regex StructuralHeading { get; } = new(@"^[ \t]*\[?(?<kind>"+string.Join("|",new[]{Act,Section,Schedule,Part}.Select(Regex.Escape))+@")\s+(?<number>\d+[A-Za-z]?(?:\(\d+\))?|[IVXLCDM]+|FIRST|SECOND|THIRD|PERTAMA|KEDUA|KETIGA)(?=\s|\]|$)(?<title>[^\r\n]*)",RegexOptions.Compiled|RegexOptions.Multiline|RegexOptions.IgnoreCase,TimeSpan.FromSeconds(2));
}
public static class LegalKeywordCatalog
{
    private static readonly IReadOnlyDictionary<string,LegalLanguageProfile> Profiles = new Dictionary<string,LegalLanguageProfile> {
        ["en"]=new("en","Act","Section","Schedule","Part","CIVIL SUIT|SUIT|CASE|APPEAL|PETITION","BETWEEN","AND","GROUNDS OF JUDGMENT","Dated"),
        ["ms"]=new("ms","Akta","Seksyen","Jadual","Bahagian","RAYUAN|GUAMAN|KES|PETISYEN|SAMAN(?: PEMULA)?","ANTARA","DAN","ALASAN PENGHAKIMAN","Bertarikh")
    };
    public static LegalLanguageProfile For(string code)=>Profiles.TryGetValue(code,out var profile)?profile:Profiles["en"];
}
public record LegalStructure(string Type,string Number,string Title,int Page);
public static class LegalStructureExtractor
{
    public static IReadOnlyList<LegalStructure> Extract(IReadOnlyList<string> pages,string language)
    {
        var profile=LegalKeywordCatalog.For(language);var result=new List<LegalStructure>();
        for(var i=0;i<pages.Count;i++) foreach(Match match in profile.StructuralHeading.Matches(pages[i])) {
            var word=match.Groups["kind"].Value;
            var type=word.Equals(profile.Act,StringComparison.OrdinalIgnoreCase)?"act":word.Equals(profile.Section,StringComparison.OrdinalIgnoreCase)?"section":word.Equals(profile.Schedule,StringComparison.OrdinalIgnoreCase)?"schedule":"part";
            result.Add(new(type,match.Groups["number"].Value,match.Groups["title"].Value.Trim().TrimEnd(']'),i+1));
        }
        return result;
    }
}
