using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf;

/// <summary>Transport-independent handler for an existing RabbitMQ consumer. It does not own
/// ack/nack, retry, persistence or queue declarations; those belong to the host consumer.</summary>
public sealed class WorkerConversionHandler(PdfConversionService converter)
{
 public ConversionResult Handle(byte[] pdf,string documentId,CancellationToken cancellationToken=default)
  => converter.Convert(pdf,documentId,DocumentLanguages.Auto,cancellationToken);
}
