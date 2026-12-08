using System;
using System.Collections.Generic;
using System.IO;
using Tesseract;

namespace XMLAutoTagger.Infrastructure.Services.Ocr
{
    public record OcrWordBox(string Text, int X1, int Y1, int X2, int Y2);

    public class OcrPageData
    {
        public int PageNumber { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public List<string> Lines { get; set; } = new();
        public List<OcrWordBox> Words { get; set; } = new();
    }

    public class NativeOcrService
    {
        private readonly string _tessdataPath;

        public NativeOcrService(string? tessdataPath = null)
        {
            if (!string.IsNullOrWhiteSpace(tessdataPath) && Directory.Exists(tessdataPath))
            {
                _tessdataPath = tessdataPath;
            }
            else
            {
                var candidates = new[]
                {
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tessdata"),
                    @"D:\Personal\CLJ\OCR\tessdata",
                    Path.Combine(Directory.GetCurrentDirectory(), "tessdata")
                };

                _tessdataPath = candidates[0];
                foreach (var candidate in candidates)
                {
                    if (Directory.Exists(candidate))
                    {
                        _tessdataPath = candidate;
                        break;
                    }
                }
            }

            if (!Directory.Exists(_tessdataPath))
            {
                Directory.CreateDirectory(_tessdataPath);
            }
        }

        public string TessdataPath => _tessdataPath;

        public string ExtractTextFromBmp(byte[] bmpBytes, string languages = "eng")
        {
            Pix? pix = null;
            string? tempFile = null;

            try
            {
                try
                {
                    pix = Pix.LoadFromMemory(bmpBytes);
                }
                catch
                {
                    var tempDir = @"D:\temp";
                    if (!Directory.Exists(tempDir)) Directory.CreateDirectory(tempDir);
                    tempFile = Path.Combine(tempDir, $"ocr_{Guid.NewGuid():N}.bmp");
                    File.WriteAllBytes(tempFile, bmpBytes);
                    pix = Pix.LoadFromFile(tempFile);
                }

                using var engine = new TesseractEngine(_tessdataPath, languages, EngineMode.Default);
                using var page = engine.Process(pix);
                return page.GetText()?.Trim() ?? string.Empty;
            }
            catch (Exception ex)
            {
                return $"[OCR Error: {ex.Message}]";
            }
            finally
            {
                pix?.Dispose();
                if (!string.IsNullOrEmpty(tempFile) && File.Exists(tempFile))
                {
                    try { File.Delete(tempFile); } catch { }
                }
            }
        }

        public OcrPageData ExtractStructuredFromBmp(byte[] bmpBytes, int pageNumber, int width, int height, string languages = "eng")
        {
            var result = new OcrPageData
            {
                PageNumber = pageNumber,
                Width = width,
                Height = height
            };

            Pix? pix = null;
            string? tempFile = null;

            try
            {
                try
                {
                    pix = Pix.LoadFromMemory(bmpBytes);
                }
                catch
                {
                    var tempDir = @"D:\temp";
                    if (!Directory.Exists(tempDir)) Directory.CreateDirectory(tempDir);
                    tempFile = Path.Combine(tempDir, $"ocr_{Guid.NewGuid():N}.bmp");
                    File.WriteAllBytes(tempFile, bmpBytes);
                    pix = Pix.LoadFromFile(tempFile);
                }

                using var engine = new TesseractEngine(_tessdataPath, languages, EngineMode.Default);
                using var page = engine.Process(pix);

                var fullText = page.GetText()?.Trim() ?? string.Empty;
                foreach (var line in fullText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var trimmed = line.Trim();
                    if (!string.IsNullOrEmpty(trimmed))
                    {
                        result.Lines.Add(trimmed);
                    }
                }

                using var iter = page.GetIterator();
                iter.Begin();
                do
                {
                    var word = iter.GetText(PageIteratorLevel.Word)?.Trim();
                    if (!string.IsNullOrEmpty(word) && iter.TryGetBoundingBox(PageIteratorLevel.Word, out var rect))
                    {
                        result.Words.Add(new OcrWordBox(word, rect.X1, rect.Y1, rect.X2, rect.Y2));
                    }
                }
                while (iter.Next(PageIteratorLevel.Word));

                return result;
            }
            catch
            {
                return result;
            }
            finally
            {
                pix?.Dispose();
                if (!string.IsNullOrEmpty(tempFile) && File.Exists(tempFile))
                {
                    try { File.Delete(tempFile); } catch { }
                }
            }
        }
    }
}
