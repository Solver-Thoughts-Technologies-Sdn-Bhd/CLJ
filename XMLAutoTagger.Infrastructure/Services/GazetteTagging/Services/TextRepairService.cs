using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    /// <summary>
    /// Singleton. Loads the lexicon once, then repairs text. Thread-safe: the lexicon is read-only after the
    /// constructor, and the suspect list is a concurrent collection.
    /// </summary>
    public sealed class TextRepairService : ITextRepairService
    {
        private static readonly Regex MultiSpace = new(@"\s+", RegexOptions.Compiled);

        private readonly TextRepairOptions _options;
        private readonly ILogger<TextRepairService> _logger;
        private readonly Lexicon _lexicon = new();
        private readonly SpacingRepairer _repairer;
        private readonly ConcurrentQueue<string> _suspects = new();

        public int LexiconWordCount => _lexicon.WordCount;

        public TextRepairService(IOptions<TextRepairOptions> options, ILogger<TextRepairService> logger)
        {
            _options = options.Value;
            _logger = logger;

            foreach (var file in _options.LexiconFiles)
                TryLoad(Path.Combine(_options.LexiconFolder, file), 1);

            TryLoad(Path.Combine(_options.LexiconFolder, _options.DomainFile), _options.DomainWeight);

            _lexicon.AddGazetteTerms();
            if (_options.ExtraWords.Length > 0) _lexicon.AddWords(1000, _options.ExtraWords);

            _logger.LogInformation("Text repair lexicon ready: {Count} words", _lexicon.WordCount);
            if (_lexicon.WordCount == 0)
                _logger.LogWarning("Lexicon is empty. Check the files in {Folder}", _options.LexiconFolder);

            _repairer = new SpacingRepairer(_lexicon, line => _suspects.Enqueue(line));
        }

        public string Repair(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return text ?? string.Empty;
            return _repairer.Repair(MultiSpace.Replace(text, " ").Trim());
        }

        public IReadOnlyCollection<string> GetSuspectLines() => _suspects.Distinct().ToList();

        public void FlushSuspectLog()
        {
            var lines = new List<string>();
            while (_suspects.TryDequeue(out var l)) lines.Add(l);
            if (lines.Count == 0 || !_options.WriteSuspectLog) return;

            Directory.CreateDirectory(_options.LexiconFolder);
            File.AppendAllLines(Path.Combine(_options.LexiconFolder, "suspect-lines.log"), lines.Distinct());
        }

        private void TryLoad(string path, double weight)
        {
            if (!File.Exists(path))
            {
                _logger.LogWarning("Lexicon file not found, skipped: {Path}", path);
                return;
            }
            _lexicon.Load(path, weight);
            _logger.LogInformation("Loaded lexicon file {File}", Path.GetFileName(path));
        }
    }
}
