using System.IO;
using System.Threading;
using System.Threading.Tasks;
using XMLAutoTagger.Application.Features.ArticleExtractor.DTOs;

namespace XMLAutoTagger.Application.Common.Interfaces
{
    public interface IArticleExtractionService
    {
        Task<ArticleExtractionResultDto> ExtractArticleAsync(
            Stream pdfStream,
            string originalFileName,
            string pdfType,
            string modelType,
            CancellationToken ct = default);
    }
}
