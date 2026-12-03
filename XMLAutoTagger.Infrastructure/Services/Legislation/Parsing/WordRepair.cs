using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

/// <summary>
/// Re-joins words that the PDF extractor split inside a word ("P ART", "S ixteenth", "Schedu le", "Pe nggal").
/// Two gates must both pass:
///   1. geometry: the gap between fragments is small (MergeMaxGapFactor x line height);
///   2. lexicon: the joined word is valid (English / Bahasa Malaysia / legal terms) AND at least one fragment is not a
///      word on its own. If all fragments are real words ("in" "to", "a" "part") they are merged only when practically touching.
/// </summary>
public static class WordRepair
{
    private static readonly Regex LettersOnly = new(@"^\p{L}+$", RegexOptions.Compiled);
    private static readonly Regex LettersThenPunct = new(@"^(\p{L}+)([^\p{L}\d]*)$", RegexOptions.Compiled);

    public static List<PdfWord> Repair(List<PdfWord> words, double lineHeight, IWordLexicon lex, ConversionOptions o)
    {
        if (words.Count < 2 || lex.Sources == 0) return words;
        var result = new List<PdfWord>(words.Count);
        int i = 0;
        while (i < words.Count)
        {
            int merged = 1;
            for (int n = Math.Min(4, words.Count - i); n >= 2; n--)      // prefer the longest valid join
                if (CanMerge(words, i, n, lineHeight, lex, o)) { merged = n; break; }

            if (merged == 1) result.Add(words[i]);
            else result.Add(Combine(words, i, merged));
            i += merged;
        }
        return result;
    }

    private static bool CanMerge(List<PdfWord> w, int start, int n, double lineHeight, IWordLexicon lex, ConversionOptions o)
    {
        double maxGap = o.MergeMaxGapFactor * lineHeight, tiny = o.MergeTinyGapFactor * lineHeight;
        var cores = new string[n];
        string trailing = "";
        double widest = 0;

        for (int k = 0; k < n; k++)
        {
            var t = w[start + k].Text;
            if (k < n - 1)
            {
                if (!LettersOnly.IsMatch(t)) return false;              // digits / brackets / punctuation inside -> never a split word
                cores[k] = t;
            }
            else
            {
                var m = LettersThenPunct.Match(t);
                if (!m.Success) return false;
                cores[k] = m.Groups[1].Value; trailing = m.Groups[2].Value;
            }
            if (k > 0) widest = Math.Max(widest, w[start + k].Left - w[start + k - 1].Right);
        }
        if (widest > maxGap) return false;                              // gate 1: geometry

        string joined = string.Concat(cores);
        if (!lex.IsWord(joined)) return false;                          // gate 2a: the joined word must exist

        bool allFragmentsAreWords = cores.All(lex.IsWord);              // gate 2b: ambiguity guard
        if (allFragmentsAreWords) return widest <= tiny;                // "in"+"to", "a"+"part" stay apart unless touching
        if (joined.Length < 3 && widest > tiny) return false;           // very short joins need to be almost touching
        return true;
    }

    private static PdfWord Combine(List<PdfWord> w, int start, int n)
    {
        var parts = w.Skip(start).Take(n).ToList();
        return new PdfWord(string.Concat(parts.Select(p => p.Text)), parts[0].Left, parts[^1].Right,
                           parts.All(p => p.Italic), parts.Any(p => p.Bold));
    }
}
