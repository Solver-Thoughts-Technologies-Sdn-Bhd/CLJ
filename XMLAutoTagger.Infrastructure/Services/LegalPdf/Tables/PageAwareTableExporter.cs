using System.Globalization;
using System.Xml.Linq;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;

/// <summary>
/// Separate physical-page export, deliberately independent of SMCU publication XML and the
/// legacy diagnostic schema. Only captured physical fragments are used, never stitched rows.
/// The Pages envelope contains every physical PDF page, including pages without tables.
/// </summary>
public static class PageAwareTableExporter
{
 public static XElement Export(IReadOnlyList<ExtractedTable> tables,int pageCount,CancellationToken cancellationToken=default)
 {
  if(pageCount<1||pageCount>200)throw new ArgumentOutOfRangeException(nameof(pageCount));
  var fragments=TableXmlExporter.GetPageTables(tables);
  if(fragments.Any(t=>t.Fragment.Page>pageCount))throw new InvalidDataException("Table fragment is outside the source PDF page range.");
  var root=new XElement("Pages");
  for(var page=1;page<=pageCount;page++) {
   cancellationToken.ThrowIfCancellationRequested();
   var node=new XElement("Page",new XAttribute("number",page.ToString(CultureInfo.InvariantCulture)));
   foreach(var item in fragments.Where(t=>t.Fragment.Page==page))node.Add(RenderFragment(item));
   root.Add(node);
  }
  return root;
 }

 /// <summary>Render the supplied table vocabulary exactly: blockquote/p/b/table/tbody/tr/td.
 /// Row/column spans are page-local; no placeholder td is emitted under a merged cell.
 /// Labels reuse the logical table number across continuation pages, without inventing tags.</summary>
 private static XElement RenderFragment(TableXmlExporter.PageTable item)
 {
  var body=new XElement("tbody");
  foreach(var row in item.Fragment.Rows) {
   var tr=new XElement("tr");
   foreach(var cell in row.Cells.OrderBy(c=>c.Column)) {
    var td=new XElement("td",new XAttribute("align",row.IsHeader?"center":"left"),new XAttribute("valign","top"));
    if(cell.Colspan>1)td.Add(new XAttribute("colspan",cell.Colspan));
    if(cell.Rowspan>1)td.Add(new XAttribute("rowspan",cell.Rowspan));
    if(row.IsHeader)td.Add(new XAttribute("style","background-color: #dadada; color: black;"));
    // One p per source line avoids br or extra layout tags outside the requested vocabulary.
    // XElement escapes source text; PDF strings are never interpreted as HTML/XML markup.
    var lines=cell.PreserveBreaks?cell.Text.Replace("\r","").Split('\n'):new[]{cell.Text};
    foreach(var line in lines) {
     var text=CellTextCleaner.Clean(line);
     if(text.Length>0)td.Add(new XElement("p",row.IsHeader||cell.Bold?(object)new XElement("b",text):text));
    }
    tr.Add(td);
   }
   body.Add(tr);
  }
  return new XElement("blockquote",
   new XElement("p",new XAttribute("align","center"),new XAttribute("style","margin-top: 0; margin-bottom: 0"),new XElement("b",$"Table {item.LogicalNumber}")),
   new XElement("table",new XAttribute("border","1"),new XAttribute("cellpadding","0"),new XAttribute("cellspacing","0"),new XAttribute("style","border-collapse: collapse"),new XAttribute("bordercolor","#111111"),body));
 }
}
