using System.Collections.Generic;
using XMLAutoTagger.Application.Features.ArticleExtractor.DTOs;

namespace XMLAutoTagger.Application.Features.ScannedPdf.DTOs
{
    public static class ScannedPdfTypes
    {
        public const string Auto = "auto";
        public const string PrincipalAct = "principal_act";
        public const string PuA = "pu_a";
        public const string PuB = "pu_b";
        public const string OnlyText = "only_text";
        public const string Tables = "tables";
        public const string Forms = "forms";
        public const string Images = "images";
    }

    public class ParserCheckDto
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Status { get; set; } = "pending"; // "pending" | "checking" | "matched" | "rejected"
        public bool Matched { get; set; }
        public string Detail { get; set; } = string.Empty;
    }

    public class ScannedPdfProgressDto
    {
        public string JobId { get; set; } = string.Empty;
        public int Percent { get; set; }
        public int ActiveStep { get; set; } = 1;
        public string Title { get; set; } = "Processing Document...";
        public string Subtitle { get; set; } = "Initializing...";
        public List<ParserCheckDto> ParserChecks { get; set; } = new();
        public bool Completed { get; set; }
        public bool Failed { get; set; }
        public string? ErrorMessage { get; set; }
        public ScannedPdfResultDto? Result { get; set; }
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
        public List<ParserCheckDto> ParserChecks { get; set; } = new();
    }
}
