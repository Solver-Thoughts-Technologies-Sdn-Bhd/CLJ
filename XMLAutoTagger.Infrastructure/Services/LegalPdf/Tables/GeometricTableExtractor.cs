using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;

/// <summary>Axis-aligned vector grids, plus conservative aligned dialogue/key-value blocks.
/// Does not infer exact merged spans from whitespace alone.</summary>
public sealed class GeometricTableExtractor
{
 internal const double Tolerance=1.3;
 public TableExtractionResult Extract(PdfDocument pdf,CancellationToken cancellationToken=default)
 {
  var tables=new List<ExtractedTable>();var warnings=new List<string>();var sectionMapper=new TableSectionMapper();
  foreach(var page in pdf.GetPages()) {
   cancellationToken.ThrowIfCancellationRequested();
   var lines=GetLines(page);
   if(lines.Count>4000) {warnings.Add($"Page {page.Number}: too many vector segments for reliable table analysis; review manually.");continue;}
   var pageTables=new List<ExtractedTable>();
   foreach(var component in Components(lines)) {
    var table=BuildGrid(component,page,warnings);
    if(table!=null)pageTables.Add(table);
   }
   pageTables.AddRange(BorderlessTableDetector.Extract(page,pageTables));
   sectionMapper.Map(page,pageTables);
   foreach(var table in pageTables.OrderByDescending(t=>t.Top).ThenBy(t=>t.Left)) {
    var region=new TableRegion(page.Number,table.Left,table.Bottom,table.Right,table.Top);
    table.Regions.Add(region);
    table.Fragments.Add(new(){Page=page.Number,Region=region,ColumnCount=table.ColumnCount,
     SectionTitle=table.SectionTitle,SectionSource=table.SectionSource,
     Rows=table.Rows.Select(r=>r with{Cells=r.Cells.Select(c=>c with{}).ToList()}).ToList()});
    var previous=tables.LastOrDefault();
    if(previous!=null && CanContinue(previous,table,page.Height)) Stitch(previous,table,warnings);
    else tables.Add(table);
   }
  }
  return new(tables,warnings);
 }
 public static List<GridLine> GetLines(Page page)
 {
  var lines=new List<GridLine>();
  foreach(var path in page.Paths.Where(p=>p.IsStroked||p.IsFilled))foreach(var sub in path) {
   if(path.IsStroked)foreach(var line in sub.Commands.OfType<PdfSubpath.Line>()) {
    var l=new GridLine(line.From.X,line.From.Y,line.To.X,line.To.Y);
    if((l.Horizontal&&l.Right-l.Left>15)||(l.Vertical&&l.Top-l.Bottom>6))lines.Add(l);
   }
   var rect=sub.GetBoundingRectangle();
   if(rect is {} r) {
    if(r.Height<2&&r.Width>15)lines.Add(new(r.Left,(r.Top+r.Bottom)/2,r.Right,(r.Top+r.Bottom)/2));
    else if(r.Width<2&&r.Height>6)lines.Add(new((r.Left+r.Right)/2,r.Bottom,(r.Left+r.Right)/2,r.Top));
    else if(sub.IsDrawnAsRectangle&&path.IsStroked) {
     lines.Add(new(r.Left,r.Top,r.Right,r.Top));lines.Add(new(r.Left,r.Bottom,r.Right,r.Bottom));
     lines.Add(new(r.Left,r.Bottom,r.Left,r.Top));lines.Add(new(r.Right,r.Bottom,r.Right,r.Top));
    }
   }
  }
  return lines.Distinct().ToList();
 }
 private static List<List<GridLine>> Components(List<GridLine> lines)
 {
  var dsu=new UnionFind(lines.Count);
  for(var i=0;i<lines.Count;i++)for(var j=i+1;j<lines.Count;j++) {
   var a=lines[i];var b=lines[j];
   if(a.Right+Tolerance>=b.Left&&b.Right+Tolerance>=a.Left&&a.Top+Tolerance>=b.Bottom&&b.Top+Tolerance>=a.Bottom)dsu.Join(i,j);
  }
  return Enumerable.Range(0,lines.Count).GroupBy(dsu.Find).Select(g=>g.Select(i=>lines[i]).ToList()).ToList();
 }
 public static List<double> Cluster(IEnumerable<double> source)
 {
  var groups=new List<List<double>>();foreach(var x in source.Order()) {
   if(groups.Count==0||x-groups[^1].Average()>Tolerance)groups.Add([x]);else groups[^1].Add(x);
  }
  return groups.Select(g=>g.Average()).ToList();
 }
 private static ExtractedTable? BuildGrid(List<GridLine> segments,Page page,List<string> warnings)
 {
  var h=segments.Where(l=>l.Horizontal).ToList();var v=segments.Where(l=>l.Vertical).ToList();
  var xs=Cluster(v.Select(l=>l.X1));var ys=Cluster(h.Select(l=>l.Y1)).OrderDescending().ToList();
  if(xs.Count<3||ys.Count<2||xs.Count>40||ys.Count>500)return null;
  var cols=xs.Count-1;var rows=ys.Count-1;
  if((xs[^1]-xs[0])<60||(ys[0]-ys[^1])<12)return null;
  bool V(int x,int y)=>Coverage(v.Where(l=>Math.Abs(l.X1-xs[x])<Tolerance),ys[y+1],ys[y],false)>0.75;
  bool H(int x,int y)=>Coverage(h.Where(l=>Math.Abs(l.Y1-ys[y])<Tolerance),xs[x],xs[x+1],true)>0.75;
  var dsu=new UnionFind(cols*rows);
  for(var r=0;r<rows;r++)for(var c=0;c<cols;c++) {
   if(c+1<cols&&!V(c+1,r))dsu.Join(r*cols+c,r*cols+c+1);
   if(r+1<rows&&!H(c,r+1))dsu.Join(r*cols+c,(r+1)*cols+c);
  }
  var table=new ExtractedTable{ColumnCount=cols,FirstPage=page.Number,LastPage=page.Number,Left=xs[0],Right=xs[^1],Top=ys[0],Bottom=ys[^1],Columns=xs};
  table.Rows=Enumerable.Range(0,rows).Select(_=>new TableRow(false,[])).ToList();
  var all=page.Letters.Where(l=>!string.IsNullOrWhiteSpace(l.Value)).ToList();
  foreach(var group in Enumerable.Range(0,rows*cols).GroupBy(dsu.Find)) {
   var rr=group.Select(i=>i/cols).ToArray();var cc=group.Select(i=>i%cols).ToArray();
   var top=rr.Min();var bottom=rr.Max();var left=cc.Min();var right=cc.Max();
   if(group.Count()!=(bottom-top+1)*(right-left+1)) {
    warnings.Add($"Page {page.Number}: nonrectangular grid region; table requires manual review.");return null;
   }
   var letters=all.Where(l=>CenterX(l)>xs[left]+0.1&&CenterX(l)<xs[right+1]-0.1&&CenterY(l)>ys[bottom+1]+0.1&&CenterY(l)<ys[top]-0.1).ToList();
   table.Rows[top].Cells.Add(new(left,right-left+1,bottom-top+1,ReadText(letters)));
  }
  foreach(var row in table.Rows)row.Cells.Sort((a,b)=>a.Column.CompareTo(b.Column));
  if(table.Rows.Sum(r=>r.Cells.Count(c=>c.Text.Length>0))<2)return null;
  for(var r=0;r<rows;r++) {
   var rowLetters=all.Where(l=>CenterY(l)<=ys[r]&&CenterY(l)>=ys[r+1]&&CenterX(l)>=xs[0]&&CenterX(l)<=xs[^1]).ToList();
   var bold=rowLetters.Count==0?0:rowLetters.Count(l=>(l.FontName??"").Contains("Bold",StringComparison.OrdinalIgnoreCase))/(double)rowLetters.Count;
   var text=string.Join(" ",table.Rows[r].Cells.Select(c=>c.Text));
   var labels=Regex.Matches(text,@"\b(?:Bil\.?|Nama Saksi|Jawatan|Saksi Pendakwaan|Description|Amount|Jumlah|Pertuduhan|Tarikh|No\.? Kes|Ekshibit)\b",RegexOptions.IgnoreCase,TimeSpan.FromSeconds(1)).Select(m=>m.Value.ToLowerInvariant()).Distinct().Count();
   var header=bold>.55 || (r==0&&labels>=2&&!Regex.IsMatch(text,@"^\s*\d+[.)]",RegexOptions.None,TimeSpan.FromSeconds(1)));
   if(!header)break;
   table.Rows[r]=table.Rows[r] with{IsHeader=true};
  }
  return table;
 }
 private static double Coverage(IEnumerable<GridLine> segments,double start,double end,bool horizontal)
 {
  var intervals=segments.Select(l=>(Start:Math.Max(start,horizontal?l.Left:l.Bottom),End:Math.Min(end,horizontal?l.Right:l.Top))).Where(i=>i.End>i.Start).OrderBy(i=>i.Start);
  double covered=0,until=start;foreach(var i in intervals){covered+=Math.Max(0,i.End-Math.Max(until,i.Start));until=Math.Max(until,i.End);}return covered/Math.Max(0.01,end-start);
 }
 public static double CenterX(Letter l)=>(l.GlyphRectangle.Left+l.GlyphRectangle.Right)/2;
 public static double CenterY(Letter l)=>(l.GlyphRectangle.Bottom+l.GlyphRectangle.Top)/2;
 public static List<List<Letter>> TextLines(IEnumerable<Letter> source)
 {
  var result=new List<List<Letter>>();
  foreach(var letter in source.Where(l=>!string.IsNullOrWhiteSpace(l.Value)).OrderByDescending(l=>l.StartBaseLine.Y).ThenBy(l=>l.StartBaseLine.X)) {
   if(result.Count==0||Math.Abs(result[^1].Average(l=>l.StartBaseLine.Y)-letter.StartBaseLine.Y)>2.2)result.Add([letter]);else result[^1].Add(letter);
  }
  return result;
 }
 public static string ReadLine(IEnumerable<Letter> source)
 {
  var letters=source.GroupBy(l=>(l.Value,X:Math.Round(l.StartBaseLine.X,1),Y:Math.Round(l.StartBaseLine.Y,1))).Select(g=>g.First()).OrderBy(l=>l.StartBaseLine.X).ToArray();
  var sb=new StringBuilder();Letter? previous=null;
  foreach(var letter in letters) {
   if(previous!=null&&letter.StartBaseLine.X-previous.EndBaseLine.X>Math.Max(1.1,letter.PointSize*.17))sb.Append(' ');
   sb.Append(letter.Value);previous=letter;
  }
  return sb.ToString();
 }
 public static string ReadText(IEnumerable<Letter> letters)=>CellTextCleaner.Clean(string.Join("\n",TextLines(letters).Select(ReadLine)));
 private static bool CanContinue(ExtractedTable previous,ExtractedTable next,double height)
 {
  if(previous.Fragments.LastOrDefault()?.SectionTitle!=next.SectionTitle)return false;
  if(previous.Method!=next.Method||previous.LastPage+1!=next.FirstPage||previous.ColumnCount!=next.ColumnCount)return false;
  if(previous.Method=="dialogue")return previous.Bottom<150&&next.Top>height-180;
  if(previous.Method!="ruled"||previous.Bottom>150||next.Top<height-150)return false;
  return previous.Columns.Zip(next.Columns).All(p=>Math.Abs(p.First-p.Second)<3);
 }
 private static void Stitch(ExtractedTable target,ExtractedTable next,List<string> warnings)
 {
  var incoming=next.Rows.ToList();
  if(incoming.Count>0&&incoming[0].IsHeader&&target.Rows[0].IsHeader&&string.Join("|",incoming[0].Cells.Select(c=>c.Text))==string.Join("|",target.Rows[0].Cells.Select(c=>c.Text)))incoming.RemoveAt(0);
  // A sparse first row can be a physical continuation of a cell split by the page break.
  if(target.Method=="ruled"&&incoming.Count>0&&target.Rows.Count>0&&incoming[0].Cells.Count==target.Rows[^1].Cells.Count&&incoming[0].Cells.Any(c=>c.Text.Length>0)&&incoming[0].Cells.Where(c=>c.Column==0||c.Column==2).All(c=>c.Text.Length==0)) {
   var old=target.Rows[^1];var first=incoming[0];
   if(old.Cells.All(c=>c.Colspan==1&&c.Rowspan==1)&&first.Cells.All(c=>c.Colspan==1&&c.Rowspan==1)) {
    warnings.Add($"Page {next.FirstPage}: joined a sparse first-row fragment to the previous page; verify the cross-page cell continuation.");
    target.Rows[^1]=old with{Cells=old.Cells.Select(c=>c with{Text=CellTextCleaner.Clean(c.Text+" "+first.Cells.Single(n=>n.Column==c.Column).Text)}).ToList()};incoming.RemoveAt(0);
   }
  }
  target.Fragments.AddRange(next.Fragments);target.Regions.AddRange(next.Regions);target.Rows.AddRange(incoming);target.LastPage=next.LastPage;target.Bottom=next.Bottom;
 }
 private sealed class UnionFind(int n) {
  private readonly int[] parent=Enumerable.Range(0,n).ToArray();
  public int Find(int x){while(parent[x]!=x){parent[x]=parent[parent[x]];x=parent[x];}return x;}
  public void Join(int a,int b){a=Find(a);b=Find(b);if(a!=b)parent[b]=a;}
 }
}
