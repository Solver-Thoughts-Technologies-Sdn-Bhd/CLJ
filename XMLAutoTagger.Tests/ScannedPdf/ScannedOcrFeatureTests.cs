using System.Diagnostics;
using System.Text.Json;
using XMLAutoTagger.Tests.Fixtures;
using XMLAutoTagger.Tests.Helpers;
using Xunit;

namespace XMLAutoTagger.Tests.ScannedPdf
{
    [Collection(ParserTestCollection.Name)]
    public class ScannedOcrFeatureTests
    {
        private readonly ParserTestFixture _fx;

        public ScannedOcrFeatureTests(ParserTestFixture fx) => _fx = fx;

        private string ResolvePythonExe()
        {
            var venvPy = @"D:\Personal\CLJ\OCR\.venv\Scripts\python.exe";
            return File.Exists(venvPy) ? venvPy : "python";
        }

        [Fact]
        public void ScannedPdfProcessor_PythonSyntax_IsValid()
        {
            var scriptPath = _fx.ResolveRepoPath("XMLAutoTagger.WebAPI", "Scripts", "scanned_pdf_processor.py");
            Assert.True(File.Exists(scriptPath));

            var psi = new ProcessStartInfo
            {
                FileName = ResolvePythonExe(),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-m");
            psi.ArgumentList.Add("py_compile");
            psi.ArgumentList.Add(scriptPath);

            using var proc = Process.Start(psi)!;
            var stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();

            Assert.True(proc.ExitCode == 0, $"py_compile failed: {stderr}");
        }

        [Fact]
        public void ScannedPdfProcessor_DualColumn_BorderlessTable_Forms_ArabicChinese_WorkEndToEnd()
        {
            var scriptDir = _fx.ResolveRepoPath("XMLAutoTagger.WebAPI", "Scripts");
            var pyCode = @"
import sys, json
sys.path.insert(0, r'" + scriptDir.Replace("\\", "\\\\") + @"')
import scanned_pdf_processor as sp

# 1. Dual-column detection & Left/Right splitting (English left + Malay/Arabic/Chinese right)
words_dual = []
for i in range(8):
    y = 50 + i * 30
    words_dual.append({'Text': f'Section {i+1}', 'X1': 40, 'Y1': y, 'X2': 150, 'Y2': y+18})
    words_dual.append({'Text': f'English text {i+1}', 'X1': 160, 'Y1': y, 'X2': 340, 'Y2': y+18})
    words_dual.append({'Text': f'Seksyen {i+1}', 'X1': 520, 'Y1': y, 'X2': 640, 'Y2': y+18})
    words_dual.append({'Text': 'عربي 中文', 'X1': 650, 'Y1': y, 'X2': 820, 'Y2': y+18})

assert sp.looks_like_dual_column(words_dual, 1000) is True
left_lines, right_lines = sp.split_dual_column_lines(words_dual, 1000)
assert len(left_lines) == 8 and len(right_lines) == 8
assert 'English text 1' in left_lines[0]
assert 'عربي 中文' in right_lines[0]

# 2. Borderless table detection
words_tbl = []
for r in range(4):
    y = 100 + r * 28
    words_tbl.append({'Text': f'Item{r}', 'X1': 50, 'Y1': y, 'X2': 120, 'Y2': y+16})
    words_tbl.append({'Text': f'RM{r*100}', 'X1': 300, 'Y1': y, 'X2': 380, 'Y2': y+16})
    words_tbl.append({'Text': f'Status{r}', 'X1': 600, 'Y1': y, 'X2': 700, 'Y2': y+16})
tbls = sp.detect_borderless_tables(words_tbl, 1000)
assert len(tbls) == 1 and '<table' in tbls[0] and '<th>Item0</th>' in tbls[0]

# 3. Form extraction with Arabic, Chinese, checkboxes, signatures, and borderless table
pages_form = [{
    'PageNumber': 1,
    'Width': 1000,
    'Height': 1400,
    'Lines': [
        'BORANG 1 - PERMOHONAN',
        'Nama Pemohon: Ahmad',
        'الاسم: أحمد',
        '申请人姓名：张伟',
        '[x] Saya bersetuju / I agree',
        '[ ] Tidak berkenaan',
        'Tandatangan Pemohon: _________',
    ],
    'Words': words_tbl,
}]
xml_str, form_cnt, tbl_cnt, _ = sp.extract_form_xml(pages_form, 'test_form', pdf=None, dual_col_mode='false')
print(json.dumps({'form_cnt': form_cnt, 'tbl_cnt': tbl_cnt, 'xml': xml_str}, ensure_ascii=False))
";
            var psi = new ProcessStartInfo
            {
                FileName = ResolvePythonExe(),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add(pyCode);

            using var proc = Process.Start(psi)!;
            var stdout = proc.StandardOutput.ReadToEnd();
            var stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();

            Assert.True(proc.ExitCode == 0, $"Python feature test failed: {stderr}");

            using var doc = JsonDocument.Parse(stdout);
            Assert.Equal(1, doc.RootElement.GetProperty("form_cnt").GetInt32());
            Assert.Equal(1, doc.RootElement.GetProperty("tbl_cnt").GetInt32());

            var xml = doc.RootElement.GetProperty("xml").GetString()!;
            var xdoc = GoldenXmlAssert.ParseWellFormed(xml, "ScannedFormFeatureTest");
            Assert.Equal(3, xdoc.Descendants("FIELD").Count());
            Assert.Equal(2, xdoc.Descendants("CHECKBOX").Count());
            Assert.Single(xdoc.Descendants("SIGNATURE"));
            Assert.Single(xdoc.Descendants("table"));
        }
    }
}
