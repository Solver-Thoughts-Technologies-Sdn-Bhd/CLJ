namespace XMLAutoTagger.Infrastructure.Services.Legislation.Models;

/// <summary>Progress snapshot reported by the conversion pipeline (0-100 plus a human readable stage).</summary>
public sealed record ConversionProgress(int Percent, string Stage);
