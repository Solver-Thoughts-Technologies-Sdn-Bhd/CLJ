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
            CancellationToken ct = default,
            IProgress<ScannedPdfProgressDto>? progress = null)
        {
            var sw = Stopwatch.StartNew();
            ReportProgress(progress, 5, 1, "Validating PDF structure and initializing pipeline...");

            // Instant digital stream path: reuses PU(A)/PU(B) GazetteTagging, GeometricTableExtractor, and ArticleExtractionService
            if (modelType.Equals("instant", StringComparison.OrdinalIgnoreCase))
            {
                return await ProcessInstantAsync(pdfStream, originalFileName, scanType, language, sw, ct, progress);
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
                ReportProgress(progress, 25, 2, mode == "paddle" ? "Probing language & running PaddleOCR..." : "Probing language & running Tesseract Native C++ OCR...");
                if (mode == "tesseract")
                {
                    bool isAutoLang = effectiveLanguage.Equals("auto", StringComparison.OrdinalIgnoreCase);
                    string tessLang = isAutoLang ? "eng+msa+ara+chi_sim+chi_tra" : ResolveTesseractLanguages(effectiveLanguage);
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

                            OcrPageData pageData;
                            if (dualColumn && width > 40)
                            {
                                pageData = ExtractDualColumnFromBgra(bgra, i + 1, width, height, tessLang);
                            }
                            else
                            {
                                byte[] bmp = ConvertBgraToBmp(bgra, width, height);
                                pageData = _ocrService.ExtractStructuredFromBmp(bmp, i + 1, width, height, tessLang);
                            }
                            pagesData.Add(pageData);
                        }
                    }

                    if (isAutoLang)
                    {
                        effectiveLanguage = DetectLanguageFromText(string.Join("\n", pagesData.SelectMany(p => p.Lines)));
                    }

                    tempOcrJson = Path.Combine(tempWorkDir, $"scan_tess_{Guid.NewGuid():N}.json");
                    await File.WriteAllTextAsync(tempOcrJson, JsonSerializer.Serialize(pagesData), ct);
                }
                else if (mode == "paddle" && effectiveLanguage.Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    // Probe up to first 3 pages with Tesseract to route PaddleOCR to ar / ch / multi / ms / en automatically
                    using var docReader = DocLib.Instance.GetDocReader(tempPdfPath, new PageDimensions(1.2));
                    int probePages = Math.Min(3, docReader.GetPageCount());
                    if (probePages > 0)
                    {
                        var probeTexts = new List<string>();
                        for (int i = 0; i < probePages; i++)
                        {
                            using var pageReader = docReader.GetPageReader(i);
                            byte[] bmp = ConvertBgraToBmp(pageReader.GetImage(), pageReader.GetPageWidth(), pageReader.GetPageHeight());
                            var probe = _ocrService.ExtractStructuredFromBmp(bmp, i + 1, pageReader.GetPageWidth(), pageReader.GetPageHeight(), "eng+msa+ara+chi_sim+chi_tra");
                            probeTexts.AddRange(probe.Lines);
                        }
                        effectiveLanguage = DetectLanguageFromText(string.Join("\n", probeTexts));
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
                startInfo.ArgumentList.Add(dualColumn ? "true" : "auto");
                startInfo.ArgumentList.Add(tempOcrJson ?? "none");
                startInfo.ArgumentList.Add(effectiveLanguage);

                ReportProgress(progress, 60, 3, "Running Auto-Identify parser checks & layout analysis...");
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
                var parserChecks = new List<ParserCheckDto>();
                if (root.TryGetProperty("parserChecks", out var checksElem))
                {
                    foreach (var c in checksElem.EnumerateArray())
                    {
                        bool matched = c.GetProperty("matched").GetBoolean();
                        parserChecks.Add(new ParserCheckDto
                        {
                            Code = c.GetProperty("code").GetString() ?? "",
                            Name = c.GetProperty("name").GetString() ?? "",
                            Status = matched ? "matched" : "rejected",
                            Matched = matched,
                            Detail = c.GetProperty("detail").GetString() ?? ""
                        });
                    }
                }
                ReportProgress(progress, 85, 4, "Compiling UTF-8 XML & packaging output...", parserChecks);

                // Reuse PuaParser / PubParser when PU(A), PU(B), or Tables mode detects a gazette document
                if ((detectedType.Equals(ScannedPdfTypes.Tables, StringComparison.OrdinalIgnoreCase)
                     || detectedType.Equals(ScannedPdfTypes.PuA, StringComparison.OrdinalIgnoreCase)
                     || detectedType.Equals(ScannedPdfTypes.PuB, StringComparison.OrdinalIgnoreCase)) &&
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
                    Warnings = warnings,
                    ParserChecks = parserChecks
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
            CancellationToken ct,
            IProgress<ScannedPdfProgressDto>? progress = null)
        {
            ReportProgress(progress, 12, 1, "Reading digital PDF stream...");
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
                ReportProgress(progress, 28, 2, $"Inspecting {pageCount} pages & detecting language...");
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
                ReportProgress(progress, 42, 2, $"Extracting vector tables across {pageCount} pages...");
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
            bool isAct = Regex.IsMatch(sampleText, @"\b(LAWS\s+OF\s+MALAYSIA|UNDANG-UNDANG\s+MALAYSIA|ARRANGEMENT\s+OF\s+SECTIONS)\b", RegexOptions.IgnoreCase);
            bool isPuA = !isAct && Regex.IsMatch(sampleText, @"P\.?\s*U\.?\s*\(A\)", RegexOptions.IgnoreCase);
            bool isPuB = !isAct && !isPuA && Regex.IsMatch(sampleText, @"P\.?\s*U\.?\s*\(B\)", RegexOptions.IgnoreCase);
            bool looksLikeForm = Regex.IsMatch(sampleText, @"\b(BORANG|FORM|No\.\s*\d+)\b", RegexOptions.IgnoreCase) &&
                                 (Regex.IsMatch(sampleText, @"_{3,}|\.{4,}|:\s") || Regex.IsMatch(sampleText, @"\[[ xX]?\]|☐"));

            var parserChecks = new List<ParserCheckDto>();
            string detectedType = scanType.ToLowerInvariant();
            if (detectedType == ScannedPdfTypes.Auto)
            {
                parserChecks.Add(new ParserCheckDto
                {
                    Code = ScannedPdfTypes.PrincipalAct,
                    Name = "1. Principal Act",
                    Status = isAct ? "matched" : "rejected",
                    Matched = isAct,
                    Detail = isAct ? "Matched Laws of Malaysia / Arrangement of Sections" : "No Principal Act cover found"
                });
                ReportProgress(progress, 52, 3, "Checked Principal Act...", parserChecks);
                if (isAct)
                {
                    detectedType = ScannedPdfTypes.PrincipalAct;
                }
                else
                {
                    parserChecks.Add(new ParserCheckDto
                    {
                        Code = ScannedPdfTypes.PuA,
                        Name = "2. PU(A)",
                        Status = isPuA ? "matched" : "rejected",
                        Matched = isPuA,
                        Detail = isPuA ? "Matched P.U. (A) gazette heading" : "No P.U. (A) heading found"
                    });
                    ReportProgress(progress, 58, 3, "Checked PU(A)...", parserChecks);
                    if (isPuA)
                    {
                        detectedType = ScannedPdfTypes.PuA;
                    }
                    else
                    {
                        parserChecks.Add(new ParserCheckDto
                        {
                            Code = ScannedPdfTypes.PuB,
                            Name = "3. PU(B)",
                            Status = isPuB ? "matched" : "rejected",
                            Matched = isPuB,
                            Detail = isPuB ? "Matched P.U. (B) gazette heading" : "No P.U. (B) heading found"
                        });
                        ReportProgress(progress, 64, 3, "Checked PU(B)...", parserChecks);
                        if (isPuB)
                        {
                            detectedType = ScannedPdfTypes.PuB;
                        }
                        else
                        {
                            parserChecks.Add(new ParserCheckDto
                            {
                                Code = ScannedPdfTypes.Forms,
                                Name = "4. Forms",
                                Status = looksLikeForm ? "matched" : "rejected",
                                Matched = looksLikeForm,
                                Detail = looksLikeForm ? "Matched Form header + blanks/checkboxes" : "No Form markers found"
                            });
                            ReportProgress(progress, 70, 3, "Checked Forms...", parserChecks);
                            if (looksLikeForm)
                            {
                                detectedType = ScannedPdfTypes.Forms;
                            }
                            else
                            {
                                parserChecks.Add(new ParserCheckDto
                                {
                                    Code = ScannedPdfTypes.Images,
                                    Name = "5. Image with Article",
                                    Status = hasImages ? "matched" : "rejected",
                                    Matched = hasImages,
                                    Detail = hasImages ? "Embedded images/charts detected in PDF" : "No embedded images found"
                                });
                                ReportProgress(progress, 75, 3, "Checked Image with Article...", parserChecks);
                                if (hasImages)
                                {
                                    detectedType = ScannedPdfTypes.Images;
                                }
                                else
                                {
                                    parserChecks.Add(new ParserCheckDto
                                    {
                                        Code = ScannedPdfTypes.OnlyText,
                                        Name = "6. Article (Only Text)",
                                        Status = "matched",
                                        Matched = true,
                                        Detail = "Matched Article digital text stream"
                                    });
                                    ReportProgress(progress, 78, 3, "Selected Article (Only Text)...", parserChecks);
                                    detectedType = ScannedPdfTypes.OnlyText;
                                }
                            }
                        }
                    }
                }
            }
            else
            {
                parserChecks.Add(new ParserCheckDto
                {
                    Code = detectedType,
                    Name = detectedType.ToUpperInvariant(),
                    Status = "matched",
                    Matched = true,
                    Detail = "Explicitly selected by user"
                });
            }

            ReportProgress(progress, 84, 4, $"Compiling XML for {detectedType.ToUpperInvariant()}...", parserChecks);

            var warnings = new List<string>(tableResult.Warnings);
            var pageSummaries = new List<string>();

            if (detectedType is ScannedPdfTypes.PrincipalAct or ScannedPdfTypes.PuA or ScannedPdfTypes.PuB or ScannedPdfTypes.Tables)
            {
                DocumentKind? targetKind = detectedType switch
                {
                    ScannedPdfTypes.PrincipalAct => DocumentKind.PrincipalAct,
                    ScannedPdfTypes.PuA => DocumentKind.PuA,
                    ScannedPdfTypes.PuB => DocumentKind.PuB,
                    _ => isAct ? DocumentKind.PrincipalAct : (isPuA ? DocumentKind.PuA : (isPuB ? DocumentKind.PuB : null))
                };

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
                            var tablesHtml = ToHtmlTables(tableResult.Tables);
                            if (docXml.Contains("</SCHEDULE>"))
                            {
                                docXml = docXml.Replace("</SCHEDULE>", $"{tablesHtml}\n</SCHEDULE>");
                            }
                            else
                            {
                                var lastClose = docXml.LastIndexOf("</", StringComparison.Ordinal);
                                if (lastClose > 0)
                                    docXml = docXml.Insert(lastClose, $"{tablesHtml}\n");
                            }
                        }

                        var xmlFileName = tagRes.Documents[0].FileName;
                        var xmlOutPath = Path.Combine(_outputDirectory, "casesxml", xmlFileName);
                        await File.WriteAllTextAsync(xmlOutPath, docXml, ct);

                        sw.Stop();
                        warnings.Add($"Matched {targetKind.Value} via Instant PdfTagging + GeometricTableExtractor.");
                        return new ScannedPdfResultDto
                        {
                            Success = true,
                            Message = $"Instant digital extraction completed ({targetKind.Value}).",
                            RequestedType = scanType,
                            DetectedType = detectedType,
                            Engine = $"Instant Digital Stream ({targetKind.Value} Parser)",
                            PageCount = pageCount,
                            ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                            XmlFileName = xmlFileName,
                            XmlFilePath = xmlOutPath,
                            XmlContent = docXml,
                            TotalTablesExtracted = tableResult.Tables.Count,
                            PageSummaries = new List<string> { $"{pageCount} digital pages parsed via {targetKind.Value}; {tableResult.Tables.Count} geometric tables extracted." },
                            Warnings = warnings,
                            ParserChecks = parserChecks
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
                    var tablesHtml = ToHtmlTables(tableResult.Tables);
                    var baseName = Path.GetFileNameWithoutExtension(originalFileName);
                    var rootTag = Regex.Replace(baseName, @"[^A-Za-z0-9_]", "_");
                    if (string.IsNullOrEmpty(rootTag) || char.IsDigit(rootTag[0])) rootTag = $"doc_{rootTag}";

                    var xmlContent = $"<{rootTag}>\n  <TYPE>DIGITAL_TABLES</TYPE>\n{tablesHtml}\n</{rootTag}>";
                    var xmlFileName = $"{baseName}_tables.xml";
                    var xmlOutPath = Path.Combine(_outputDirectory, "casesxml", xmlFileName);
                    await File.WriteAllTextAsync(xmlOutPath, xmlContent, ct);

                    sw.Stop();
                    return new ScannedPdfResultDto
                    {
                        Success = true,
                        Message = "Instant digital tables extracted successfully.",
                        RequestedType = scanType,
                        DetectedType = detectedType,
                        Engine = "Instant Digital Stream (GeometricTableExtractor)",
                        PageCount = pageCount,
                        ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                        XmlFileName = xmlFileName,
                        XmlFilePath = xmlOutPath,
                        XmlContent = xmlContent,
                        TotalTablesExtracted = tableResult.Tables.Count,
                        PageSummaries = new List<string> { $"{pageCount} digital pages; {tableResult.Tables.Count} geometric tables extracted." },
                        Warnings = warnings,
                        ParserChecks = parserChecks
                    };
                }
            }

            if (detectedType == ScannedPdfTypes.Forms)
            {
                ms.Position = 0;
                var formXml = BuildDigitalFormXml(ms, originalFileName, tableResult.Tables, out int totalForms);
                var baseName = Path.GetFileNameWithoutExtension(originalFileName);
                var xmlFileName = $"{baseName}_forms.xml";
                var xmlOutPath = Path.Combine(_outputDirectory, "casesxml", xmlFileName);
                await File.WriteAllTextAsync(xmlOutPath, formXml, ct);

                sw.Stop();
                return new ScannedPdfResultDto
                {
                    Success = true,
                    Message = "Instant digital forms extracted successfully.",
                    RequestedType = scanType,
                    DetectedType = ScannedPdfTypes.Forms,
                    Engine = "Instant Digital Stream (Form + Table Extractor)",
                    PageCount = pageCount,
                    ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                    XmlFileName = xmlFileName,
                    XmlFilePath = xmlOutPath,
                    XmlContent = formXml,
                    TotalFormsExtracted = totalForms,
                    TotalTablesExtracted = tableResult.Tables.Count,
                    PageSummaries = new List<string> { $"{pageCount} pages; {totalForms} forms, {tableResult.Tables.Count} tables extracted." },
                    Warnings = warnings,
                    ParserChecks = parserChecks
                };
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
                Warnings = warnings,
                ParserChecks = parserChecks
            };
        }

        private static void ReportProgress(
            IProgress<ScannedPdfProgressDto>? progress,
            int percent,
            int activeStep,
            string subtitle,
            List<ParserCheckDto>? checks = null)
        {
            if (progress == null) return;
            progress.Report(new ScannedPdfProgressDto
            {
                Percent = percent,
                ActiveStep = activeStep,
                Subtitle = subtitle,
                ParserChecks = checks != null
                    ? checks.Select(c => new ParserCheckDto
                    {
                        Code = c.Code,
                        Name = c.Name,
                        Status = c.Status,
                        Matched = c.Matched,
                        Detail = c.Detail
                    }).ToList()
                    : new List<ParserCheckDto>()
            });
        }

        private static string ToHtmlTables(IReadOnlyList<ExtractedTable> tables)
        {
            var sb = new StringBuilder();
            foreach (var table in tables)
            {
                sb.AppendLine("<table>");
                sb.AppendLine("  <tbody>");
                foreach (var row in table.Rows)
                {
                    sb.AppendLine("    <tr>");
                    foreach (var cell in row.Cells.OrderBy(c => c.Column))
                    {
                        string tag = row.IsHeader ? "th" : "td";
                        string attrs = "";
                        if (cell.Colspan > 1) attrs += $" colspan=\"{cell.Colspan}\"";
                        if (cell.Rowspan > 1) attrs += $" rowspan=\"{cell.Rowspan}\"";
                        string val = System.Security.SecurityElement.Escape(cell.Text?.Trim() ?? "") ?? "";
                        sb.AppendLine($"      <{tag}{attrs}>{val}</{tag}>");
                    }
                    sb.AppendLine("    </tr>");
                }
                sb.AppendLine("  </tbody>");
                sb.AppendLine("</table>");
            }
            return sb.ToString();
        }

        private static string BuildDigitalFormXml(MemoryStream ms, string originalFileName, IReadOnlyList<ExtractedTable> tables, out int totalForms)
        {
            totalForms = 0;
            var baseName = Path.GetFileNameWithoutExtension(originalFileName);
            var rootTag = Regex.Replace(baseName, @"[^A-Za-z0-9_]", "_");
            if (string.IsNullOrEmpty(rootTag) || char.IsDigit(rootTag[0])) rootTag = $"doc_{rootTag}";

            var sb = new StringBuilder();
            sb.AppendLine($"<{rootTag}>");
            sb.AppendLine("  <TYPE>DIGITAL_FORMS</TYPE>");

            using var pdf = PdfDocument.Open(ms);
            foreach (var page in pdf.GetPages())
            {
                var lines = (page.Text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

                bool isForm = lines.Take(8).Any(l => Regex.IsMatch(l, @"\b(BORANG|FORM|No\.\s*\d+)\b", RegexOptions.IgnoreCase));
                if (isForm) totalForms++;

                sb.AppendLine($"  <PAGE number=\"{page.Number}\">");
                sb.AppendLine("    <FORM>");
                foreach (var t in tables.Where(tb => tb.FirstPage == page.Number))
                {
                    sb.AppendLine(ToHtmlTables(new[] { t }));
                }
                foreach (var l in lines)
                {
                    var esc = System.Security.SecurityElement.Escape(l) ?? "";
                    var blankM = Regex.Match(l, @"^([A-Za-z0-9\s/().,'-]{2,45})\s*(?:_{3,}|\.{4,})(.*)$");
                    if (blankM.Success)
                    {
                        var lbl = System.Security.SecurityElement.Escape(blankM.Groups[1].Value.Trim()) ?? "";
                        var val = System.Security.SecurityElement.Escape(blankM.Groups[2].Value.Trim()) ?? "";
                        sb.AppendLine($"      <FIELD label=\"{lbl}\">{val}</FIELD>");
                    }
                    else if (Regex.IsMatch(l, @"\b(BORANG|FORM|No\.\s*\d+)\b", RegexOptions.IgnoreCase))
                    {
                        sb.AppendLine($"      <FORMNO>{esc}</FORMNO>");
                    }
                    else
                    {
                        sb.AppendLine($"      <p>{esc}</p>");
                    }
                }
                sb.AppendLine("    </FORM>");
                sb.AppendLine("  </PAGE>");
            }

            sb.AppendLine($"</{rootTag}>");
            return sb.ToString();
        }

        public static string DetectLanguageFromText(string text)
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

        public static string ResolveTesseractLanguages(string? language) => (language ?? "en").ToLowerInvariant() switch
        {
            "ar" => "ara+eng",
            "zh" or "ch" => "chi_sim+chi_tra+eng",
            "ms" => "msa+eng",
            "multi" or "auto" => "eng+msa+ara+chi_sim",
            _ => "eng"
        };

        private OcrPageData ExtractDualColumnFromBgra(byte[] bgraData, int pageNumber, int width, int height, string tessLang)
        {
            int mid = width / 2;
            int rightWidth = width - mid;

            byte[] leftBgra = CropBgraHorizontal(bgraData, width, height, 0, mid);
            byte[] rightBgra = CropBgraHorizontal(bgraData, width, height, mid, rightWidth);

            var leftData = _ocrService.ExtractStructuredFromBmp(ConvertBgraToBmp(leftBgra, mid, height), pageNumber, mid, height, tessLang);
            var rightData = _ocrService.ExtractStructuredFromBmp(ConvertBgraToBmp(rightBgra, rightWidth, height), pageNumber, rightWidth, height, tessLang);

            var combined = new OcrPageData
            {
                PageNumber = pageNumber,
                Width = width,
                Height = height
            };

            combined.Lines.AddRange(leftData.Lines);
            combined.Lines.AddRange(rightData.Lines);
            combined.Words.AddRange(leftData.Words);
            combined.Words.AddRange(rightData.Words.Select(w => new OcrWordBox(w.Text, w.X1 + mid, w.Y1, w.X2 + mid, w.Y2)));

            return combined;
        }

        private static byte[] CropBgraHorizontal(byte[] bgraData, int fullWidth, int height, int xStart, int sliceWidth)
        {
            int srcStride = fullWidth * 4;
            int dstStride = sliceWidth * 4;
            int xByteOffset = xStart * 4;
            byte[] dst = new byte[dstStride * height];

            for (int y = 0; y < height; y++)
            {
                Buffer.BlockCopy(bgraData, y * srcStride + xByteOffset, dst, y * dstStride, dstStride);
            }
            return dst;
        }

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
