using System.Text;
using System.Xml;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;

public static class TableXmlExporter
{
 public static void Validate(ExtractedTable table) => ValidateGrid(table.Rows,table.ColumnCount);
 public static void ValidateGrid(IReadOnlyList<TableRow> rows,int columnCount) {
  if(columnCount<1||rows.Count==0)throw new InvalidDataException("A table needs rows and columns.");
  var occupied=new bool[rows.Count,columnCount];
  for(var r=0;r<rows.Count;r++)foreach(var cell in rows[r].Cells) {
   if(cell.Column<0||cell.Colspan<1||cell.Rowspan<1||cell.Column+cell.Colspan>columnCount||r+cell.Rowspan>rows.Count)throw new InvalidDataException("Invalid merged-cell extent.");
   for(var y=r;y<r+cell.Rowspan;y++)for(var x=cell.Column;x<cell.Column+cell.Colspan;x++) {
    if(occupied[y,x])throw new InvalidDataException("Overlapping cells or placeholders inside a merged cell.");occupied[y,x]=true;
   }
  }
  foreach(var value in occupied)if(!value)throw new InvalidDataException("Unrepresented visual cell in a table row.");
 }
 public record PageTable(int LogicalNumber,TableFragment Fragment,bool IsContinuation) {
  public string Id=>$"t_{Fragment.Page}_{LogicalNumber}";
 }
 public static IReadOnlyList<PageTable> GetPageTables(IReadOnlyList<ExtractedTable> tables) {
  var result=new List<PageTable>();var logical=0;
  foreach(var table in tables) {
   logical++;Validate(table);
   var fragments=table.Fragments.OrderBy(f=>f.Page).ToArray();
   if(fragments.Length==0) {
    // Never guess source page 1 or split already-stitched rows using guessed row counts.
    if(table.FirstPage<1||table.LastPage!=table.FirstPage)throw new InvalidDataException("Exact physical table fragments are required. Re-extract the PDF; a page cannot be invented from stitched rows.");
    fragments=[new(){Page=table.FirstPage,ColumnCount=table.ColumnCount,Rows=table.Rows,
     Region=new(table.FirstPage,table.Left,table.Bottom,table.Right,table.Top),SectionTitle=table.SectionTitle,SectionSource=table.SectionSource}];
   }
   if(fragments.Select(f=>f.Page).Distinct().Count()!=fragments.Length)throw new InvalidDataException("A logical table cannot have duplicate fragments on the same PDF page.");
   for(var i=0;i<fragments.Length;i++) {
    var f=fragments[i];
    if(f.Page<1||f.Region.Page!=f.Page||f.ColumnCount!=table.ColumnCount||string.IsNullOrWhiteSpace(f.SectionTitle))throw new InvalidDataException("Invalid page or section mapping.");
    ValidateGrid(f.Rows,f.ColumnCount);result.Add(new(logical,f,i>0));
   }
  }
  return result.OrderBy(p=>p.Fragment.Page).ThenByDescending(p=>p.Fragment.Region.Top).ThenBy(p=>p.Fragment.Region.Left).ThenBy(p=>p.LogicalNumber).ToArray();
 }
 public static string Export(IReadOnlyList<ExtractedTable> tables) {
  var pageTables=GetPageTables(tables);var sb=new StringBuilder();
  using(var writer=XmlWriter.Create(sb,new XmlWriterSettings{OmitXmlDeclaration=true,Indent=true,NewLineChars="\n"})) {
   writer.WriteStartElement("tables");var cellId=0;
   foreach(var page in pageTables.GroupBy(p=>p.Fragment.Page)) {
    writer.WriteStartElement("page");writer.WriteAttributeString("number",page.Key.ToString(System.Globalization.CultureInfo.InvariantCulture));
    string? currentSection=null;
    foreach(var item in page) {
     var f=item.Fragment;
     // Coalesce only adjacent equal titles, never GroupBy(title), which would reorder A/B/A.
     if(currentSection!=f.SectionTitle) {
      if(currentSection!=null)writer.WriteFullEndElement();
      writer.WriteStartElement("section");writer.WriteAttributeString("title",f.SectionTitle);currentSection=f.SectionTitle;
     }
     writer.WriteStartElement("table");writer.WriteAttributeString("id",item.Id);writer.WriteAttributeString("is_continuation",item.IsContinuation?"true":"false");
     foreach(var row in f.Rows) {
      writer.WriteStartElement("row");writer.WriteAttributeString("is_header",row.IsHeader?"true":"false");
      foreach(var cell in row.Cells.OrderBy(c=>c.Column)) {
       writer.WriteStartElement("cell");writer.WriteAttributeString("id",$"c_{++cellId}");writer.WriteAttributeString("colspan",cell.Colspan.ToString(System.Globalization.CultureInfo.InvariantCulture));writer.WriteAttributeString("rowspan",cell.Rowspan.ToString(System.Globalization.CultureInfo.InvariantCulture));
       if(cell.PreserveBreaks) {
        var lines=cell.Text.Replace("\r","").Split('\n');for(var i=0;i<lines.Length;i++){if(i>0){writer.WriteStartElement("br");writer.WriteEndElement();}writer.WriteString(CellTextCleaner.Clean(lines[i]));}
       } else writer.WriteString(CellTextCleaner.Clean(cell.Text));
       writer.WriteFullEndElement();
      }
      writer.WriteFullEndElement();
     }
     writer.WriteFullEndElement();
    }
    if(currentSection!=null)writer.WriteFullEndElement();
    writer.WriteFullEndElement();
   }
   writer.WriteFullEndElement();
  }
  return sb.ToString();
 }
}
