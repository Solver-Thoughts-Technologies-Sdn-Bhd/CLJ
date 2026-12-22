using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

if (args[0] == "golden")
{
    return await GoldenMode(args);
}
if (args[0] == "dump")
{
    return DumpMode(args);
}
var pdfPath = args[0];
var mode = args[1];
using var doc = PdfDocument.Open(pdfPath);
if (mode == "lines")
{
    var pageNo = int.Parse(args[2]);
    double? y0 = args.Length > 3 ? double.Parse(args[3]) : null;
    double? y1 = args.Length > 4 ? double.Parse(args[4]) : null;
    var page = doc.GetPage(pageNo);
    foreach (var g in page.GetWords().GroupBy(w => Math.Round(w.BoundingBox.Bottom, 1)).OrderByDescending(g => g.Key))
    {
        if (y0 is not null && (g.Key < y0 || g.Key > y1)) continue;
        var sb = new System.Text.StringBuilder();
        double prev = double.NaN;
        foreach (var w in g.OrderBy(w => w.BoundingBox.Left))
        {
            if (!double.IsNaN(prev) && w.BoundingBox.Left - prev > 1.5) sb.Append($"[g{w.BoundingBox.Left - prev:F0}]");
            else if (!double.IsNaN(prev)) sb.Append(' ');
            var det = w.Letters.FirstOrDefault()?.FontDetails;
            sb.Append(w.Text);
            sb.Append($"<{(det?.IsBold == true ? "B" : "")}{(det?.IsItalic == true ? "I" : "")}{det?.Name?.Replace("KABYRI+","").Replace("UHXGBO+","")}>");
            prev = w.BoundingBox.Right;
        }
        Console.WriteLine($"y={g.Key:F1} | {sb}");
    }
}
return 1;

static int DumpMode(string[] args)
{
    var pdfPath = args[1];
    var startPage = args.Length > 3 ? int.Parse(args[2]) : 1;
    var endPage = args.Length > 4 ? int.Parse(args[3]) : int.MaxValue;
    var outPath = args.Length > 4 ? args[4] : args.Length > 3 ? args[3] : "layout.tsv";
    var reader = new LegalXml.Infrastructure.Text.PdfPigLayoutReader(60);
    var pages = reader.Read(pdfPath);
    using var writer = new StreamWriter(outPath, false, new System.Text.UTF8Encoding(false));
    foreach (var page in pages.Where(p => p.Number >= startPage && p.Number <= endPage))
    {
        foreach (var line in page.Lines)
        {
            var words = string.Join(" ", line.Words.Select(w =>
                $"{w.X:F2}:{w.Right:F2}:{w.Text.Replace("\t", " ").Replace("\r", " ").Replace("\n", " ")}:{(w.IsBold ? "B" : "")}{(w.IsItalic ? "I" : "")}"));
            writer.WriteLine($"{page.Number}\t{line.Baseline:F2}\t{line.Text.Replace("\t", " ").Replace("\r", " ").Replace("\n", " ")}\t{words}");
        }
    }
    Console.WriteLine($"wrote {outPath}");
    return 0;
}

static async Task<int> GoldenMode(string[] args)
{
    var rulesPath = args[2];
    var metaPath = args[3];
    var goldenDir = args[4];
    var outDir = args[5];
    Directory.CreateDirectory(outDir);
    using var rulesDoc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(rulesPath));
    var parserId = rulesDoc.RootElement.GetProperty("parser").GetString() ?? "StateEnactmentParser";
    var detector = new LegalXml.Infrastructure.Language.AutoLanguageDetector(Path.Combine(FindRepoRoot(), "config", "language-markers.json"));
    var layoutReader = new LegalXml.Infrastructure.Text.PdfPigLayoutReader(parserId == "StateSubsidiaryParser" ? 60 : 200);
    LegalXml.Contracts.IDocumentParser parser;
    if (parserId == "StateSubsidiaryParser")
    {
        var rules = LegalXml.Infrastructure.Configuration.RulesLoader.Load<LegalXml.Parsers.StateSubsidiary.StateSubsidiaryRules>(rulesPath);
        parser = new LegalXml.Parsers.StateSubsidiary.StateSubsidiaryParser(rules, detector, layoutReader);
    }
    else if (parserId == "StateEnactmentAmendmentParser")
    {
        var rules = LegalXml.Infrastructure.Configuration.RulesLoader.Load<LegalXml.Parsers.StateEnactmentAmendment.StateEnactmentAmendmentRules>(rulesPath);
        parser = new LegalXml.Parsers.StateEnactmentAmendment.StateEnactmentAmendmentParser(rules, detector, layoutReader);
    }
    else
    {
        var rules = LegalXml.Infrastructure.Configuration.RulesLoader.Load<LegalXml.Parsers.StateEnactment.StateEnactmentRules>(rulesPath);
        parser = new LegalXml.Parsers.StateEnactment.StateEnactmentParser(rules, detector, layoutReader);
    }
    var request = new LegalXml.Contracts.ExtractionRequest
    {
        PdfPath = args[1],
        TaxonomyCode = parser.TaxonomyCode,
        LanguageMode = LegalXml.Contracts.LanguageMode.Auto,
        MetadataPath = metaPath == "-" ? null : metaPath,
    };
    var result = await parser.ExtractAsync(request);
    Console.WriteLine($"status={result.Status} docs={result.Documents.Count} diags={result.Diagnostics.Count}");
    foreach (var d in result.Diagnostics)
        Console.WriteLine($"  DIAG {d.Severity} {d.Code} p{d.PageNumber} [{d.Context}] {d.Message}");
    foreach (var doc2 in result.Documents)
    {
        var outPath = Path.Combine(outDir, doc2.DocumentId + ".xml");
        File.WriteAllText(outPath, doc2.Xml, new System.Text.UTF8Encoding(false));
        var goldenPath = Path.Combine(goldenDir, doc2.DocumentId + ".xml");
        if (!File.Exists(goldenPath)) { Console.WriteLine($"  {doc2.DocumentId}: NO GOLDEN"); continue; }
        var ok = Diff(doc2.Xml, File.ReadAllText(goldenPath), doc2.DocumentId);
        Console.WriteLine($"  {doc2.DocumentId}: {(ok ? "MATCH" : "DIFF")}");
    }
    return 0;
}

static string FindRepoRoot()
{
    var dir = AppContext.BaseDirectory;
    while (dir is not null && !File.Exists(Path.Combine(dir, "LegalXml.StateLegislation.slnx")))
        dir = Path.GetDirectoryName(dir);
    return dir ?? AppContext.BaseDirectory;
}

static bool Diff(string actual, string golden, string id)
{
    if (actual == golden) return true;
    var a = actual.Replace("\r\n", "\n").Split('\n');
    var g = golden.Replace("\r\n", "\n").Split('\n');
    var max = Math.Max(a.Length, g.Length);
    var shown = 0;
    for (var i = 0; i < max && shown < 30; i++)
    {
        var av = i < a.Length ? a[i] : "<eof>";
        var gv = i < g.Length ? g[i] : "<eof>";
        if (av != gv)
        {
            var cp = 0;
            while (cp < Math.Min(av.Length, gv.Length) && av[cp] == gv[cp]) cp++;
            Console.WriteLine($"    L{i + 1} (diff@{cp}):");
            Console.WriteLine($"      exp: ...{Trunc(gv[Math.Max(0, cp - 40)..])}");
            Console.WriteLine($"      got: ...{Trunc(av[Math.Max(0, cp - 40)..])}");
            shown++;
        }
    }
    if (a.Length != g.Length) Console.WriteLine($"    line count: expected {g.Length} got {a.Length}");
    return false;
}

static string Trunc(string s) => s.Length > 200 ? s[..200] + "…" : s;
