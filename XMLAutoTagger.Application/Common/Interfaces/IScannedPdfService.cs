using System.IO;
using System.Threading;
using System.Threading.Tasks;
using XMLAutoTagger.Application.Features.ScannedPdf.DTOs;

namespace XMLAutoTagger.Application.Common.Interfaces
{
    public interface IScannedPdfService
    {
        Task<ScannedPdfResultDto> ProcessAsync(
            Stream pdfStream,
            string originalFileName,
            string scanType = ScannedPdfTypes.Auto,
            string modelType = "tesseract",
            string language = "auto",
            bool dualColumn = false,
            CancellationToken ct = default,
            IProgress<ScannedPdfProgressDto>? progress = null);
    }
}
