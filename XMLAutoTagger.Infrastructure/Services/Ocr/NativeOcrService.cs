using System;
using System.IO;
using Tesseract;

namespace XMLAutoTagger.Infrastructure.Services.Ocr
{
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
    }
}
