using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Services;

public interface ILegislationConversionService
{
    Task<ConversionResult> ConvertAsync(Stream pdf, LegislationMetadata meta, CancellationToken ct = default, IProgress<ConversionProgress>? progress = null);
}
