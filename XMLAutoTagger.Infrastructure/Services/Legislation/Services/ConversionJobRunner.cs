using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;
using XMLAutoTagger.Infrastructure.Services.Legislation.Xml;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Services;

public enum JobStatus { Running, Done, Failed }

public sealed class ConversionJob
{
    public string Id { get; init; } = "";
    public string SourceName { get; init; } = "";
    public DateTime Created { get; init; } = DateTime.UtcNow;
    public volatile JobStatus Status = JobStatus.Running;
    public volatile int Percent;
    public volatile string Stage = "Queued";
    public string? Error;
    public string? Xml;
    public string FileName = "output.xml";
    public IReadOnlyList<string> Warnings = Array.Empty<string>();
    public ConversionStats? Stats;
}

/// <summary>Runs conversions in the background so the browser can poll progress instead of waiting on one long request.</summary>
public sealed class ConversionJobRunner
{
    private readonly ConcurrentDictionary<string, ConversionJob> _jobs = new();
    private readonly ILegislationConversionService _svc;
    private readonly ILogger<ConversionJobRunner> _log;

    public ConversionJobRunner(ILegislationConversionService svc, ILogger<ConversionJobRunner> log) { _svc = svc; _log = log; }

    public ConversionJob? Get(string id) => _jobs.TryGetValue(id, out var j) ? j : null;

    public ConversionJob Start(byte[] pdf, string sourceName)
    {
        Cleanup();
        var job = new ConversionJob { Id = Guid.NewGuid().ToString("N"), SourceName = sourceName };
        _jobs[job.Id] = job;

        _ = Task.Run(async () =>
        {
            try
            {
                var meta = new LegislationMetadata();
                var progress = new SyncProgress(p => { job.Percent = p.Percent; job.Stage = p.Stage; });
                using var ms = new MemoryStream(pdf);
                var result = await _svc.ConvertAsync(ms, meta, CancellationToken.None, progress);

                job.Stage = "Serialising XML";
                job.Xml = LegislationXmlWriter.Serialize(result.Xml);
                job.FileName = $"{meta.DocumentId}_0_V1.xml";
                job.Warnings = result.Warnings;
                job.Stats = result.Stats;
                job.Percent = 100; job.Stage = "Completed"; job.Status = JobStatus.Done;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Conversion failed for {File}", sourceName);
                job.Error = ex.Message; job.Stage = "Failed"; job.Status = JobStatus.Failed;
            }
        });
        return job;
    }

    private void Cleanup()
    {
        foreach (var kv in _jobs)
            if (DateTime.UtcNow - kv.Value.Created > TimeSpan.FromMinutes(60)) _jobs.TryRemove(kv.Key, out _);
    }

    private sealed class SyncProgress : IProgress<ConversionProgress>
    {
        private readonly Action<ConversionProgress> _a;
        public SyncProgress(Action<ConversionProgress> a) => _a = a;
        public void Report(ConversionProgress value) => _a(value);
    }
}
