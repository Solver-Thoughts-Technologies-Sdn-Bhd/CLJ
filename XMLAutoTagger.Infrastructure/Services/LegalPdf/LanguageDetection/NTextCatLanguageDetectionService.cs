using System.Diagnostics;
using System.Text.RegularExpressions;
using NTextCat;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.LanguageDetection;

/// <summary>Offline two-language n-gram ranking. Scores are normalized distance evidence,
/// not calibrated probabilities. Models are embedded, loaded once, never downloaded at runtime.</summary>
public sealed class NTextCatLanguageDetectionService : ILanguageDetectionService
{
    private readonly RankedLanguageIdentifier identifier;
    private readonly LanguageDetectionOptions options;
    private static readonly Regex Words = new(@"\p{L}+", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly HashSet<string> Evidence = new(("the of and to in is that for with by from this was were " +
        "court shall which has been not be as on a an under plaintiff defendant judgment section act schedule part " +
        "yang dan di ke dari ini itu adalah dengan dalam oleh untuk tidak telah pada bagi akan mahkamah " +
        "plaintif defendan perayu responden penghakiman seksyen akta jadual bahagian hendaklah bahawa").Split(' '));
    private static readonly Lazy<NTextCatLanguageDetectionService> SharedInstance = new(() => new());
    public static NTextCatLanguageDetectionService Shared => SharedInstance.Value;

    public NTextCatLanguageDetectionService(LanguageDetectionOptions? options = null)
    {
        this.options = options ?? new();
        if(this.options.MaxCharactersPerPage is < 200 or > 20000 || this.options.MaxBodySamples is < 1 or > 8 ||
            this.options.MinimumWords < 3 || this.options.MinimumConfidence is <= 0.5 or > 1)
            throw new ArgumentOutOfRangeException(nameof(options), "Invalid language sampling/threshold options.");
        var asm = typeof(NTextCatLanguageDetectionService).Assembly;
        var resName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("EnglishMalay.profile.xml", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Embedded language model is missing.");
        using var stream = asm.GetManifestResourceStream(resName)
            ?? throw new InvalidOperationException("Embedded language model stream could not be opened.");
        identifier = new RankedLanguageIdentifierFactory().Load(stream);
    }
    public TextLanguageResult DetectText(string text)
    {
        text = text.Length > options.MaxCharactersPerPage ? text[..options.MaxCharactersPerPage] : text;
        var words = Words.Matches(text).Select(w => w.Value.ToLowerInvariant()).ToArray();
        if(words.Length < options.MinimumWords || words.Count(Evidence.Contains) < 3)
            return new("en",0,true,words.Length,[new("en",0.5),new("ms",0.5)]);
        // NTextCat distances: lower is better. Enumerate inside Identify to avoid deferred shared work.
        // Its model/classifier state is read-only after construction; all query features are local.
        var distances = identifier.Identify(text).ToArray();
        if(distances.Length < 2) return new("en",0,true,words.Length,[new("en",0.5),new("ms",0.5)]);
        var scale = Math.Max(1,distances.Max(x=>x.Item2));
        var values=distances.Select(x=>(Code:x.Item1.Iso639_3,Weight:Math.Exp(-12*x.Item2/scale))).ToArray();
        var total=values.Sum(x=>x.Weight);
        var scores=values.Select(x=>new LanguageScore(x.Code,x.Weight/total)).OrderByDescending(x=>x.Score).ToArray();
        var best=scores[0]; var fallback=best.Score<options.MinimumConfidence;
        return new(fallback?"en":best.Language,best.Score,fallback,words.Length,scores);
    }
    public DocumentLanguageResult Detect(PdfDocument pdf,Func<int,string>? readPage=null,CancellationToken cancellationToken=default)
    {
        var timer=Stopwatch.StartNew();
        readPage ??= n=>PdfTextCleaner.CleanPage(ContentOrderTextExtractor.GetText(pdf.GetPage(n)));
        var cache=new Dictionary<int,string>();
        string Read(int n) { cancellationToken.ThrowIfCancellationRequested(); if(!cache.TryGetValue(n,out var s))cache[n]=s=readPage(n);return s; }
        if(pdf.NumberOfPages==0) return new("en","en","en",0,false,true,[],[new("en",0.5),new("ms",0.5)],timer.Elapsed.TotalMilliseconds);
        var cover=DetectText(Read(1));
        // A names-heavy court cover can have little statistical prose. Only on low confidence,
        // use unambiguous legal heading markers as cover hints (never as body-language votes).
        var coverHint = Regex.IsMatch(Read(1), @"(?im)^\s*DALAM\s+MAHKAMAH\b", RegexOptions.None, TimeSpan.FromSeconds(1)) ? "ms" :
            Regex.IsMatch(Read(1), @"(?im)^\s*IN\s+THE\s+.*COURT\b", RegexOptions.None, TimeSpan.FromSeconds(1)) ? "en" : null;
        var coverCode = cover.IsFallback && coverHint != null ? coverHint : cover.Language;
        var coverUnknown = cover.IsFallback && coverHint == null;
        var opening=DetectText(string.Join("\n",Enumerable.Range(1,Math.Min(2,pdf.NumberOfPages)).Select(Read)));
        // Exclude the cover. Spread bounded samples across the body, not just page 2.
        // Do not sample a counsel-only last page when a penultimate body page is available.
        var last=pdf.NumberOfPages>3?pdf.NumberOfPages-1:pdf.NumberOfPages;
        var first=pdf.NumberOfPages>3?3:Math.Min(2,pdf.NumberOfPages);
        var indices=Enumerable.Range(0,options.MaxBodySamples).Select(i=>first+(int)Math.Round((last-first)*i/(double)Math.Max(1,options.MaxBodySamples-1))).Distinct().ToArray();
        var samples=indices.Select(n=>DetectText(Read(n))).ToArray();
        var valid=samples.Where(x=>!x.IsFallback).ToArray();
        var scores=new[]{"en","ms"}.Select(code=>new LanguageScore(code,valid.Length==0?0.5:
            valid.Sum(x=>x.Scores.Single(s=>s.Language==code).Score*Math.Min(x.EvidenceWords,250))/valid.Sum(x=>(double)Math.Min(x.EvidenceWords,250)))).OrderByDescending(s=>s.Score).ToArray();
        var fallback=valid.Length==0||scores[0].Score<options.MinimumConfidence;
        var primary=fallback?"en":scores[0].Language;
        var mixed=(!coverUnknown && coverCode!=primary) || valid.Select(x=>x.Language).Distinct().Count()>1;
        return new(primary,coverCode,opening.Language,valid.Length==0?0:scores[0].Score,mixed,fallback,
            cache.Keys.Order().ToArray(),scores,timer.Elapsed.TotalMilliseconds,coverUnknown,cover.Confidence,
            cover.IsFallback && coverHint!=null ? "legal-heading-hint" : coverUnknown ? "english-fallback" : "statistical");
    }
}
