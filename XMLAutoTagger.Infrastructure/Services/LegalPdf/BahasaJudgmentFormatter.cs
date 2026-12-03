using System.Text.RegularExpressions;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf;

/// <summary>Malay structural tags, with quoted paragraph numbers distinguished from sequential main numbers.</summary>
public class BahasaJudgmentFormatter
{
    private static readonly TimeSpan Timeout=TimeSpan.FromSeconds(2);
    private static Match M(string s,string p)=>MetadataExtractor.Match(s,p);
    private static string C(string s)=>MetadataExtractor.Clean(Regex.Replace(s,@"(?<=\p{L})-[ \t]*\n[ \t]*(?=\p{L})","-",RegexOptions.None,Timeout));
    private static XElement P(string text,bool bold=false)=>new("p",bold?new XElement("b",text):text);
    private static XElement Center(string text,bool bold=false,string? margin=null) {
        var p=P(text,bold); p.SetAttributeValue("align","center");
        if(margin!=null) p.SetAttributeValue("style",margin);
        return p;
    }
    public XElement Format(CaseMetadata m,IReadOnlyList<string> pages)
    {
        var text=string.Join("\n",pages); var j=new XElement("JUDGEMENT");
        var title=M(text,@"^\s*ALASAN PENGHAKIMAN\s*$");
        if(!title.Success) {
            m.Warnings.Add("ALASAN PENGHAKIMAN heading not found. Text preserved; review Bahasa Malaysia structure manually.");
            j.Add(P(C(text))); return j;
        }
        var opening=text[..title.Index];
        foreach(var line in opening.Split('\n').Select(C).Where(s=>s.Length>0)) {
            if(line.Equals("ANTARA",StringComparison.OrdinalIgnoreCase))break;
            var caseLine=line.Contains(m.CaseNumber)&&m.CaseNumber.Length>0;
            j.Add(Center(caseLine?"["+line.Trim('[',']')+"]":line,true,
                caseLine?"margin-top: 0; margin-bottom: 20":j.HasElements?"margin-top: 0; margin-bottom: 0":"margin-top: 20; margin-bottom: 0"));
        }
        if(m.Parties.Count>0) j.Add(Table(m.Parties,true,true));
        for(var i=0;i<m.LowerCourtHeadings.Count;i++)
            j.Add(Center(m.LowerCourtHeadings[i],false,i==0?"margin-top: 20; margin-bottom: 0":i==m.LowerCourtHeadings.Count-1?"margin-top: 0; margin-bottom: 20":"margin-top: 0; margin-bottom: 0"));
        if(m.LowerCourtParties.Count>0) j.Add(Table(m.LowerCourtParties,false,false));
        if(m.LowerCourtDecision.Length>0) j.Add(Center(m.LowerCourtDecision,true));
        j.Add(Center("ALASAN PENGHAKIMAN",true));
        var body=text[(title.Index+title.Length)..];
        var date=M(body,@"^\s*Bertarikh\s*(?:pada\s*)?:?\s*\d{1,2}\s+[A-Za-z]+\s+\d{4}\.?");
        FormatBody(j,date.Success?body[..date.Index]:body,m);
        if(date.Success) {
            var value=C(date.Value);
            value=Regex.Replace(value,@"^Bertarikh\s*(?:pada\s*)?:?\s*","",RegexOptions.IgnoreCase,Timeout).TrimEnd('.');
            j.Add(new XElement("p",new XElement("b","Bertarikh:")," "+value.ToUpperInvariant()));
            var signature=body[(date.Index+date.Length)..];
            var counsel=M(signature,@"^\s*(?:\d+\.\s*)?Bagi\s+Pihak\b");
            if(counsel.Success)signature=signature[..counsel.Index];
            var lines=signature.Split('\n').Select(C).Where(s=>s.Length>0&&!s.Equals("Ditandatangani",StringComparison.OrdinalIgnoreCase)&&!Regex.IsMatch(s,@"^[….]+$",RegexOptions.None,Timeout)).ToList();
            for(var i=0;i<lines.Count;i++) j.Add(Center(i==0?"("+lines[i].Trim('(',')')+")":lines[i],i==0,
                i==0?"margin-top: 10; margin-bottom: 0":i==lines.Count-1?"margin-top: 0; margin-bottom: 20":"margin-top: 0; margin-bottom: 0"));
        } else m.Warnings.Add("Bertarikh signature not identified; check closing text.");
        return j;
    }
    public static XElement Table(IReadOnlyList<Party> parties,bool bold,bool antara)
    {
        var body=new XElement("tbody");
        void Separator(string label)=>body.Add(new XElement("tr",new XElement("td",new XAttribute("align","center"),new XAttribute("colspan","2"),new XAttribute("valign","top"),P(label,bold))));
        if(antara)Separator("ANTARA"); var groupIndex=0;
        foreach(var group in parties.GroupBy(p=>p.Role)) {
            if(groupIndex++>0)Separator("DAN"); var list=group.ToList();
            var names=new XElement("td",new XAttribute("align","left"),new XAttribute("valign","top"));
            foreach(var item in list.Select((party,index)=>(party,index))) {
                var p=P((list.Count>1?$"{item.index+1}. ":"")+item.party.Name,bold);p.SetAttributeValue("style","margin-top: 20; margin-bottom: 0");names.Add(p);
                if(item.party.CompanyNumber.Length>0) {var c=P("("+item.party.RegistrationLabel+": "+item.party.CompanyNumber+")");c.SetAttributeValue("style","margin-top: 0; margin-bottom: 20");names.Add(c);}
                if(item.party.Details.Length>0) {var d=P(item.party.Details);d.SetAttributeValue("style","margin-top: 0; margin-bottom: 20");names.Add(d);}
            }
            var role=group.Key+(list.Count>1?"-"+group.Key:"");
            body.Add(new XElement("tr",names,new XElement("td",new XAttribute("align","right"),new XAttribute("valign","bottom"),P("... "+role,bold))));
        }
        return new XElement("table",new XAttribute("align","center"),new XAttribute("border","0"),new XAttribute("cellpadding","0"),new XAttribute("cellspacing","0"),new XAttribute("style","border-collapse: collapse"),new XAttribute("bordercolor","#111111"),body);
    }
    private static void FormatBody(XElement j,string body,CaseMetadata metadata)
    {
        var events=new List<(int Index,int End,int? Number)>(); var expected=1;
        foreach(Match match in LegalKeywordCatalog.For("ms").ParagraphNumber.Matches(body)) {
            if(int.Parse(match.Groups["n"].Value)==expected) {events.Add((match.Index,match.Index+match.Length,expected));expected++;}
        }
        // Familiar Malay heading forms plus uppercase section titles; no translation of body text.
        foreach(Match heading in Regex.Matches(body,@"^[ \t]*(?:[A-Z][A-Z -]{3,}|(?:Pembelaan dan|Keputusan Mahkamah|Kepentingan kontrak|Isu \d+:|Sama ada defendan|Pendahuluan|Latar Belakang|Kes Predikat|Dapatan Mahkamah|Kesimpulan)[^\n]*)[ \t]*$",RegexOptions.Multiline,Timeout))
            events.Add((heading.Index,heading.Index,null));
        events=events.OrderBy(e=>e.Index).ToList();
        if(events.Count==0) {j.Add(P(C(body)));metadata.Warnings.Add("No sequential Malay judgment paragraphs found; text preserved.");return;}
        if(!string.IsNullOrWhiteSpace(body[..events[0].Index]))j.Add(P(C(body[..events[0].Index])));
        for(var i=0;i<events.Count;i++) {
            var current=events[i]; var end=i+1<events.Count?events[i+1].Index:body.Length;
            var raw=body[current.End..end];
            if(current.Number==null) {j.Add(P(C(body[current.Index..end]),true));continue;}
            var cue=Regex.Match(raw,@"(?:\s[-–]|:)[ \t]*\n",RegexOptions.None,Timeout);
            var list=M(raw,@"^[ \t]*(?:\([ivxlcdm]+\)|[ivxlcdm]+\.|(?:[ivxlcdm]+|[a-z])\))\s+");
            var split=cue.Success?cue.Index+cue.Length:list.Success?list.Index:raw.Length;
            var main=C(raw[..split]);
            j.Add(new XElement("p",new XElement("b",$"[{current.Number}]")," "+main));
            if(split<raw.Length) AddQuote(j,raw[split..]);
        }
        metadata.Warnings.Add("Malay heading and quotation recognition is heuristic. Sequential main paragraph numbers are separated from quoted case paragraph numbers; review unusual numbering or headings manually.");
    }
    private static void AddQuote(XElement j,string raw)
    {
        var block=new XElement("blockquote");
        // Dates (30.11.2020 / 24 Februari) and citation years [2009] are not paragraph markers.
        var starts=Regex.Matches(raw,@"^[ \t]*(?:\([ivxlcdm]+\)\s+|[ivxlcdm]+\.\s+|(?:[ivxlcdm]+|[a-z])\)\s+|\[\d{1,3}\]\s+|\d+\.\d+(?=\s)|\d+\.(?=\s))",RegexOptions.Multiline,Timeout).Select(m=>m.Index).Distinct().ToList();
        if(starts.Count==0||starts[0]>0)starts.Insert(0,0);starts.Add(raw.Length);
        for(var i=0;i<starts.Count-1;i++) {
            var text=C(raw[starts[i]..starts[i+1]]);if(text.Length==0)continue;
            var quotedParagraph=Regex.IsMatch(text,@"^\[\d+\]",RegexOptions.None,Timeout);
            block.Add(new XElement("p",quotedParagraph?new XElement("i",text):text));
        }
        if(block.HasElements)j.Add(block);
    }
}
