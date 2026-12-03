using Microsoft.Extensions.Options;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;
using XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;
using XMLAutoTagger.Infrastructure.Services.Legislation.Xml;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Services;

/// <summary>PDF -> positioned lines -> regions -> TOC skeleton -> bodies/notes/schedules -> reference XML.</summary>
public sealed class LegislationConversionService : ILegislationConversionService
{
    private readonly ConversionOptions _o;
    private readonly IWordLexicon _lexicon;

    public LegislationConversionService(IOptions<ConversionOptions> options, IWordLexicon lexicon)
    {
        _o = options.Value;
        _lexicon = lexicon;
    }

    public Task<ConversionResult> ConvertAsync(Stream pdf, LegislationMetadata meta, CancellationToken ct = default, IProgress<ConversionProgress>? progress = null)
        => Task.Run(() => Convert(pdf, meta, progress), ct);

    private ConversionResult Convert(Stream pdf, LegislationMetadata meta, IProgress<ConversionProgress>? progress)
    {
        void P(int pct, string stage) => progress?.Report(new ConversionProgress(pct, stage));
        var warn = new List<string>();

        P(2, "Reading PDF pages");
        var (all, pages) = PdfLineExtractor.Extract(pdf, _lexicon, _o,
            (p, total) => P(2 + (int)(53.0 * p / Math.Max(1, total)), $"Reading page {p} of {total}"));

        P(58, "Detecting document regions");
        var regions = DocumentSplitter.Split(all, _o, warn);
        if (regions.Body.Count == 0) throw new InvalidOperationException("Could not locate the Act body. " + string.Join(" ", warn));

        P(62, "Reading cover page, preamble and amendments");
        var act = ActMetadataExtractor.Extract(all, warn, subjectFallback: meta.Subject);
        if (act.ActNumber != null) meta.Number = act.ActNumber;
        if (act.RevisedYear != null) meta.Year = act.RevisedYear.Value;
        var front = FrontMatterParser.Parse(regions.Front, meta, act, warn);
        var preamble = FrontMatterParser.ParsePreamble(regions.Preamble);
        var amendments = AmendmentListParser.Parse(regions.Amendments, warn);

        P(68, "Building the table of contents");
        var toc = TocParser.Parse(regions.Toc, _o, warn);
        var (roots, sections) = StructureBuilder.Build(toc);

        P(74, "Splitting sections");
        BodyParser.Fill(regions.Body, toc, _o, warn);

        P(80, "Formatting paragraphs and definitions");
        foreach (var s in sections)
            s.Body.AddRange(BlockBuilder.Build(s.Lines, BuildMode.Section, s.Title.StartsWith("Interpretation", StringComparison.OrdinalIgnoreCase), _o));

        P(86, "Attaching notes");
        var notes = NotesParser.Parse(regions.NoteLines, _o, warn);
        NotesParser.AttachToSections(notes, sections, warn);

        P(90, "Parsing schedules");
        var schedules = ScheduleParser.Parse(regions.Schedules, meta, _o, warn);
        var scheduleNotes = new Dictionary<int, List<NoteEntry>>();
        foreach (var e in notes)
        {
            var w = NotesParser.ScheduleOrdinal(e.Ref, out var isForm);
            if (w == null || (isForm && !_o.IncludeFormNotes)) continue;
            var blk = schedules.FirstOrDefault(x => x.OrdinalWord == w);
            if (blk == null) continue;
            if (!scheduleNotes.TryGetValue(blk.Ordinal, out var list)) scheduleNotes[blk.Ordinal] = list = new();
            list.Add(e);
        }

        P(95, "Building XML");
        var doc = LegislationXmlWriter.Build(meta, front, amendments, preamble, roots, schedules, scheduleNotes);
        return new ConversionResult(doc, warn, new ConversionStats(pages, sections.Count, notes.Count, schedules.Count, warn.Count));
    }
}
