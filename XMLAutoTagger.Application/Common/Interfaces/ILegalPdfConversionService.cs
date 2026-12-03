using System.Collections.Generic;
using System.Threading;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;

namespace XMLAutoTagger.Application.Common.Interfaces
{
    public interface ILegalPdfConversionService
    {
        LegalConversionWithStateDto Convert(
            byte[] pdfBytes,
            string documentId,
            string language = LegalDocumentLanguages.Auto,
            CancellationToken ct = default);

        LegalConversionWithStateDto ConfirmClassification(
            string serializedState,
            string courtId,
            string trialType,
            string publicationType);

        IReadOnlyList<CourtOptionDto> GetSupportedCourts();
    }
}
