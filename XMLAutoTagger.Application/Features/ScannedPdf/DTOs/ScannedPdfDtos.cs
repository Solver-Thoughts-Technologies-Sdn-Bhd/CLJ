using System.Collections.Generic;
using XMLAutoTagger.Application.Features.ArticleExtractor.DTOs;

namespace XMLAutoTagger.Application.Features.ScannedPdf.DTOs
{
    public static class ScannedPdfTypes
    {
        public const string Auto = "auto";
        public const string OnlyText = "only_text";
        public const string Tables = "tables";
        public const string Forms = "forms";
        public const string Images = "images";
    }

    public class ScannedPdfResultDto
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string RequestedType { get; set; } = ScannedPdfTypes.Auto;
        public string DetectedType { get; set; } = ScannedPdfTypes.OnlyText;
        public string Engine { get; set; } = string.Empty;
        public int PageCount { get; set; }
        public double ElapsedMilliseconds { get; set; }
        public string XmlFileName { get; set; } = string.Empty;
        public string XmlFilePath { get; set; } = string.Empty;
        public string XmlContent { get; set; } = string.Empty;
        public int TotalImagesExtracted { get; set; }
        public int TotalTablesExtracted { get; set; }
        public int TotalFormsExtracted { get; set; }
        public List<ExtractedImageDto> Images { get; set; } = new();
        public List<string> PageSummaries { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
    }
}
