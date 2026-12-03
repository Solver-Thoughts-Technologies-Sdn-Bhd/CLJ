using System.Text.RegularExpressions;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf;

public static class PdfTextCleaner
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    public static string CleanPage(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = text.Split('\n').Where(line => !Regex.IsMatch(line.Trim(),
            @"^(?:\d+|\[\d{4}\]\s*(?:CLJU|SMCU|ILRU)\s+\d+(?:\s+Legal Network Series)?|Legal Network Series|S/N\s.*|\*\*Note\s*:.*|\d{2}/\d{2}/\d{4}\s+\d{2}:\d{2}:\d{2}|Kand\.\s*\d+|[A-Z0-9][A-Z0-9/().-]+\s+Kand\.\s*\d+)$",
            RegexOptions.IgnoreCase, Timeout));
        // The eFiling stamp may split its timestamp, case ID and Kand. across lines.
        // Remove the bare duplicate ID only in the trailing stamp zone, never the suit heading.
        var cleaned = string.Join("\n", lines).Trim();
        cleaned = Regex.Replace(cleaned, @"(?m)^[ \t]*[A-Z]{1,8}-\d+[A-Z]*-[A-Z0-9-]+/\d{4}[ \t]*\s*\z", "", RegexOptions.None, Timeout);
        return cleaned.Trim();
    }
}
