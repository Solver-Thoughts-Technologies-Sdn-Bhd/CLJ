using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Courts;

/// <summary>Closed publication vocabulary from the supplied SMCU reference.
/// This contract never loads an editorial fixture or copies its legal content.</summary>
public static class SmcuPublicationContract
{
 public static readonly IReadOnlyList<string> Fields=Array.AsReadOnly(new[]{"CITATION","PDF","CATEGORY","LANGUAGE","COUNTRY","WEBSITELIST","TITLE","COURT","JUDGE","CASENUMBER","JUDGEMENTDATE","HEADNOTES","JUDGEMENT"});
 private static readonly Dictionary<string,string[]> Children=new(StringComparer.Ordinal) {
  ["CITATION"]=["YEAR","DB"],["YEAR"]=[],["DB"]=[],["PDF"]=[],["CATEGORY"]=[],["LANGUAGE"]=[],["COUNTRY"]=[],["WEBSITELIST"]=[],["TITLE"]=[],["COURT"]=[],["JUDGE"]=[],["CASENUMBER"]=[],["JUDGEMENTDATE"]=[],
  ["HEADNOTES"]=["CATCHWORDS","COUNSEL"],["CATCHWORDS"]=["SUBJECT"],["SUBJECT"]=[],["COUNSEL"]=["p","b","i","br","LINK"],
  ["JUDGEMENT"]=["p","blockquote"],["blockquote"]=["p","blockquote","table"],
  ["table"]=["tbody"],["tbody"]=["tr"],["tr"]=["td"],["td"]=["p"],
  ["p"]=["b","strong","i","LINK","br"],["b"]=["i","LINK","br"],["strong"]=["i","LINK","br"],["i"]=["b","LINK","br"],["LINK"]=["b","i","br"],["br"]=[]
 };
 private static readonly Dictionary<string,string[]> Attributes=new(StringComparer.Ordinal) {
  ["table"]=["style","border","cellspacing","cellpadding","align","bordercolor"],
  ["td"]=["valign","rowspan","colspan"],["p"]=["align","style"],["LINK"]=["HREF"]
 };
 public static void Validate(XElement root) {
  if(root.Name.Namespace!=XNamespace.None||root.HasAttributes)throw new InvalidDataException("Unexpected publication root namespace/attributes.");
  if(!root.Elements().Select(e=>e.Name.LocalName).SequenceEqual(Fields))throw new InvalidDataException("Publication fields must follow the SMCU reference order, without diagnostic/page/section extensions.");
  foreach(var container in root.DescendantsAndSelf()) {
   if(container.Nodes().Any(n=>n is not (XElement or XText)))throw new InvalidDataException("Publication comments/instructions are not permitted.");
   if((container==root||new[]{"HEADNOTES","CATCHWORDS","JUDGEMENT","blockquote","table","tbody","tr","td"}.Contains(container.Name.LocalName))&&container.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new InvalidDataException("Narrative text must be inside a paragraph or publication field.");
  }
  var head=root.Element("HEADNOTES")!;
  if(!head.Elements().Select(e=>e.Name.LocalName).SequenceEqual(new[]{"CATCHWORDS","COUNSEL"})||!head.Element("CATCHWORDS")!.Elements().Select(e=>e.Name.LocalName).SequenceEqual(new[]{"SUBJECT"}))throw new InvalidDataException("Invalid HEADNOTES hierarchy.");
  foreach(var element in root.Descendants()) {
   if(element.Name.Namespace!=XNamespace.None||!Children.TryGetValue(element.Name.LocalName,out var allowed))throw new InvalidDataException($"Unsupported publication element: {element.Name}.");
   if(element.Elements().Any(e=>!allowed.Contains(e.Name.LocalName,StringComparer.Ordinal)))throw new InvalidDataException($"Invalid child hierarchy inside {element.Name}.");
   var attrs=Attributes.GetValueOrDefault(element.Name.LocalName,[]);
   if(element.Attributes().Any(a=>a.Name.Namespace!=XNamespace.None||!attrs.Contains(a.Name.LocalName,StringComparer.Ordinal)))throw new InvalidDataException($"Unsupported attribute on {element.Name}.");
   if(element.Name=="table")ValidateTable(element);
   if(element.Name=="td") {
    if(!element.Elements().Any()||element.Elements().Any(e=>e.Name!="p"))throw new InvalidDataException("Every table cell must contain a p element.");
    foreach(var span in new[]{"colspan","rowspan"})if(element.Attribute(span) is {} a&&(!int.TryParse(a.Value,out var count)||count<1))throw new InvalidDataException("Invalid table span.");
   }
   if(element.Name=="br"&&(element.HasElements||element.Value.Length>0))throw new InvalidDataException("br must be empty.");
  }
 }
 private static void ValidateTable(XElement table) {
  if(table.Elements("tbody").Count()!=1||!table.Element("tbody")!.Elements("tr").Any())throw new InvalidDataException("A publication table needs exactly one tbody with rows.");
  var dialogue=(string?)table.Attribute("cellspacing")=="0";
  var expected=dialogue
   ?new Dictionary<string,string>{{"style","border-collapse: collapse; width: 600px;"},{"border","1"},{"cellspacing","0"},{"cellpadding","5"},{"align","center"}}
   :new Dictionary<string,string>{{"cellspacing","1"},{"cellpadding","5"},{"border","1"},{"bordercolor","#111111"},{"style","border-collapse: collapse"}};
  if(table.Attributes().Count()!=expected.Count||expected.Any(kv=>(string?)table.Attribute(kv.Key)!=kv.Value))throw new InvalidDataException("Table attributes must match a supplied SMCU table template exactly.");
  foreach(var row in table.Element("tbody")!.Elements("tr")) {
   if(!row.Elements("td").Any())throw new InvalidDataException("A table row needs cells.");
   foreach(var td in row.Elements("td")) {
    var valign=(string?)td.Attribute("valign");if(valign is not ("top" or "center"))throw new InvalidDataException("Unsupported table cell alignment.");
    foreach(var p in td.Elements("p")) {
     var align=(string?)p.Attribute("align");var style=(string?)p.Attribute("style");
     if(align is not ("left" or "center")||style is not ("margin-top: 5; margin-bottom: 5;" or "margin-top: 20; margin-bottom: 0;"))throw new InvalidDataException("Table paragraphs must match the reference alignment and margins.");
    }
   }
  }
 }
 public static string Serialize(XElement root) {
  Validate(root);
  var buffer=new StringBuilder();
  using(var writer=XmlWriter.Create(buffer,new XmlWriterSettings{OmitXmlDeclaration=true,Indent=false,NewLineChars="\n"})) {
   writer.WriteStartElement(root.Name.LocalName);
   foreach(var field in root.Elements()) {
    writer.WriteWhitespace("\n");
    if(field.Name=="JUDGEMENT") {
     writer.WriteStartElement("JUDGEMENT");
     foreach(var block in field.Elements()){writer.WriteWhitespace("\n");Write(block,writer);}
     writer.WriteWhitespace("\n");writer.WriteFullEndElement();
    } else Write(field,writer);
   }
   writer.WriteWhitespace("\n");writer.WriteFullEndElement();
  }
  return buffer.ToString();
 }
 private static void Write(XElement element,XmlWriter writer) {
  writer.WriteStartElement(element.Name.LocalName);
  foreach(var attribute in element.Attributes())writer.WriteAttributeString(attribute.Name.LocalName,attribute.Value);
  foreach(var node in element.Nodes()) {
   if(node is XElement child)Write(child,writer);
   else if(node is XText text)writer.WriteString(text.Value);
   else throw new InvalidDataException("Only publication elements and text may be serialized.");
  }
  if(element.Name=="COUNSEL"||!element.IsEmpty)writer.WriteFullEndElement();else writer.WriteEndElement();
 }
}
