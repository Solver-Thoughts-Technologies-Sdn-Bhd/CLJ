using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;
using WeCantSpell.Hunspell;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

/// <summary>
/// Loads every Hunspell dictionary (*.dic with its *.aff) and every plain word list (*.txt) found in the lexicon folder.
///   Lexicon/en_US.dic + en_US.aff     English
///   Lexicon/ms_MY.dic + ms_MY.aff     Bahasa Malaysia (any Hunspell Malay dictionary)
///   Lexicon/legal-terms.txt           domain words (Mukim, Penghulu, Baitulmal, Seksyen, Jadual ...)
/// Add more files at any time; no code change needed.
/// </summary>
public sealed class HunspellWordLexicon : IWordLexicon
{
    private readonly List<WordList> _dictionaries = new();
    private readonly HashSet<string> _custom = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _cache = new(StringComparer.Ordinal);

    public int Sources { get; }

    public HunspellWordLexicon(IOptions<ConversionOptions> options, ILogger<HunspellWordLexicon> log)
    {
        var folder = options.Value.LexiconFolder;
        if (!Path.IsPathRooted(folder)) folder = Path.Combine(AppContext.BaseDirectory, folder);
        if (!Directory.Exists(folder)) { log.LogWarning("Lexicon folder '{Folder}' not found; word repair has no dictionaries.", folder); return; }

        foreach (var dic in Directory.GetFiles(folder, "*.dic"))
        {
            try { _dictionaries.Add(WordList.CreateFromFiles(dic)); Sources++; log.LogInformation("Loaded dictionary {File}", Path.GetFileName(dic)); }
            catch (Exception ex) { log.LogWarning(ex, "Could not load dictionary {File}", dic); }
        }
        foreach (var txt in Directory.GetFiles(folder, "*.txt"))
        {
            foreach (var line in File.ReadLines(txt))
            {
                var t = line.Trim();
                if (t.Length == 0 || t.StartsWith('#')) continue;
                foreach (var w in t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) _custom.Add(w);
            }
            Sources++; log.LogInformation("Loaded word list {File}", Path.GetFileName(txt));
        }
    }

    public bool IsWord(string word)
    {
        if (string.IsNullOrWhiteSpace(word)) return false;
        return _cache.GetOrAdd(word, w =>
        {
            if (_custom.Contains(w)) return true;
            foreach (var d in _dictionaries) if (d.Check(w)) return true;
            return false;
        });
    }
}
