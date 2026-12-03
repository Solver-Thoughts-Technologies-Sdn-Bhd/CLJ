using System.Text.RegularExpressions;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Courts;

/// <summary>Publication representation. Physical page XML remains a separate export.</summary>
public static class CriminalEditorialFormatter
{
 private static readonly TimeSpan Timeout=TimeSpan.FromSeconds(2);
 private static string C(string value)=>CellTextCleaner.Clean(value).Replace('“','"').Replace('”','"').Replace('’','\'');
 private static Match M(string s,string pattern)=>Regex.Match(s,pattern,RegexOptions.None,Timeout);
 public static XElement Format(CaseMetadata metadata,IReadOnlyList<string> pages)
 {
  var text=string.Join("\n",pages);
  var title=Regex.Match(text,@"(?m)^\s*ALASAN PENGHAKIMAN\s*$",RegexOptions.None,Timeout);
  if(!title.Success)return new BahasaJudgmentFormatter().Format(metadata,pages);
  var j=new XElement("JUDGEMENT");
  var cover=text[..title.Index].Split('\n').Select(C).Where(s=>s.Length>0).ToList();
  for(var i=0;i<cover.Count;i++) {
   var line=Regex.Replace(cover[i],@"KES TANGKAP\s+NO:","KES TANGKAP: NO:",RegexOptions.None,Timeout);var strong=new XElement("strong",line);var p=new XElement("p",new XAttribute("style","text-align: center;"),strong);
   if(i==0&&line.StartsWith("DALAM MAHKAMAH")) {
    while(i+1<cover.Count&&(cover[i+1].StartsWith("DALAM NEGERI")||cover[i+1].StartsWith("[KES TANGKAP")))strong.Add(new XElement("br"),Regex.Replace(cover[++i],@"KES TANGKAP\s+NO:","KES TANGKAP: NO:",RegexOptions.None,Timeout));
   } else if(i+1<cover.Count&&cover[i+1].StartsWith("[NO KAD")) {
    strong.Add(new XElement("br"));p.Add(cover[++i]);
   }
   j.Add(p);
  }
  j.Add(new XElement("p",new XAttribute("style","text-align: center;"),new XElement("strong","ALASAN PENGHAKIMAN")));
  var parsed=new BahasaJudgmentFormatter().Format(metadata,["ALASAN PENGHAKIMAN\n"+text[(title.Index+title.Length)..]]);
  foreach(var e in parsed.Elements().Where(e=>e.Name!="table").Skip(1))j.Add(new XElement(e));
  SplitSubheadings(j);
  SplitStatutoryQuotes(j);
  InsertTables(j,metadata);
  foreach(var node in j.DescendantNodes().OfType<XText>().ToArray()) {
   node.Value=Regex.Replace(node.Value.Replace('“','"').Replace('”','"').Replace('’','\''),@"(?<=[A-Z0-9])-\s+(?=[A-Z0-9])","-",RegexOptions.None,Timeout);
  }
  ApplyEmphasis(j,metadata);
  AddLinks(j);
  foreach(var link in j.Descendants("LINK").ToArray()) {
   if(link.Nodes().All(n=>n is XElement b&&b.Name=="b")) {
    var moved=new XElement("LINK",link.Attributes(),link.Elements("b").SelectMany(b=>b.Nodes()).ToArray());link.ReplaceWith(new XElement("b",moved));
   }
  }
  MergeEmphasis(j);
  foreach(var p in j.Elements("p").Where(p=>(string?)p.Attribute("align")=="center")) {
   p.SetAttributeValue("style",p.Element("b")!=null?"margin-top: 20; margin-bottom: 0;":"margin-top: 0; margin-bottom: 0;");
  }
  return j;
 }
 private static void SplitSubheadings(XElement j) {
  // These are block boundaries, not arbitrary sentence/line breaks.
  foreach(var p in j.Descendants("p").Where(p=>!p.Ancestors("table").Any()).ToArray()) {
   var value=C(p.Value);
   var matches=Regex.Matches(value,@"(?<!\p{L})(?:Elemen (?:Pertama|Kedua|Ketiga):|Saksi-saksi pendakwaan bagi kes (?:predikat|AMLA)(?!\s+adalah))",RegexOptions.None,Timeout).Cast<Match>().Where(m=>m.Index>0).ToArray();
   if(matches.Length==0)continue;
   var prefix=value[..matches[0].Index].Trim();
   var number=M(prefix,@"^\[(\d+)\]\s*");
   var elements=new List<XElement>();
   if(number.Success)elements.Add(new XElement("p",new XElement("b",number.Value.Trim())," "+prefix[number.Length..]));
   else elements.Add(new XElement("p",p.Element("b")!=null?new XElement("b",prefix):prefix));
   for(var i=0;i<matches.Length;i++) {
    var fragment=value[matches[i].Index..(i+1<matches.Length?matches[i+1].Index:value.Length)].Trim();
    var node=new XElement("p",fragment);
    elements.Add(p.Parent?.Name=="blockquote"?node:new XElement("blockquote",node));
   }
   // Saksi subheading in the predikat introduction is not a quotation.
   if(prefix=="Latar Belakang Kes Predikat"&&elements.Count==2&&elements[1].Name=="blockquote")elements[1]=new XElement(elements[1].Element("p")!);
   p.ReplaceWith(elements);
  }
 }
 private static void SplitStatutoryQuotes(XElement j) {
  foreach(var block in j.Elements("blockquote").ToArray()) {
   var text=C(string.Join(" ",block.Elements("p").Select(p=>p.Value)));
   if(!text.StartsWith("Section "))continue;
   var headingEnd=text.IndexOf(" Whoever",StringComparison.Ordinal);
   if(headingEnd>0) {
    block.ReplaceNodes(new XElement("p",new XElement("b",text[..headingEnd])),new XElement("p",text[(headingEnd+1)..]));continue;
   }
   if(!text.StartsWith("Section 4."))continue;
   var nextNumber=1;
   var starts=Regex.Matches(text,@"(?<!\S)\((?:[1-4]|[a-d])\)\s+|(?<=offence,)\s+(?=commits a money laundering offence)",RegexOptions.None,Timeout).Cast<Match>().Where(m=> {
    var numeric=M(m.Value,@"^\((\d)\)");
    if(!numeric.Success)return true;
    if(int.Parse(numeric.Groups[1].Value)!=nextNumber)return false;
    nextNumber++;return true;
   }).Select(m=>m.Index).ToList();
   if(starts.Count==0)continue;
   var output=new List<XElement>{new("p",new XElement("b",text[..starts[0]].Trim()))};XElement? nested=null;
   starts.Add(text.Length);
   for(var i=0;i<starts.Count-1;i++) {
    var part=text[starts[i]..starts[i+1]].Trim();
    if(M(part,@"^\([a-d]\)").Success||part.StartsWith("commits a money")) {
     if(nested==null){nested=new XElement("blockquote");output.Add(nested);}nested.Add(new XElement("p",part));
    } else {nested=null;output.Add(new XElement("p",part));}
   }
   block.ReplaceNodes(output);
  }
 }
 private static void InsertTables(XElement j,CaseMetadata metadata) {
  foreach(var table in metadata.ExtractedTables.OrderBy(t=>t.FirstPage).ThenByDescending(t=>t.Top)) {
   if(table.AfterParagraph is not {} number)throw new InvalidDataException("A publication table needs a source paragraph anchor. Re-extract the PDF.");
   var anchor=j.Elements("p").FirstOrDefault(p=>M(p.Value,@"^\[(\d+)\]").Groups[1].Value==number.ToString());
   var rendered=RenderTable(table);
   if(anchor==null)throw new InvalidDataException($"Table anchor paragraph [{number}] was not found; refusing to append a misplaced table.");
   // Keep multiple tables at the same anchor in source order.
   XNode after=anchor;
   while(after.NextNode is XElement sibling&&sibling.Annotation<InsertedTable>()!=null)after=sibling;
   var block=new XElement("blockquote",rendered);block.AddAnnotation(new InsertedTable());after.AddAfterSelf(block);
   // An unnumbered trailing heading belongs to the same quoted block as its table.
   if(block.NextNode is XElement following&&following.Name=="blockquote"&&following.Elements().All(e=>e.Name=="p")&&
      following.Elements("p").All(p=>C(p.Value).StartsWith("Elemen-elemen "))) {
    block.Add(following.Nodes());following.Remove();
   }
  }
 }
 private sealed class InsertedTable;
 public static XElement RenderTable(ExtractedTable table) {
  TableXmlExporter.Validate(table);
  var dialogue=table.ColumnCount==2;
  var witness=table.ColumnCount==4&&table.Rows[0].Cells.Any(c=>c.Text.Contains("Nama Saksi"));
  var body=new XElement("tbody");
  foreach(var row in table.Rows) {
   var tr=new XElement("tr");var related=row.Cells.Any(c=>c.Text.StartsWith("Berkaitan dengan kes"));
   foreach(var cell in row.Cells.OrderBy(c=>c.Column)) {
    var center=row.IsHeader||witness&&cell.Column>=2;
    var p=new XElement("p",new XAttribute("align",center?"center":"left"),new XAttribute("style",witness&&cell.Column>=2?"margin-top: 20; margin-bottom: 0;":"margin-top: 5; margin-bottom: 5;"));
    object content=C(cell.Text);
    if(cell.PreserveBreaks) {
     var lines=cell.Text.Replace("\r","").Split('\n');
     for(var i=0;i<lines.Length;i++){if(i>0)p.Add(new XElement("br"));p.Add(C(lines[i]));}
    } else {if(related&&!string.IsNullOrEmpty(cell.Text))content=new XElement("i",content);if(row.IsHeader||cell.Bold)content=new XElement("b",content);if(!string.IsNullOrEmpty(cell.Text))p.Add(content);}
    var td=new XElement("td",new XAttribute("valign",witness&&cell.Column>=2?"center":"top"),p);
    if(cell.Colspan>1)td.SetAttributeValue("colspan",cell.Colspan);if(cell.Rowspan>1)td.SetAttributeValue("rowspan",cell.Rowspan);tr.Add(td);
   }
   body.Add(tr);
  }
  return dialogue
   ?new XElement("table",new XAttribute("style","border-collapse: collapse; width: 600px;"),new XAttribute("border","1"),new XAttribute("cellspacing","0"),new XAttribute("cellpadding","5"),new XAttribute("align","center"),body)
   :new XElement("table",new XAttribute("cellspacing","1"),new XAttribute("cellpadding","5"),new XAttribute("border","1"),new XAttribute("bordercolor","#111111"),new XAttribute("style","border-collapse: collapse"),body);
 }
 // Slice by visible-text offsets while retaining all existing inline markup.
 private static List<XNode> Slice(IEnumerable<XNode> nodes,int start,int length) {
  var result=new List<XNode>();var offset=0;var end=start+length;
  foreach(var node in nodes) {
   var value=node is XElement el?el.Value:(node as XText)?.Value??"";var n=value.Length;
   var a=Math.Max(start,offset);var b=Math.Min(end,offset+n);
   if(a<b) {
    if(node is XElement element)result.Add(new XElement(element.Name,element.Attributes(),Slice(element.Nodes(),a-offset,b-a)));
    else result.Add(new XText(value.Substring(a-offset,b-a)));
   } else if(n==0&&offset>=start&&offset<end&&node is XElement empty)result.Add(new XElement(empty));
   offset+=n;
  }
  return result;
 }
 private static void Wrap(XElement p,int start,int length,string tag,XAttribute? attribute=null) {
  var nodes=p.Nodes().ToArray();var total=p.Value.Length;
  p.ReplaceNodes(Slice(nodes,0,start),new XElement(tag,attribute,Slice(nodes,start,length)),Slice(nodes,start+length,total-start-length));
 }
 private static void ApplyEmphasis(XElement j,CaseMetadata metadata) {
  var number=0;
  foreach(var block in j.Elements()) {
   var marker=M(block.Name=="p"?block.Value:"",@"^\[(\d+)\]");if(marker.Success)number=int.Parse(marker.Groups[1].Value);
   var spans=metadata.SourceEmphasis.Where(s=>s.Paragraph==number).OrderByDescending(s=>s.Text.Length).ToArray();
   var paragraphs=block.Name=="p"?new[]{block}:block.Descendants("p").ToArray();
   foreach(var p in paragraphs) {
    if(p.Element("strong")!=null)continue;
    var plain=p.Value;
    var ranges=new List<(int Start,int Length,bool Bold,bool Italic)>();
    foreach(var span in spans) {
     var phrase=C(span.Text);if(phrase.Length<2||M(phrase,@"^\[\d+\]$").Success)continue;
     var pattern=@"(?<![\p{L}\p{N}])"+Regex.Escape(phrase)+@"(?![\p{L}\p{N}])";
     foreach(Match match in Regex.Matches(plain,pattern,RegexOptions.None,Timeout)) {
      var before=plain[..match.Index];var after=plain[(match.Index+match.Length)..];
      // Source-line neighbours distinguish a bold occurrence from an identical plain word.
      if(span.Before.Length>0&&!before.EndsWith(span.Before.Replace('“','"').Replace('”','"').Replace('’','\''),StringComparison.Ordinal))continue;
      if(span.After.Length>0&&!after.StartsWith(span.After.Replace('“','"').Replace('”','"').Replace('’','\''),StringComparison.Ordinal))continue;
      if(ranges.Any(r=>match.Index<r.Start+r.Length&&match.Index+match.Length>r.Start))continue;
      ranges.Add((match.Index,match.Length,span.Bold,span.Italic));
     }
    }
    foreach(var range in ranges.OrderByDescending(r=>r.Start)) {
     if(range.Italic)Wrap(p,range.Start,range.Length,"i");if(range.Bold)Wrap(p,range.Start,range.Length,"b");
    }
   }
  }
  MergeEmphasis(j);
 }
 private static void MergeEmphasis(XElement root) {
  foreach(var element in root.Descendants().Reverse().ToArray()) {
   if(element.Name=="b"||element.Name=="i")foreach(var duplicate in element.Elements(element.Name).ToArray())duplicate.ReplaceWith(duplicate.Nodes());
   foreach(var first in element.Elements().Where(e=>e.Name=="b"||e.Name=="i").ToArray()) {
    while(first.Parent!=null) {
     if(first.NextNode is XElement adjacent&&adjacent.Name==first.Name){first.Add(adjacent.Nodes());adjacent.Remove();continue;}
     if(first.NextNode is XText space&&string.IsNullOrWhiteSpace(space.Value)&&space.NextNode is XElement next&&next.Name==first.Name){first.Add(space.Value,next.Nodes());space.Remove();next.Remove();continue;}
     break;
    }
   }
  }
 }
 private static void AddLinks(XElement j) {
  // Explicit, local statute mappings only. No guessed remote lookups.
  foreach(var p in j.Descendants("p").Where(p=>!p.Ancestors("table").Any()).ToArray()) {
   var pattern=@"(?i)\b(?:seksyen\s+(?:409|408|468)\s+Kanun Keseksaan|seksyen\s+4\(1\)\(b\)\s+(?:Akta Pencegahan Pengubahan Wang Haram|Akta 613)|Section\s+(?:409|468))\b";
   foreach(Match match in Regex.Matches(p.Value,pattern,RegexOptions.None,Timeout).Cast<Match>().Reverse()) {
    var section=M(match.Value,@"\d+").Value;var act=section=="4"?"MY_FS_ACT_2001_613":"MY_FS_ACT_1997_574";
    Wrap(p,match.Index,match.Length,"LINK",new XAttribute("HREF",$"legislationSectiondisplayformat.asp?{act};{section}.;;"));
   }
   var citation=M(p.Value,@"Looi Kow Chai & Anor v\. PP \[2003\] 1 CLJ 734");
   if(citation.Success) {
    Wrap(p,citation.Index,citation.Length,"LINK",new XAttribute("HREF","headnoteresult.asp?CLJ_2003_1_734;"));
    var link=p.Descendants("LINK").Last(e=>(string?)e.Attribute("HREF")=="headnoteresult.asp?CLJ_2003_1_734;");
    if(!link.Descendants("i").Any())Wrap(link,0,"Looi Kow Chai & Anor v. PP".Length,"i");
   }
  }
 }
}
