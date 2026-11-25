using System;
using System.Collections.Generic;

namespace XMLAutoTagger.Application.Features.ArticleExtractor.DTOs
{
    public class ArticleExtractionRequestDto
    {
        /// <summary>
        /// "raw_text" | "image_pdf" | "text_with_image"
        /// </summary>
        public string PdfType { get; set; } = "text_with_image";

        /// <summary>
        /// "instant" | "paddle" | "tesseract"
        /// </summary>
        public string ModelType { get; set; } = "instant";
    }

    public class ArticleExtractionResultDto
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string XmlFileName { get; set; } = string.Empty;
        public string XmlFilePath { get; set; } = string.Empty;
        public string XmlContent { get; set; } = string.Empty;
        public int TotalImagesExtracted { get; set; }
        public double ElapsedMilliseconds { get; set; }
        public string Engine { get; set; } = string.Empty;
        public List<string> PageSummaries { get; set; } = new();
        public List<ExtractedImageDto> Images { get; set; } = new();
    }

    public class ExtractedImageDto
    {
        public int Id { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public string DisplayWidth { get; set; } = "650";
    }
}
