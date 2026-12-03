namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;
public record TableCell(int Column,int Colspan,int Rowspan,string Text,bool PreserveBreaks=false,bool Bold=false);
public record TableRow(bool IsHeader,List<TableCell> Cells);
public record TableRegion(int Page,double Left,double Bottom,double Right,double Top);
public class TableFragment {
 public int Page {get;set;}
 public TableRegion Region {get;set;} = new(0,0,0,0,0);
 public List<TableRow> Rows {get;set;}=[];
 public string SectionTitle {get;set;}="General";
 public string SectionSource {get;set;}="general";
 public int ColumnCount {get;set;}
}
public class ExtractedTable {
 public int? AfterParagraph {get;set;}
 // Immutable-in-practice physical snapshots: NEVER stitched, deduplicated or moved across pages.
 public List<TableFragment> Fragments {get;set;}=[];
 public string SectionTitle {get;set;}="General";
 public string SectionSource {get;set;}="general";
 public List<TableRegion> Regions {get;set;}=[];
 public List<TableRow> Rows {get;set;}=[];
 public int ColumnCount {get;set;}
 public int FirstPage {get;set;}
 public int LastPage {get;set;}
 public double Left {get;set;} public double Right {get;set;}
 public double Top {get;set;} public double Bottom {get;set;}
 public List<double> Columns {get;set;}=[];
 public string Method {get;set;}="ruled";
}
public record TableExtractionResult(IReadOnlyList<ExtractedTable> Tables,IReadOnlyList<string> Warnings);
public record GridLine(double X1,double Y1,double X2,double Y2) {
 public bool Horizontal=>Math.Abs(Y1-Y2)<1;
 public bool Vertical=>Math.Abs(X1-X2)<1;
 public double Left=>Math.Min(X1,X2);public double Right=>Math.Max(X1,X2);
 public double Bottom=>Math.Min(Y1,Y2);public double Top=>Math.Max(Y1,Y2);
}
