using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Docnet.Core;
using Docnet.Core.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.ArticleExtractor.DTOs;
using XMLAutoTagger.Infrastructure.Services.Ocr;

namespace XMLAutoTagger.Infrastructure.Services.ArticleExtractor
{
    public class ArticleExtractionService : IArticleExtractionService
    {
        private readonly string _pythonExe;
        private readonly string _scriptPath;
        private readonly string _outputDirectory;
        private readonly NativeOcrService _ocrService;
        private readonly ILogger<ArticleExtractionService> _logger;

        public ArticleExtractionService(
            IConfiguration configuration,
            NativeOcrService ocrService,
            ILogger<ArticleExtractionService> logger)
        {
            _ocrService = ocrService;
            _logger = logger;

            _pythonExe = ResolvePythonExecutable(configuration["OcrSettings:PythonExecutable"]);
            _scriptPath = ResolveScriptPath(configuration["OcrSettings:ScriptPath"]);

            var configuredOutput = configuration["OcrSettings:OutputDirectory"];
            _outputDirectory = !string.IsNullOrWhiteSpace(configuredOutput)
                ? Path.GetFullPath(configuredOutput)
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Output");

            Directory.CreateDirectory(Path.Combine(_outputDirectory, "cases"));
            Directory.CreateDirectory(Path.Combine(_outputDirectory, "casesxml"));
        }

        public async Task<ArticleExtractionResultDto> ExtractArticleAsync(
            Stream pdfStream,
            string originalFileName,
            string pdfType,
            string modelType,
            CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();

            // 1. Map user inputs to execution mode:
            // pdfType: "raw_text", "image_pdf", "text_with_image"
            // modelType: "instant", "paddle", "tesseract"
            string executionMode = "instant";
            if (pdfType.Equals("image_pdf", StringComparison.OrdinalIgnoreCase))
            {
                // Pure scanned image PDF has zero selectable vector text; must use an OCR engine
                if (modelType.Equals("paddle", StringComparison.OrdinalIgnoreCase))
                {
                    executionMode = "fast_paddle";
                }
                else
                {
                    executionMode = "tesseract"; // default to ultra-fast native C++ Tesseract
                }
            }
            else
            {
                if (modelType.Equals("paddle", StringComparison.OrdinalIgnoreCase))
                {
                    executionMode = "fast_paddle";
                }
                else if (modelType.Equals("tesseract", StringComparison.OrdinalIgnoreCase))
                {
                    executionMode = "tesseract";
                }
                else
                {
                    executionMode = "instant";
                }
            }

            // 2. Save uploaded stream to dedicated isolated temp directory
            var tempWorkDir = Path.Combine(@"D:\temp", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempWorkDir);

            var safeBaseName = Path.GetFileNameWithoutExtension(originalFileName);
            var tempPdfPath = Path.Combine(tempWorkDir, originalFileName);

            await using (var fileStream = new FileStream(tempPdfPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await pdfStream.CopyToAsync(fileStream, ct);
            }

            string? tempJsonFile = null;

            try
            {
                // 3. For Tesseract mode, run C# Docnet + Tesseract per page and serialize lines to temp JSON
                if (executionMode.Equals("tesseract", StringComparison.OrdinalIgnoreCase))
                {
                    var docPagesLines = new List<List<string>>();
                    using (var docReader = DocLib.Instance.GetDocReader(tempPdfPath, new PageDimensions(1.5)))
                    {
                        int pageCount = docReader.GetPageCount();
                        for (int i = 0; i < pageCount; i++)
                        {
                            using var pageReader = docReader.GetPageReader(i);
                            int width = pageReader.GetPageWidth();
                            int height = pageReader.GetPageHeight();
                            var bgra = pageReader.GetImage();
                            byte[] bmp = ConvertBgraToBmp(bgra, width, height);

                            var text = _ocrService.ExtractTextFromBmp(bmp, "eng");
                            var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                                            .Select(l => l.Trim())
                                            .Where(l => !string.IsNullOrEmpty(l))
                                            .ToList();
                            docPagesLines.Add(lines);
                        }
                    }

                    tempJsonFile = Path.Combine(tempWorkDir, $"tess_pages_{Guid.NewGuid():N}.json");
                    await File.WriteAllTextAsync(tempJsonFile, JsonSerializer.Serialize(docPagesLines), ct);
                }

                // 4. Invoke python extract_article_xml.py
                var startInfo = new ProcessStartInfo
                {
                    FileName = _pythonExe,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                startInfo.ArgumentList.Add("-u");
                startInfo.ArgumentList.Add(_scriptPath);
                startInfo.ArgumentList.Add(Path.GetFullPath(tempPdfPath));
                startInfo.ArgumentList.Add(_outputDirectory);
                startInfo.ArgumentList.Add("cases");
                startInfo.ArgumentList.Add(executionMode);
                startInfo.ArgumentList.Add(!string.IsNullOrEmpty(tempJsonFile) ? tempJsonFile : "none");
                startInfo.ArgumentList.Add(pdfType);

                using var process = new Process { StartInfo = startInfo };
                process.Start();

                var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
                var stderrTask = process.StandardError.ReadToEndAsync(ct);

                await process.WaitForExitAsync(ct);
                string stdout = await stdoutTask;
                string stderr = await stderrTask;

                sw.Stop();

                if (process.ExitCode != 0)
                {
                    string errorMsg = !string.IsNullOrWhiteSpace(stderr) ? stderr.Trim() : stdout.Trim();
                    _logger.LogError("Article extraction script failed with code {Code}: {Error}", process.ExitCode, errorMsg);
                    return new ArticleExtractionResultDto
                    {
                        Success = false,
                        Message = $"Extraction engine failed: {errorMsg}",
                        ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds
                    };
                }

                // 5. Parse script stdout output
                string xmlPath = string.Empty;
                string engineStr = executionMode;
                int totalImages = 0;
                var pageSummaries = new List<string>();

                foreach (var line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (line.StartsWith("XML: "))
                        xmlPath = line.Substring(5).Trim();
                    else if (line.StartsWith("Engine: "))
                        engineStr = line.Substring(8).Trim();
                    else if (line.StartsWith("Total Images: ") && int.TryParse(line.Substring(14).Trim(), out int count))
                        totalImages = count;
                    else if (line.StartsWith("PageStat: "))
                        pageSummaries.Add(line.Substring(10).Trim());
                }

                if (string.IsNullOrEmpty(xmlPath) || !File.Exists(xmlPath))
                {
                    // Fallback search in casesxml
                    var expectedXml = Path.Combine(_outputDirectory, "casesxml", $"{safeBaseName}.xml");
                    if (File.Exists(expectedXml)) xmlPath = expectedXml;
                }

                string xmlContent = string.Empty;
                if (!string.IsNullOrEmpty(xmlPath) && File.Exists(xmlPath))
                {
                    xmlContent = await File.ReadAllTextAsync(xmlPath, ct);
                }

                // 6. Gather generated image assets for gallery & live preview
                // ONLY for 'text_with_image'. Pure text or scanned PDFs do not retain or present images.
                var imageDtos = new List<ExtractedImageDto>();
                if (pdfType.Equals("text_with_image", StringComparison.OrdinalIgnoreCase))
                {
                    var casesDir = Path.Combine(_outputDirectory, "cases");
                    if (Directory.Exists(casesDir))
                    {
                        var filePattern = $"{safeBaseName}_IMG*.jpg";
                        var matchingImages = Directory.GetFiles(casesDir, filePattern)
                            .OrderBy(f => f)
                            .ToList();

                        int idCounter = 1;
                        foreach (var imgPath in matchingImages)
                        {
                            var fileName = Path.GetFileName(imgPath);
                            imageDtos.Add(new ExtractedImageDto
                            {
                                Id = idCounter++,
                                FileName = fileName,
                                Url = $"/cases/{fileName}",
                                DisplayWidth = "650"
                            });
                        }
                    }
                }

                return new ArticleExtractionResultDto
                {
                    Success = true,
                    Message = "Article extraction completed successfully.",
                    XmlFileName = Path.GetFileName(xmlPath),
                    XmlFilePath = xmlPath,
                    XmlContent = xmlContent,
                    TotalImagesExtracted = pdfType.Equals("text_with_image", StringComparison.OrdinalIgnoreCase)
                        ? (totalImages > 0 ? totalImages : imageDtos.Count)
                        : 0,
                    ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                    Engine = engineStr,
                    PageSummaries = pageSummaries,
                    Images = imageDtos
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                _logger.LogError(ex, "Exception during article extraction");
                return new ArticleExtractionResultDto
                {
                    Success = false,
                    Message = $"Error: {ex.Message}",
                    ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds
                };
            }
            finally
            {
                if (Directory.Exists(tempWorkDir))
                {
                    try { Directory.Delete(tempWorkDir, true); } catch { }
                }

                if (!string.IsNullOrEmpty(tempJsonFile) && File.Exists(tempJsonFile))
                {
                    try { File.Delete(tempJsonFile); } catch { }
                }
            }
        }

        private static byte[] ConvertBgraToBmp(byte[] bgraData, int width, int height)
        {
            int bytesPerPixel = 4;
            int rowSize = width * bytesPerPixel;
            int imageSize = rowSize * height;
            int fileHeaderSize = 14;
            int infoHeaderSize = 40;
            int totalFileSize = fileHeaderSize + infoHeaderSize + imageSize;

            byte[] bmp = new byte[totalFileSize];

            bmp[0] = 0x42; // 'B'
            bmp[1] = 0x4D; // 'M'
            BitConverter.GetBytes(totalFileSize).CopyTo(bmp, 2);
            BitConverter.GetBytes(0).CopyTo(bmp, 6);
            BitConverter.GetBytes(fileHeaderSize + infoHeaderSize).CopyTo(bmp, 10);

            BitConverter.GetBytes(infoHeaderSize).CopyTo(bmp, 14);
            BitConverter.GetBytes(width).CopyTo(bmp, 18);
            BitConverter.GetBytes(-height).CopyTo(bmp, 22); // Top-down
            BitConverter.GetBytes((short)1).CopyTo(bmp, 26);
            BitConverter.GetBytes((short)32).CopyTo(bmp, 28);
            BitConverter.GetBytes(0).CopyTo(bmp, 30);
            BitConverter.GetBytes(imageSize).CopyTo(bmp, 34);
            BitConverter.GetBytes(2835).CopyTo(bmp, 38);
            BitConverter.GetBytes(2835).CopyTo(bmp, 42);

            Buffer.BlockCopy(bgraData, 0, bmp, fileHeaderSize + infoHeaderSize, bgraData.Length);
            return bmp;
        }

        private static string ResolvePythonExecutable(string? configured)
        {
            if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
                return configured;

            var candidates = new[]
            {
                @"D:\Personal\CLJ\OCR\.venv\Scripts\python.exe",
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".venv", "Scripts", "python.exe"),
                "python"
            };

            foreach (var cand in candidates)
            {
                if (cand == "python" || File.Exists(cand)) return cand;
            }

            return "python";
        }

        private static string ResolveScriptPath(string? configured)
        {
            if (!string.IsNullOrWhiteSpace(configured))
            {
                if (Path.IsPathRooted(configured) && File.Exists(configured))
                    return configured;

                var relativeInCwd = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), configured));
                if (File.Exists(relativeInCwd))
                    return relativeInCwd;

                var relativeInBase = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, configured));
                if (File.Exists(relativeInBase))
                    return relativeInBase;
            }

            var candidates = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "Scripts", "extract_article_xml.py"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "extract_article_xml.py"),
                Path.Combine(Directory.GetCurrentDirectory(), "extract_article_xml.py"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "extract_article_xml.py")
            };

            foreach (var cand in candidates)
            {
                if (File.Exists(cand)) return cand;
            }

            return candidates[0];
        }
    }
}
