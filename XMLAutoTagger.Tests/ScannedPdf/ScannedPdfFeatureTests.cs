using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.ScannedPdf;
using XMLAutoTagger.Tests.Fixtures;
using XMLAutoTagger.Tests.Helpers;
using Xunit;

namespace XMLAutoTagger.Tests.ScannedPdf
{
    [Collection(ParserTestCollection.Name)]
    public class ScannedPdfFeatureTests
    {
        private readonly ParserTestFixture _fx;
        private const string PythonExe = @"D:\Personal\CLJ\OCR\.venv\Scripts\python.exe";

        public ScannedPdfFeatureTests(ParserTestFixture fx) => _fx = fx;

        [Theory]
        [InlineData("Section 12 of the Act applies.", "en", "eng")]
        [InlineData("Seksyen 12 Akta ini hendaklah terpakai bagi Jadual Pertama.", "ms", "msa+eng")]
        [InlineData("نموذج الطلب رقم ١٢ بموجب القانون", "ar", "ara+eng")]
        [InlineData("第一条 本法令适用于所有申请表格", "zh", "chi_sim+chi_tra+eng")]
        [InlineData("نموذج رقم 1 และ 第一条 本法令", "multi", "eng+msa+ara+chi_sim")]
        public void LanguageDetectionAndTesseractResolution_SupportsEnglishMalayArabicChinese(
            string sampleText,
            string expectedLang,
            string expectedTessLang)
        {
            var detected = ScannedPdfService.DetectLanguageFromText(sampleText);
            var tess = ScannedPdfService.ResolveTesseractLanguages(detected);

            Assert.Equal(expectedLang, detected);
            Assert.Equal(expectedTessLang, tess);
        }

        [Fact]
        public void ScannedPdfProcessor_FormsWithArabicChineseAndGridTable_ExtractsValidXml()
        {
            if (!File.Exists(PythonExe))
                return;

            var workDir = Path.Combine(Path.GetTempPath(), $"scan_test_forms_{Guid.NewGuid():N}");
            Directory.CreateDirectory(workDir);
            try
            {
                var pdfPath = Path.Combine(workDir, "sample_form.pdf");
                var outDir = Path.Combine(workDir, "out");
                var ocrJsonPath = Path.Combine(workDir, "ocr.json");

                // Generate a 1-page PDF containing a drawn grid table via PIL (saved as PDF)
                var genScript = $@"
from PIL import Image, ImageDraw
img = Image.new('RGB', (800, 1000), 'white')
draw = ImageDraw.Draw(img)
# Draw a 2x2 grid table
draw.rectangle([80, 400, 720, 600], outline='black', width=3)
draw.line([80, 500, 720, 500], fill='black', width=3)
draw.line([400, 400, 400, 600], fill='black', width=3)
img.save(r'{pdfPath}', 'PDF', resolution=100.0)
";
                RunPythonInline(genScript);

                var ocrPages = new[]
                {
                    new
                    {
                        PageNumber = 1,
                        Width = 800,
                        Height = 1000,
                        Lines = new[]
                        {
                            "FORM No. 12",
                            "Name : Ahmad",
                            "الاسم : أحمد",
                            "姓名：张伟",
                            "[x] Approved",
                            "\u0003Clean control char"
                        },
                        Words = new[]
                        {
                            new { Text = "Item", X1 = 100, Y1 = 420, X2 = 180, Y2 = 450 },
                            new { Text = "Amount", X1 = 430, Y1 = 420, X2 = 540, Y2 = 450 },
                            new { Text = "Fee", X1 = 100, Y1 = 520, X2 = 160, Y2 = 550 },
                            new { Text = "RM100", X1 = 430, Y1 = 520, X2 = 520, Y2 = 550 }
                        }
                    }
                };
                File.WriteAllText(ocrJsonPath, JsonSerializer.Serialize(ocrPages), Encoding.UTF8);

                var scriptPath = _fx.ResolveRepoPath("XMLAutoTagger.WebAPI", "Scripts", "scanned_pdf_processor.py");
                var stdout = RunPythonScript(scriptPath, new[]
                {
                    pdfPath, outDir, "auto", "tesseract", "false", ocrJsonPath, "multi"
                });

                using var json = JsonDocument.Parse(stdout);
                var root = json.RootElement;

                Assert.Equal("forms", root.GetProperty("detectedType").GetString());
                Assert.True(root.GetProperty("totalFormsExtracted").GetInt32() >= 1);
                Assert.True(root.GetProperty("totalTablesExtracted").GetInt32() >= 1);

                var xml = root.GetProperty("xmlContent").GetString() ?? "";
                var xdoc = GoldenXmlAssert.ParseWellFormed(xml, "Scanned Forms + Table");

                Assert.Contains(xdoc.Descendants("FIELD"), f => f.Attribute("label")?.Value == "Name" && f.Value == "Ahmad");
                Assert.Contains(xdoc.Descendants("FIELD"), f => f.Attribute("label")?.Value == "الاسم" && f.Value == "أحمد");
                Assert.Contains(xdoc.Descendants("FIELD"), f => f.Attribute("label")?.Value == "姓名" && f.Value == "张伟");
                Assert.Contains(xdoc.Descendants("CHECKBOX"), c => c.Attribute("checked")?.Value == "true");
                Assert.NotEmpty(xdoc.Descendants("table"));
            }
            finally
            {
                try { Directory.Delete(workDir, true); } catch { }
            }
        }

        [Fact]
        public void ScannedPdfProcessor_DualColumn_SplitsLeftAndRightSectionsCleanly()
        {
            if (!File.Exists(PythonExe))
                return;

            var workDir = Path.Combine(Path.GetTempPath(), $"scan_test_dual_{Guid.NewGuid():N}");
            Directory.CreateDirectory(workDir);
            try
            {
                var pdfPath = Path.Combine(workDir, "dual_col.pdf");
                var outDir = Path.Combine(workDir, "out");
                var ocrJsonPath = Path.Combine(workDir, "ocr.json");

                RunPythonInline($@"
from PIL import Image
img = Image.new('RGB', (800, 1000), 'white')
img.save(r'{pdfPath}', 'PDF', resolution=100.0)
");

                var ocrPages = new[]
                {
                    new
                    {
                        PageNumber = 1,
                        Width = 800,
                        Height = 1000,
                        Lines = new[] { "Left English text Right Malay text" },
                        Words = new[]
                        {
                            new { Text = "Left", X1 = 60, Y1 = 100, X2 = 120, Y2 = 120 },
                            new { Text = "English", X1 = 130, Y1 = 100, X2 = 220, Y2 = 120 },
                            new { Text = "Right", X1 = 500, Y1 = 100, X2 = 570, Y2 = 120 },
                            new { Text = "Malay", X1 = 580, Y1 = 100, X2 = 660, Y2 = 120 }
                        }
                    }
                };
                File.WriteAllText(ocrJsonPath, JsonSerializer.Serialize(ocrPages), Encoding.UTF8);

                var scriptPath = _fx.ResolveRepoPath("XMLAutoTagger.WebAPI", "Scripts", "scanned_pdf_processor.py");
                var stdout = RunPythonScript(scriptPath, new[]
                {
                    pdfPath, outDir, "only_text", "tesseract", "true", ocrJsonPath, "en"
                });

                using var json = JsonDocument.Parse(stdout);
                var xml = json.RootElement.GetProperty("xmlContent").GetString() ?? "";
                var xdoc = GoldenXmlAssert.ParseWellFormed(xml, "Scanned Dual Column");

                var leftText = string.Join(" ", xdoc.Descendants("LEFT_SECTION").Select(e => e.Value));
                var rightText = string.Join(" ", xdoc.Descendants("RIGHT_SECTION").Select(e => e.Value));

                Assert.Contains("Left English", leftText);
                Assert.DoesNotContain("Right Malay", leftText);
                Assert.Contains("Right Malay", rightText);
                Assert.DoesNotContain("Left English", rightText);
            }
            finally
            {
                try { Directory.Delete(workDir, true); } catch { }
            }
        }

        private static void RunPythonInline(string code)
        {
            var psi = new ProcessStartInfo
            {
                FileName = PythonExe,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add(code);
            using var p = Process.Start(psi)!;
            string err = p.StandardError.ReadToEnd();
            p.WaitForExit();
            Assert.True(p.ExitCode == 0, $"Python inline failed: {err}");
        }

        private static string RunPythonScript(string scriptPath, string[] args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = PythonExe,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-u");
            psi.ArgumentList.Add(scriptPath);
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            p.WaitForExit();
            Assert.True(p.ExitCode == 0, $"scanned_pdf_processor.py failed ({p.ExitCode}): {stderr}\n{stdout}");
            return stdout;
        }
    }
}
