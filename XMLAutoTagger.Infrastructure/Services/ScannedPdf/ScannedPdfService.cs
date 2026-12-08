using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Docnet.Core;
using Docnet.Core.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using UglyToad.PdfPig;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.ArticleExtractor.DTOs;
using XMLAutoTagger.Application.Features.ScannedPdf.DTOs;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;
using XMLAutoTagger.Infrastructure.Services.Ocr;

namespace XMLAutoTagger.Infrastructure.Services.ScannedPdf
{
    public class ScannedPdfService : IScannedPdfService
    {
        private readonly string _pythonExe;
        private readonly string _scriptPath;
        private readonly string _outputDirectory;
        private readonly NativeOcrService _ocrService;
        private readonly IArticleExtractionService _articleService;
        private readonly IPdfTaggingService _pdfTaggingService;
        private readonly DocumentParserFactory _parsers;
        private readonly ILogger<ScannedPdfService> _logger;

        public ScannedPdfService(
            IConfiguration configuration,
            NativeOcrService ocrService,
            IArticleExtractionService articleService,
            IPdfTaggingService pdfTaggingService,
            DocumentParserFactory parsers,
            ILogger<ScannedPdfService> logger)
        {
            _ocrService = ocrService;
            _articleService = articleService;
            _pdfTaggingService = pdfTaggingService;
            _parsers = parsers;
            _logger = logger;

            _pythonExe = ResolvePythonExecutable(configuration["OcrSettings:PythonExecutable"]);
            _scriptPath = ResolveScriptPath();

            var configuredOutput = configuration["OcrSettings:OutputDirectory"];
            _outputDirectory = !string.IsNullOrWhiteSpace(configuredOutput)
                ? Path.GetFullPath(configuredOutput)
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Output");

            Directory.CreateDirectory(Path.Combine(_outputDirectory, "cases"));
            Directory.CreateDirectory(Path.Combine(_outputDirectory, "casesxml"));
        }

        public async Task<ScannedPdfResultDto> ProcessAsync(
            Stream pdfStream,
            string originalFileName,
            string scanType = ScannedPdfTypes.Auto,
            string modelType = "tesseract",
            string language = "auto",
            bool dualColumn = false,
            CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();

            // Instant digital stream path: reuses PU(A)/PU(B) GazetteTagging, GeometricTableExtractor, and ArticleExtractionService
            if (modelType.Equals("instant", StringComparison.OrdinalIgnoreCase))
            {
                return await ProcessInstantAsync(pdfStream, originalFileName, scanType, language, sw, ct);
            }

            // Fast reuse path: explicit Only Text (without dual-column) when explicitly English
            bool isExplicitEn = !string.IsNullOrWhiteSpace(language) && language.Equals("en", StringComparison.OrdinalIgnoreCase);
            if (scanType.Equals(ScannedPdfTypes.OnlyText, StringComparison.OrdinalIgnoreCase) && !dualColumn && isExplicitEn)
            {
                var articleRes = await _articleService.ExtractArticleAsync(
                    pdfStream,
                    originalFileName,
                    "image_pdf",
                    modelType.Equals("paddle", StringComparison.OrdinalIgnoreCase) ? "paddle" : "tesseract",
                    ct);

                sw.Stop();
                return new ScannedPdfResultDto
                {
                    Success = articleRes.Success,
                    Message = articleRes.Message,
                    RequestedType = scanType,
                    DetectedType = ScannedPdfTypes.OnlyText,
                    Engine = articleRes.Engine,
                    PageCount = articleRes.PageSummaries.Count,
                    ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                    XmlFileName = articleRes.XmlFileName,
                    XmlFilePath = articleRes.XmlFilePath,
                    XmlContent = articleRes.XmlContent,
                    TotalImagesExtracted = 0,
                    PageSummaries = articleRes.PageSummaries
                };
            }

            var tempWorkDir = Path.Combine(@"D:\temp", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempWorkDir);
            var tempPdfPath = Path.Combine(tempWorkDir, originalFileName);

            await using (var fs = new FileStream(tempPdfPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await pdfStream.CopyToAsync(fs, ct);
            }

            string? tempOcrJson = null;
            string mode = modelType.Equals("paddle", StringComparison.OrdinalIgnoreCase) ? "paddle" : "tesseract";
            string effectiveLanguage = string.IsNullOrWhiteSpace(language) ? "auto" : language;

            try
            {
                if (mode == "tesseract")
                {
                    bool isAutoLang = effectiveLanguage.Equals("auto", StringComparison.OrdinalIgnoreCase);
                    string tessLang = isAutoLang ? "eng+msa+ara+chi_sim" : ResolveTesseractLanguages(effectiveLanguage);
                    var pagesData = new List<OcrPageData>();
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

                            var pageData = _ocrService.ExtractStructuredFromBmp(bmp, i + 1, width, height, tessLang);
                            pagesData.Add(pageData);

                            if (i == 0 && isAutoLang)
                            {
                                effectiveLanguage = DetectLanguageFromText(string.Join("\n", pageData.Lines));
                                tessLang = ResolveTesseractLanguages(effectiveLanguage);
                            }
                        }
                    }

                    tempOcrJson = Path.Combine(tempWorkDir, $"scan_tess_{Guid.NewGuid():N}.json");
                    await File.WriteAllTextAsync(tempOcrJson, JsonSerializer.Serialize(pagesData), ct);
                }
                else if (mode == "paddle" && effectiveLanguage.Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    // Quick Page-1 probe with Tesseract to route PaddleOCR to ar / ch / en automatically
                    using var docReader = DocLib.Instance.GetDocReader(tempPdfPath, new PageDimensions(1.2));
                    if (docReader.GetPageCount() > 0)
                    {
                        using var pageReader = docReader.GetPageReader(0);
                        byte[] bmp = ConvertBgraToBmp(pageReader.GetImage(), pageReader.GetPageWidth(), pageReader.GetPageHeight());
                        var probe = _ocrService.ExtractStructuredFromBmp(bmp, 1, pageReader.GetPageWidth(), pageReader.GetPageHeight(), "eng+msa+ara+chi_sim");
                        effectiveLanguage = DetectLanguageFromText(string.Join("\n", probe.Lines));
                    }
                    else
                    {
                        effectiveLanguage = "en";
                    }
                }

                var startInfo = new ProcessStartInfo
                {
                    FileName = _pythonExe,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    CreateNoWindow = true
                };

                startInfo.ArgumentList.Add("-u");
                startInfo.ArgumentList.Add(_scriptPath);
                startInfo.ArgumentList.Add(Path.GetFullPath(tempPdfPath));
                startInfo.ArgumentList.Add(_outputDirectory);
                startInfo.ArgumentList.Add(scanType);
                startInfo.ArgumentList.Add(mode);
                startInfo.ArgumentList.Add(dualColumn ? "true" : "false");
                startInfo.ArgumentList.Add(tempOcrJson ?? "none");
                startInfo.ArgumentList.Add(effectiveLanguage);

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
                    string rawErr = !string.IsNullOrWhiteSpace(stderr) ? stderr.Trim() : stdout.Trim();
                    string err = Regex.Replace(rawErr, @"\x1B\[[0-9;]*[A-Za-z]", "").Trim();
                    _logger.LogError("scanned_pdf_processor.py failed ({Code}): {Err}", process.ExitCode, err);
                    return new ScannedPdfResultDto
                    {
                        Success = false,
                        Message = $"Scanned PDF processor failed: {err}",
                        ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds
                    };
                }

                using var doc = JsonDocument.Parse(stdout.Trim());
                var root = doc.RootElement;

                var detectedType = root.GetProperty("detectedType").GetString() ?? scanType;
                var xmlContent = root.GetProperty("xmlContent").GetString() ?? string.Empty;
                var xmlFileName = root.GetProperty("xmlFileName").GetString() ?? string.Empty;
                var xmlFilePath = root.GetProperty("xmlFilePath").GetString() ?? string.Empty;
                var engine = root.GetProperty("engine").GetString() ?? mode;
                var pageCountRes = root.GetProperty("pageCount").GetInt32();
                var totalImages = root.GetProperty("totalImagesExtracted").GetInt32();
                var totalTables = root.GetProperty("totalTablesExtracted").GetInt32();
                var totalForms = root.GetProperty("totalFormsExtracted").GetInt32();

                var images = new List<ExtractedImageDto>();
                if (root.TryGetProperty("images", out var imgsElem))
                {
                    foreach (var el in imgsElem.EnumerateArray())
                    {
                        images.Add(new ExtractedImageDto
                        {
                            Id = el.GetProperty("id").GetInt32(),
                            FileName = el.GetProperty("fileName").GetString() ?? "",
                            Url = el.GetProperty("url").GetString() ?? "",
                            DisplayWidth = el.GetProperty("displayWidth").GetString() ?? "650"
                        });
                    }
                }

                var pageStats = new List<string>();
                if (root.TryGetProperty("pageStats", out var statsElem))
                {
                    foreach (var s in statsElem.EnumerateArray())
                    {
                        if (s.GetString() is string str) pageStats.Add(str);
                    }
                }

                var warnings = new List<string>();

                // Reuse PuaParser / PubParser when Tables mode detects a PU(A) or PU(B) gazette document
                if (detectedType.Equals(ScannedPdfTypes.Tables, StringComparison.OrdinalIgnoreCase) &&
                    root.TryGetProperty("pageLines", out var pageLinesElem))
                {
                    var pdfLines = new List<PdfLineStructure>();
                    int pIdx = 1;
                    foreach (var pageArr in pageLinesElem.EnumerateArray())
                    {
                        foreach (var lineEl in pageArr.EnumerateArray())
                        {
                            var txt = lineEl.GetString()?.Trim();
                            if (!string.IsNullOrEmpty(txt))
                            {
                                pdfLines.Add(new PdfLineStructure
                                {
                                    PageNumber = pIdx,
                                    Text = txt,
                                    AverageFontSize = 10
                                });
                            }
                        }
                        pIdx++;
                    }

                    var joined = string.Join("\n", pdfLines.Select(l => l.Text));
                    DocumentKind? targetKind = null;
                    if (Regex.IsMatch(joined, @"P\.?\s*U\.?\s*\(A\)", RegexOptions.IgnoreCase))
                        targetKind = DocumentKind.PuA;
                    else if (Regex.IsMatch(joined, @"P\.?\s*U\.?\s*\(B\)", RegexOptions.IgnoreCase))
                        targetKind = DocumentKind.PuB;

                    if (targetKind.HasValue)
                    {
                        var parser = _parsers.Get(targetKind.Value);
                        var docLang = string.Equals(language, "ms", StringComparison.OrdinalIgnoreCase)
                            ? DocLanguage.Malay
                            : DocLanguage.English;

                        var validation = parser.Validate(pdfLines, docLang);
                        warnings.AddRange(validation.Warnings);

                        if (validation.IsValid)
                        {
                            var tagRes = new PdfTaggingResult { Kind = targetKind.Value };
                            parser.Parse(pdfLines, tagRes, docLang);

                            if (tagRes.Documents.Count > 0)
                            {
                                var docXml = tagRes.Documents[0].Xml;
                                // Inject extracted scanned tables into <SCHEDULE> if present
                                if (root.TryGetProperty("tablesByPage", out var tbp))
                                {
                                    var allTablesHtml = new List<string>();
                                    foreach (var prop in tbp.EnumerateObject())
                                    {
                                        foreach (var tbl in prop.Value.EnumerateArray())
                                        {
                                            if (tbl.GetString() is string tStr) allTablesHtml.Add(tStr);
                                        }
                                    }

                                    if (allTablesHtml.Count > 0 && docXml.Contains("</SCHEDULE>"))
                                    {
                                        var combinedTables = string.Join("\n", allTablesHtml);
                                        docXml = docXml.Replace("</SCHEDULE>", $"{combinedTables}\n</SCHEDULE>");
                                    }
                                }

                                xmlContent = docXml;
                                xmlFileName = tagRes.Documents[0].FileName;
                                warnings.Add($"Matched {targetKind.Value} gazette structure via GazetteTagging parser.");
                            }
                        }
                        else
                        {
                            warnings.Add($"PU(A)/PU(B) header detected but full gazette validation skipped ({string.Join("; ", validation.Errors)}); returning scanned table XML.");
                        }
                    }
                }

                return new ScannedPdfResultDto
                {
                    Success = true,
                    Message = "Scanned PDF processed successfully.",
                    RequestedType = scanType,
                    DetectedType = detectedType,
                    Engine = engine,
                    PageCount = pageCountRes,
                    ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                    XmlFileName = xmlFileName,
                    XmlFilePath = xmlFilePath,
                    XmlContent = xmlContent,
                    TotalImagesExtracted = totalImages,
                    TotalTablesExtracted = totalTables,
                    TotalFormsExtracted = totalForms,
                    Images = images,
                    PageSummaries = pageStats,
                    Warnings = warnings
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                _logger.LogError(ex, "Exception during Scanned PDF processing");
                return new ScannedPdfResultDto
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
            }
        }

        private async Task<ScannedPdfResultDto> ProcessInstantAsync(
            Stream pdfStream,
            string originalFileName,
            string scanType,
            string language,
            Stopwatch sw,
            CancellationToken ct)
        {
            using var ms = new MemoryStream();
            await pdfStream.CopyToAsync(ms, ct);
            ms.Position = 0;

            int pageCount;
            int totalLetters = 0;
            bool hasImages = false;
            var sampleTextSb = new StringBuilder();
            TableExtractionResult tableResult;

            using (var pdf = PdfDocument.Open(ms, new ParsingOptions { ClipPaths = true }))
            {
                pageCount = pdf.NumberOfPages;
                foreach (var page in pdf.GetPages())
                {
                    totalLetters += page.Letters.Count;
                    if (page.Number <= 3)
                    {
                        sampleTextSb.AppendLine(page.Text);
                    }
                    if (!hasImages && page.GetImages().Any())
                    {
                        hasImages = true;
                    }
                }
                tableResult = new GeometricTableExtractor().Extract(pdf, ct);
            }

            if (totalLetters < 30)
            {
                sw.Stop();
                return new ScannedPdfResultDto
                {
                    Success = false,
                    RequestedType = scanType,
                    Engine = "Instant Digital Stream (PdfPig)",
                    PageCount = pageCount,
                    ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                    Message = "No selectable digital text was found in this PDF (it appears to be a pure scanned image). Please select Tesseract OCR or Paddle OCR."
                };
            }

            string sampleText = sampleTextSb.ToString();
            bool isPuA = Regex.IsMatch(sampleText, @"P\.?\s*U\.?\s*\(A\)", RegexOptions.IgnoreCase);
            bool isPuB = !isPuA && Regex.IsMatch(sampleText, @"P\.?\s*U\.?\s*\(B\)", RegexOptions.IgnoreCase);
            bool looksLikeForm = Regex.IsMatch(sampleText, @"\b(BORANG|FORM)\b", RegexOptions.IgnoreCase) &&
                                 (Regex.IsMatch(sampleText, @"_{3,}|:\s") || Regex.IsMatch(sampleText, @"\[[ xX]?\]|☐"));

            string detectedType = scanType.ToLowerInvariant();
            if (detectedType == ScannedPdfTypes.Auto)
            {
                if (isPuA || isPuB || tableResult.Tables.Count > 0)
                    detectedType = ScannedPdfTypes.Tables;
                else if (looksLikeForm)
                    detectedType = ScannedPdfTypes.Forms;
                else if (hasImages)
                    detectedType = ScannedPdfTypes.Images;
                else
                    detectedType = ScannedPdfTypes.OnlyText;
            }

            var warnings = new List<string>(tableResult.Warnings);
            var pageSummaries = new List<string>();

            if (detectedType == ScannedPdfTypes.Tables)
            {
                DocumentKind? targetKind = isPuA ? DocumentKind.PuA : (isPuB ? DocumentKind.PuB : null);
                if (targetKind.HasValue)
                {
                    ms.Position = 0;
                    string resolvedInstantLang = string.IsNullOrWhiteSpace(language) || language.Equals("auto", StringComparison.OrdinalIgnoreCase)
                        ? DetectLanguageFromText(sampleText)
                        : language;
                    var docLang = string.Equals(resolvedInstantLang, "ms", StringComparison.OrdinalIgnoreCase)
                        ? DocLanguage.Malay
                        : DocLanguage.English;

                    var tagRes = _pdfTaggingService.GenerateTaggedXml(ms, targetKind.Value, docLang);
                    warnings.AddRange(tagRes.ValidationWarnings);

                    if (tagRes.Documents.Count > 0)
                    {
                        var docXml = tagRes.Documents[0].Xml;
                        if (tableResult.Tables.Count > 0)
                        {
                            var tablesXml = TableXmlExporter.Export(tableResult.Tables);
                            if (docXml.Contains("</SCHEDULE>"))
                            {
                                docXml = docXml.Replace("</SCHEDULE>", $"{tablesXml}\n</SCHEDULE>");
                            }
                            else
                            {
                                var lastClose = docXml.LastIndexOf("</", StringComparison.Ordinal);
                                if (lastClose > 0)
                                    docXml = docXml.Insert(lastClose, $"{tablesXml}\n");
                            }
                        }

                        var xmlFileName = tagRes.Documents[0].FileName;
                        var xmlOutPath = Path.Combine(_outputDirectory, "casesxml", xmlFileName);
                        await File.WriteAllTextAsync(xmlOutPath, docXml, ct);

                        sw.Stop();
                        warnings.Add($"Matched {targetKind.Value} gazette structure via Instant PdfTagging + GeometricTableExtractor.");
                        return new ScannedPdfResultDto
                        {
                            Success = true,
                            Message = $"Instant digital extraction completed ({targetKind.Value}).",
                            RequestedType = scanType,
                            DetectedType = ScannedPdfTypes.Tables,
                            Engine = $"Instant Digital Stream ({targetKind.Value} Parser)",
                            PageCount = pageCount,
                            ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                            XmlFileName = xmlFileName,
                            XmlFilePath = xmlOutPath,
                            XmlContent = docXml,
                            TotalTablesExtracted = tableResult.Tables.Count,
                            PageSummaries = new List<string> { $"{pageCount} digital pages parsed via {targetKind.Value}; {tableResult.Tables.Count} geometric tables extracted." },
                            Warnings = warnings
                        };
                    }
                    else
                    {
                        warnings.AddRange(tagRes.ValidationErrors);
                    }
                }

                // Generic digital tables fallback (non-PU(A)/PU(B) or validation failed)
                if (tableResult.Tables.Count > 0)
                {
                    var tablesXml = TableXmlExporter.Export(tableResult.Tables);
                    var baseName = Path.GetFileNameWithoutExtension(originalFileName);
                    var rootTag = Regex.Replace(baseName, @"[^A-Za-z0-9_]", "_");
                    if (string.IsNullOrEmpty(rootTag) || char.IsDigit(rootTag[0])) rootTag = $"doc_{rootTag}";

                    var xmlContent = $"<{rootTag}>\n  <TYPE>DIGITAL_TABLES</TYPE>\n{tablesXml}\n</{rootTag}>";
                    var xmlFileName = $"{baseName}_tables.xml";
                    var xmlOutPath = Path.Combine(_outputDirectory, "casesxml", xmlFileName);
                    await File.WriteAllTextAsync(xmlOutPath, xmlContent, ct);

                    sw.Stop();
                    return new ScannedPdfResultDto
                    {
                        Success = true,
                        Message = "Instant digital tables extracted successfully.",
                        RequestedType = scanType,
                        DetectedType = ScannedPdfTypes.Tables,
                        Engine = "Instant Digital Stream (GeometricTableExtractor)",
                        PageCount = pageCount,
                        ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                        XmlFileName = xmlFileName,
                        XmlFilePath = xmlOutPath,
                        XmlContent = xmlContent,
                        TotalTablesExtracted = tableResult.Tables.Count,
                        PageSummaries = new List<string> { $"{pageCount} digital pages; {tableResult.Tables.Count} geometric tables extracted." },
                        Warnings = warnings
                    };
                }
            }

            // Digital Only Text / Images / Forms -> reuse ArticleExtractionService in instant mode
            ms.Position = 0;
            string articlePdfType = detectedType == ScannedPdfTypes.Images ? "text_with_image" : "raw_text";
            var articleRes = await _articleService.ExtractArticleAsync(ms, originalFileName, articlePdfType, "instant", ct);

            sw.Stop();
            return new ScannedPdfResultDto
            {
                Success = articleRes.Success,
                Message = articleRes.Message,
                RequestedType = scanType,
                DetectedType = detectedType,
                Engine = "Instant Digital Stream (PdfPig + ArticleExtractor)",
                PageCount = pageCount,
                ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                XmlFileName = articleRes.XmlFileName,
                XmlFilePath = articleRes.XmlFilePath,
                XmlContent = articleRes.XmlContent,
                TotalImagesExtracted = articleRes.TotalImagesExtracted,
                Images = articleRes.Images,
                PageSummaries = articleRes.PageSummaries,
                Warnings = warnings
            };
        }

        private static string DetectLanguageFromText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "en";
            bool hasArabic = Regex.IsMatch(text, @"[\u0600-\u06FF\u0750-\u077F\uFB50-\uFDFF\uFE70-\uFEFF]");
            bool hasChinese = Regex.IsMatch(text, @"[\u4E00-\u9FFF\u3400-\u4DBF]");
            if (hasArabic && hasChinese) return "multi";
            if (hasArabic) return "ar";
            if (hasChinese) return "zh";
            bool hasMalay = Regex.IsMatch(text, @"\b(jadual|akta|peraturan|seksyen|perintah|enakmen|warta|yang|dan|dengan|kepada|adalah|bagi)\b", RegexOptions.IgnoreCase);
            return hasMalay ? "ms" : "en";
        }

        private static string ResolveTesseractLanguages(string? language) => (language ?? "en").ToLowerInvariant() switch
        {
            "ar" => "ara+eng",
            "zh" or "ch" => "chi_sim+chi_tra+eng",
            "ms" => "msa+eng",
            "multi" => "eng+msa+ara+chi_sim",
            _ => "eng"
        };

        private static byte[] ConvertBgraToBmp(byte[] bgraData, int width, int height)
        {
            int rowSize = width * 4;
            int imageSize = rowSize * height;
            int totalFileSize = 14 + 40 + imageSize;
            byte[] bmp = new byte[totalFileSize];

            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            BitConverter.GetBytes(totalFileSize).CopyTo(bmp, 2);
            BitConverter.GetBytes(54).CopyTo(bmp, 10);
            BitConverter.GetBytes(40).CopyTo(bmp, 14);
            BitConverter.GetBytes(width).CopyTo(bmp, 18);
            BitConverter.GetBytes(-height).CopyTo(bmp, 22);
            BitConverter.GetBytes((short)1).CopyTo(bmp, 26);
            BitConverter.GetBytes((short)32).CopyTo(bmp, 28);
            BitConverter.GetBytes(imageSize).CopyTo(bmp, 34);
            BitConverter.GetBytes(2835).CopyTo(bmp, 38);
            BitConverter.GetBytes(2835).CopyTo(bmp, 42);
            Buffer.BlockCopy(bgraData, 0, bmp, 54, bgraData.Length);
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

            return candidates.FirstOrDefault(c => c == "python" || File.Exists(c)) ?? "python";
        }

        private static string ResolveScriptPath()
        {
            var candidates = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "Scripts", "scanned_pdf_processor.py"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "scanned_pdf_processor.py")
            };

            return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
        }
    }
}
