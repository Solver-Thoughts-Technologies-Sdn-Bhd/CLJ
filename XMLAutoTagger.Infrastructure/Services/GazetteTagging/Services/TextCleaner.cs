using System.Globalization;
using System.Text.RegularExpressions;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    /// <summary>Word frequencies from Data/lexicon/*.tsv  ("word&lt;TAB&gt;count"). Domain files are weighted higher.</summary>
    public sealed class Lexicon
    {
        private readonly Dictionary<string, double> _counts = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _pinned = new(StringComparer.OrdinalIgnoreCase);

        public double Total { get; private set; }
        public int MaxWordLength { get; private set; } = 1;
        public int WordCount => _counts.Count;

        /// <summary>Words of 3 letters or fewer must have at least this relative frequency (filters junk like "ks", "ih").</summary>
        public double ShortWordMinFreq { get; set; } = 2e-7;

        /// <summary>Score bonus for pinned words so they beat accidental splits ("seksyen" vs "seks"+"yen").</summary>
        public double PinnedBonus { get; set; } = 6;

        public void Load(string path, double weight = 1)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Lexicon file not found: " + path, path);

            foreach (var raw in File.ReadLines(path))
            {
                var line = raw.TrimStart('\uFEFF').Trim();

                line = Regex.Replace(line, @"[\u00AD\u200B\uFEFF]", "");                        // invisible characters
                line = Regex.Replace(line, @"[\u00A0\u2000-\u200A\u202F\u205F\u3000\t]+", " ");  // exotic spaces -> normal space

                if (line.Length == 0) continue;

                var parts = line.Split(new[] { '\t', ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                var word = parts[0];
                if (word.Length < 2 || !word.All(char.IsLetter)) continue;

                double count = parts.Length > 1 &&
                               double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var c) ? c : 1;
                Add(word, count * weight);
            }
            //foreach (var line in File.ReadLines(path))
            //{
            //    var parts = line.Split('\t');
            //    if (parts[0].Length < 2) continue;
            //    //double count = parts.Length > 1 && double.TryParse(parts[1], out var c) ? c : 1;
            //    double count = parts.Length > 1 && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var c) ? c : 1;
            //    Add(parts[0], count * weight);
            //}
        }

        /// <summary>Add known-good words by hand (names, legal terms). Heavy weight so they win.</summary>
        public void AddWords(double weight, params string[] words)
        {
            //foreach (var w in words) if (w.Length >= 2) Add(w, weight);
            foreach (var w in words)
            {
                if (w.Length < 2) continue;
                Add(w, weight);
                _pinned.Add(w);
            }
        }

        /// <summary>Learn from clean text/XML you already have (run once, then save with Save()).</summary>
        public void AddText(string text, double weight = 1)
        {

            foreach (Match m in Regex.Matches(Regex.Replace(text, "<[^>]+>", " "), @"\p{L}{2,}")) Add(m.Value, weight);
        }

        public void Save(string path) =>
            File.WriteAllLines(path, _counts.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key}\t{kv.Value:0}"));

        private void Add(string word, double count)
        {
            _counts[word] = _counts.GetValueOrDefault(word) + count;
            Total += count;
            MaxWordLength = Math.Max(MaxWordLength, word.Length);
        }

        public bool Contains(string word) => _counts.ContainsKey(word);

        /// <summary>A real word: pinned, or in the lexicon (short words must also be frequent enough).</summary>
        public bool IsKnown(string word)
        {
            if (_pinned.Contains(word)) return true;
            if (!_counts.TryGetValue(word, out var c)) return false;
            if (word.Length >= 4) return true;
            return Total <= 0 || c / Total >= ShortWordMinFreq;
        }

        // unknown strings are penalised by length, so known words always win
        //public double LogP(string word) => _counts.TryGetValue(word, out var c)
        //    ? Math.Log(c / Total)
        //    : Math.Log(10.0 / (Total * Math.Pow(10, word.Length)));

        // unknown strings are penalised by length, so known words always win
        public double LogP(string word)
        {
            if (_counts.TryGetValue(word, out var c))
                return Math.Log(c / Math.Max(Total, 1)) + (_pinned.Contains(word) ? PinnedBonus : 0);
            return Math.Log(10.0 / (Math.Max(Total, 1) * Math.Pow(10, word.Length)));
        }


        public double Cost(string word)
        {
            if (!_counts.TryGetValue(word, out var c)) return 30;
            double cost = -Math.Log(c / Math.Max(Total, 1)) - (_pinned.Contains(word) ? PinnedBonus : 0);
            return Math.Max(0.5, cost);
        }


        /// <summary>Malay + English legal/gazette words and names that general word lists usually miss.</summary>
        public void AddGazetteTerms()
        {
            AddWords(1000,
                // Malay
                "akta", "pengambilan", "alih", "kawalan", "perniagaan", "berlesen", "menurut", "seksyen",
                "pemberitahuan", "adalah", "dengan", "ini", "diberi", "bahawa", "negara", "telah", "mulai",
                "dari", "tarikh", "mengambil", "bawah", "yang", "mempunyai", "pejabat", "berdaftar",
                "tingkat", "menara", "jalan", "sultan", "termasuk", "semua", "cawangan", "seluruh",
                "bertarikh", "pada", "bagi", "pihak", "atas", "nama", "gabenor", "timbalan", "lembaga",
                "loteri", "perkhidmatan", "masyarakat", "kebajikan", "perintah", "menjalankan", "kuasa",
                "oleh", "menteri", "membuat", "berikut", "boleh", "dinamakan", "dibenarkan", "menganjurkan",
                "awam", "kelima", "tahun", "diperbuat", "disember", "november", "cukai", "pendapatan",
                "perlantikan", "pesuruhjaya", "khas", "menetapkan", "encik", "dilantik", "agong",
                "sebagai", "hendaklah", "memegang", "jawatan", "tempoh", "satu", "kewangan", "pertuan",
                "berhad", "malaysia", "dan", "itu", "subseksyen", "danatasnama", "Timbalan", "Gabenor",
                // English
                "assumption", "control", "business", "licensed", "pursuant", "section", "notice", "hereby",
                "given", "central", "assumed", "under", "registered", "office", "offices", "including",
                "branches", "throughout", "dated", "behalf", "governor", "deputy", "banking", "social",
                "welfare", "services", "lotteries", "board", "fifth", "lottery", "order", "exercise",
                "powers", "conferred", "minister", "makes", "following", "citation", "permitted",
                "promote", "public", "year", "effect", "whose", "december", "made", "bank",
                // names
                "oriental", "promet", "ismail", "kuala", "lumpur", "dato", "lin", "see", "yan", "nelson",
                "arputham", "zainuddin", "mustaffa", "mohammad", "daim", "bin","lee", "See");
        }
    }


    public sealed class SpacingRepairer
    {
        private static readonly HashSet<string> ShortWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "by", "of", "in", "to", "on", "at", "as", "is", "it", "an", "or", "no", "if", "be",
        "we", "he", "so", "do", "up", "us", "my", "dr", "di", "ke", "se", "itu", "dan"
    };

        private static readonly HashSet<string> FunctionWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "of", "the", "and", "by", "to", "in", "on", "at", "as", "is", "it", "or",
        "dan", "di", "ke", "se", "itu", "yang", "pada", "ini", "dengan", "atau", "bagi", "untuk", "oleh"
    };

        private static readonly Regex TokenRx =
            new(@"^(?<p>[^\p{L}\p{N}\s]*)(?<c>\p{L}+)(?<s>[^\p{L}\p{N}\s]*)$", RegexOptions.Compiled);

        private static readonly Regex DateHbRx = new(@"(?<=\d)\s*h\s*b\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // ---- tuning (all costs: lower = better) ----
        private const double WordPenalty = 1.0;   // every word produced
        private const double RemovePenalty = 1.5;   // delete an original space
        private const double RemoveValidPenalty = 4.0;   // delete a space next to a real word ("in" + "to" must not become "into")
        private const double InsertPenalty = 3.0;   // add a new space inside an original token
        private const double UnkOrigBase = 12;    // unknown, but exactly an original token (e.g. "Promet")
        private const double UnkOrigPerChar = 1.5;
        private const double UnkMergeBase = 25;    // unknown and built from re-spacing (last resort)
        private const double UnkMergePerChar = 5;

        private readonly Lexicon _lex;
        private readonly Action<string>? _onSuspect;

        private sealed record Tok(string Raw, string Prefix, string Core, string Suffix)
        {
            public bool IsWord => Core.Length > 0;
        }

        public SpacingRepairer(Lexicon lexicon, Action<string>? onSuspect = null)
        {
            _lex = lexicon;
            _onSuspect = onSuspect;
        }

        private bool IsValid(string w) => ShortWords.Contains(w) || (w.Length >= 3 && _lex.IsKnown(w));

        private static Tok Parse(string raw)
        {
            var m = TokenRx.Match(raw);
            return m.Success
                ? new Tok(raw, m.Groups["p"].Value, m.Groups["c"].Value, m.Groups["s"].Value)
                : new Tok(raw, "", "", "");
        }

        public string Repair(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return line;

            line = Regex.Replace(line, @"[\u00AD\u200B\uFEFF]", "");
            line = Regex.Replace(line, @"[\u00A0\u2000-\u200A\u202F\u205F\u3000\t]+", " ");


            line = DateHbRx.Replace(line, "hb");

            var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToList();
            var output = new List<string>();

            for (int i = 0; i < tokens.Count;)
            {
                if (!tokens[i].IsWord) { output.Add(tokens[i].Raw); i++; continue; }

                int j = i + 1;
                while (j < tokens.Count && tokens[j].IsWord &&
                       tokens[j - 1].Suffix.Length == 0 && tokens[j].Prefix.Length == 0) j++;

                // a Capital after a lowercase fragment starts a new word
                int s = i;
                for (int k = i + 1; k <= j; k++)
                {
                    if (k == j || (char.IsUpper(tokens[k].Core[0]) && char.IsLower(tokens[k - 1].Core[^1])))
                    {
                        output.AddRange(RepairSegment(tokens.GetRange(s, k - s)));
                        s = k;
                    }
                }
                i = j;
            }

            //return Tidy(string.Join(" ", output));
            return Tidy(string.Join(" ", output));
        }

        private List<string> RepairSegment(List<Tok> seg)
        {
            var original = seg.Select(t => t.Raw).ToList();
            var cores = seg.Select(t => t.Core).ToArray();

            bool single = cores.Length == 1;
            bool damaged = single
                ? cores[0].Length >= 5 && !_lex.IsKnown(cores[0])
                : cores.Any(c => !IsValid(c));
            if (!damaged) return original;

            var (words, unknown) = Segment(cores);

            if (unknown)
                _onSuspect?.Invoke(string.Join(" ", original) + "   =>   " + string.Join(" ", words));

            if (words.Count == cores.Length && words.SequenceEqual(cores)) return original;

            if (single)
            {
                if (words.Count == 1) return original;
                if (cores[0].Length < 8 && !words.Any(w => FunctionWords.Contains(w))) return original;
            }

            words[0] = seg[0].Prefix + words[0];
            words[^1] += seg[^1].Suffix;
            return words;
        }

        /// <summary>
        /// Cheapest way to re-space the fragments. Known words are cheap, unknown chunks are allowed but expensive,
        /// so a missing dictionary word never makes the whole line fail.
        /// </summary>
        private (List<string> Words, bool Unknown) Segment(string[] cores)
        {
            string orig = string.Concat(cores);
            string s = orig.ToLowerInvariant();
            int n = s.Length;

            var isBoundary = new bool[n + 1];
            var tokenOf = new int[n + 1];
            var spaceCost = new double[n + 1];
            int pos = 0;
            for (int t = 0; t < cores.Length; t++)
            {
                isBoundary[pos] = true;
                if (t > 0)
                {
                    bool nextToReal = (cores[t - 1].Length >= 2 && IsValid(cores[t - 1])) ||
                                      (cores[t].Length >= 2 && IsValid(cores[t]));
                    spaceCost[pos] = nextToReal ? RemoveValidPenalty : RemovePenalty;
                }
                for (int k = 0; k < cores[t].Length; k++) tokenOf[pos++] = t;
            }
            isBoundary[n] = true;

            var cum = new double[n + 1];            // cum[p] = cost of deleting inner spaces at positions 1..p
            for (int p = 1; p <= n; p++) cum[p] = cum[p - 1] + (p < n && isBoundary[p] ? spaceCost[p] : 0);

            var best = new double[n + 1];
            var back = new int[n + 1];
            var unk = new bool[n + 1];
            Array.Fill(best, double.PositiveInfinity);
            best[0] = 0;

            for (int i = 1; i <= n; i++)
            {
                for (int j = 0; j < i; j++)
                {
                    if (double.IsPositiveInfinity(best[j])) continue;

                    bool cutInsideToken = j > 0 && !isBoundary[j];
                    if (cutInsideToken && IsValid(cores[tokenOf[j]])) continue;   // never break a real word

                    string w = s.Substring(j, i - j);
                    double removedCost = cum[i - 1] - cum[j];

                    double wordCost;
                    bool isUnknown = false;
                    if (IsValid(w))
                    {
                        wordCost = _lex.Cost(w) + (w.Length == 3 && !FunctionWords.Contains(w) ? 1 : 0);
                    }
                    else if (w.Length >= 3)
                    {
                        isUnknown = true;
                        bool asOriginal = removedCost == 0 && isBoundary[j] && isBoundary[i];
                        wordCost = asOriginal ? UnkOrigBase + UnkOrigPerChar * w.Length
                                              : UnkMergeBase + UnkMergePerChar * w.Length;
                    }
                    else continue;

                    double total = best[j] + wordCost + WordPenalty + removedCost + (cutInsideToken ? InsertPenalty : 0);
                    if (total < best[i]) { best[i] = total; back[i] = j; unk[i] = unk[j] || isUnknown; }
                }
            }

            if (double.IsPositiveInfinity(best[n]))             // e.g. only 1-2 letter fragments: glue everything
                return (new List<string> { orig }, true);

            var words = new List<string>();
            for (int i = n; i > 0; i = back[i]) words.Insert(0, orig.Substring(back[i], i - back[i]));
            return (words, unk[n]);
        }

        private static string Tidy(string s)
        {
            s = Regex.Replace(s, @"\s+([,;:)])", "$1");
            s = Regex.Replace(s, @"(\()\s+", "$1");
            s = Regex.Replace(s, @"(?<=\p{L})\s*-\s*(?=\p{L})", "-");
            s = Regex.Replace(s, @"(?<=\p{L})\s+’", "’");
            return s;
        }
    }

    // old ver 2

    /// <summary>Repairs spaces inside words using the lexicon. Unsure = leave the text alone and report it.</summary>
    //public sealed class SpacingRepairer
    //{
    //    // 2-letter (and 1-letter) words we accept as real words. Everything else must be >= 3 letters.
    //    private static readonly HashSet<string> ShortWords = new(StringComparer.OrdinalIgnoreCase)
    //    {
    //        "a", "by", "of", "in", "to", "on", "at", "as", "is", "it", "an", "or", "no", "if", "be",
    //        "we", "he", "so", "do", "up", "us", "my", "dr", "di", "ke", "se", "itu", "dan"
    //    };

    //    // A short glued token (5-7 letters) is only split if one piece is one of these ("Bankof" -> Bank of).
    //    // This protects unknown proper nouns such as "Promet" from being cut into "Pro met".
    //    private static readonly HashSet<string> FunctionWords = new(StringComparer.OrdinalIgnoreCase)
    //    {
    //        "of", "the", "and", "by", "to", "in", "on", "at", "as", "is", "it", "or",
    //        "dan", "di", "ke", "se", "itu", "yang", "pada", "ini", "dengan", "atau", "bagi", "untuk", "oleh"
    //    };

    //    // token = optional punctuation + letters + optional punctuation  (digits => not a word token)
    //    private static readonly Regex TokenRx =
    //        new(@"^(?<p>[^\p{L}\p{N}\s]*)(?<c>\p{L}+)(?<s>[^\p{L}\p{N}\s]*)$", RegexOptions.Compiled);

    //    private static readonly Regex DateHbRx = new(@"(?<=\d)\s*h\s*b\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);


    //    // tuning (natural-log units)
    //    private const double WordPenalty = 1.0;  // prefer fewer words
    //    private const double RemovePenalty = 1.5;  // per original space we delete
    //    private const double InsertPenalty = 3.0;  // per new space we add inside a token

    //    private readonly Lexicon _lex;
    //    private readonly Action<string>? _onSuspect;

    //    private sealed record Tok(string Raw, string Prefix, string Core, string Suffix)
    //    {
    //        public bool IsWord => Core.Length > 0;
    //    }

    //    public SpacingRepairer(Lexicon lexicon, Action<string>? onSuspect = null)
    //    {
    //        _lex = lexicon;
    //        _onSuspect = onSuspect;      // e.g. append to Data/lexicon/suspect-lines.log for review
    //    }

    //    //private bool IsValid(string w) => _lex.Contains(w) && (w.Length >= 3 || ShortWords.Contains(w));

    //    private bool IsValid(string w) =>
    //        ShortWords.Contains(w) || (w.Length >= 3 && _lex.IsKnown(w));

    //    private static bool IsOrphan(string c) =>
    //        c.Length == 1 || (c.Length == 2 && !ShortWords.Contains(c));

    //    private static Tok Parse(string raw)
    //    {
    //        var m = TokenRx.Match(raw);
    //        return m.Success
    //            ? new Tok(raw, m.Groups["p"].Value, m.Groups["c"].Value, m.Groups["s"].Value)
    //            : new Tok(raw, "", "", "");                    // digits / punctuation / mixed: never touched
    //    }

    //    public string Repair(string line)
    //    {
    //        if (string.IsNullOrWhiteSpace(line)) return line;

    //        line = DateHbRx.Replace(line, "hb");

    //        var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToList();
    //        var output = new List<string>();

    //        for (int i = 0; i < tokens.Count;)
    //        {
    //            if (!tokens[i].IsWord) { output.Add(tokens[i].Raw); i++; continue; }

    //            // a run ends at trailing punctuation, or before a token that starts with punctuation
    //            int j = i + 1;
    //            while (j < tokens.Count && tokens[j].IsWord &&
    //                   tokens[j - 1].Suffix.Length == 0 && tokens[j].Prefix.Length == 0) j++;

    //            // inside a run, a Capital after a lowercase fragment starts a new word: "an | Al ih", "Bank | B e rl es en"
    //            int s = i;
    //            for (int k = i + 1; k <= j; k++)
    //            {
    //                if (k == j || char.IsUpper(tokens[k].Core[0]) && char.IsLower(tokens[k - 1].Core[^1]))
    //                {
    //                    output.AddRange(RepairSegment(tokens.GetRange(s, k - s)));
    //                    s = k;
    //                }
    //            }
    //            i = j;
    //        }

    //        return Tidy(string.Join(" ", output));
    //    }

    //    private List<string> RepairSegment(List<Tok> seg)
    //    {
    //        var original = seg.Select(t => t.Raw).ToList();
    //        var cores = seg.Select(t => t.Core).ToArray();

    //        bool single = cores.Length == 1;
    //        bool damaged = single
    //            ? cores[0].Length >= 5 && !_lex.Contains(cores[0])      // possibly run-together words
    //            : cores.Any(c => !IsValid(c));                           // some fragment is not a real word
    //        if (!damaged) return original;

    //        var words = Segment(cores);

    //        //if (words == null)
    //        //{
    //        //    if (!single || cores[0].Length >= 8) _onSuspect?.Invoke(string.Join(" ", original));
    //        //    return original;
    //        //}
    //        //if (words.Count == cores.Length && words.SequenceEqual(cores)) return original;

    //        //if (single)
    //        //{
    //        //    if (words.Count == 1) return original;
    //        //    if (cores[0].Length < 8 && !words.Any(w => FunctionWords.Contains(w))) return original;
    //        //}

    //        if (words == null)
    //        {
    //            // no lexicon-based split: glue the 1-2 letter orphan fragments to their neighbours
    //            var merged = MergeOrphans(cores);
    //            _onSuspect?.Invoke(string.Join(" ", original) + "   =>   " + string.Join(" ", merged));
    //            if (merged.Count == cores.Length) return original;
    //            words = merged;
    //        }
    //        else
    //        {
    //            if (words.Count == cores.Length && words.SequenceEqual(cores)) return original;

    //            if (single)
    //            {
    //                if (words.Count == 1) return original;
    //                if (cores[0].Length < 8 && !words.Any(w => FunctionWords.Contains(w))) return original;
    //            }
    //        }

    //        words[0] = seg[0].Prefix + words[0];
    //        words[^1] += seg[^1].Suffix;
    //        return words;
    //    }

    //    /// <summary>Fallback: "Tim ba lan" -> "Timbalan", "Kel im a" -> "Kelima". A fragment of 1-2 letters that is not a real short word joins its neighbours.</summary>
    //    private static List<string> MergeOrphans(string[] cores)
    //    {
    //        var result = new List<string>();
    //        string cur = cores[0];
    //        bool lastOrphan = IsOrphan(cores[0]);

    //        for (int i = 1; i < cores.Length; i++)
    //        {
    //            bool orphan = IsOrphan(cores[i]);
    //            if (lastOrphan || orphan) cur += cores[i];
    //            else { result.Add(cur); cur = cores[i]; }
    //            lastOrphan = orphan;
    //        }
    //        result.Add(cur);
    //        return result;
    //    }

    //    /// <summary>
    //    /// Best way to re-space the fragments using only lexicon words (an untouched original token of 3+ letters
    //    /// is allowed as a fallback). Original spaces are free to keep, cost to delete; new spaces cost more.
    //    /// Returns null if no acceptable split exists.
    //    /// </summary>
    //    private List<string>? Segment(string[] cores)
    //    {
    //        string orig = string.Concat(cores);
    //        string s = orig.ToLowerInvariant();
    //        int n = s.Length;

    //        var isBoundary = new bool[n + 1];     // true where an original space was
    //        var tokenOf = new int[n + 1];
    //        int pos = 0;
    //        for (int t = 0; t < cores.Length; t++)
    //        {
    //            isBoundary[pos] = true;
    //            for (int k = 0; k < cores[t].Length; k++) tokenOf[pos++] = t;
    //        }
    //        isBoundary[n] = true;

    //        var cum = new int[n + 1];             // cum[p] = inner boundaries at positions 1..p
    //        for (int p = 1; p <= n; p++) cum[p] = cum[p - 1] + (p < n && isBoundary[p] ? 1 : 0);

    //        int maxLen = Math.Max(_lex.MaxWordLength, cores.Max(c => c.Length));
    //        var best = new double[n + 1];
    //        var back = new int[n + 1];
    //        Array.Fill(best, double.NegativeInfinity);
    //        best[0] = 0;

    //        for (int i = 1; i <= n; i++)
    //        {
    //            for (int j = Math.Max(0, i - maxLen); j < i; j++)
    //            {
    //                if (double.IsNegativeInfinity(best[j])) continue;

    //                bool cutInsideToken = j > 0 && !isBoundary[j];
    //                if (cutInsideToken && IsValid(cores[tokenOf[j]])) continue;   // never break a real word

    //                int removed = cum[i - 1] - cum[j];                            // original spaces swallowed
    //                string w = s.Substring(j, i - j);

    //                double lp;
    //                if (IsValid(w)) lp = _lex.LogP(w);
    //                else if (removed == 0 && isBoundary[j] && isBoundary[i] && w.Length >= 3) lp = _lex.LogP(w); // keep unknown token as is
    //                else continue;

    //                double score = best[j] + lp - WordPenalty - removed * RemovePenalty
    //                               - (cutInsideToken ? InsertPenalty : 0);
    //                if (score > best[i]) { best[i] = score; back[i] = j; }
    //            }
    //        }

    //        if (double.IsNegativeInfinity(best[n])) return null;

    //        var words = new List<string>();
    //        for (int i = n; i > 0; i = back[i]) words.Insert(0, orig.Substring(back[i], i - back[i])); // keeps original casing
    //        return words;
    //    }

    //    private static string Tidy(string s)
    //    {
    //        s = Regex.Replace(s, @"\s+([,;:])", "$1");                 // "Promet ," -> "Promet,"
    //        s = Regex.Replace(s, @"(\()\s+", "$1");                    // "( Loteri" -> "(Loteri"
    //        s = Regex.Replace(s, @"(?<=\p{L})\s*-\s*(?=\p{L})", "-");  // "kuasa - kuasa" -> "kuasa-kuasa"
    //        s = Regex.Replace(s, @"(?<=\p{L})\s+’", "’");              // "Dato ’" -> "Dato’"
    //        return s;
    //    }
    //}



    //  Old ver 1

    ///// <summary>Repairs spaces inside words using the lexicon. Unsure = leave the text alone and report it.</summary>
    //public sealed class SpacingRepairer
    //{
    //    private static readonly HashSet<string> ShortWords = new(StringComparer.OrdinalIgnoreCase)
    //        { "by", "of", "in", "to", "on", "at", "as", "is", "it", "an", "or", "no", "di", "ke", "se", "itu", "dan" };

    //    private readonly Lexicon _lex;
    //    private readonly Action<string>? _onSuspect;

    //    public SpacingRepairer(Lexicon lexicon, Action<string>? onSuspect = null)
    //    {
    //        _lex = lexicon;
    //        _onSuspect = onSuspect;      // e.g. append to Data/lexicon/suspect-lines.log for review
    //    }

    //    public string Repair(string line)
    //    {
    //        var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    //        var output = new List<string>();

    //        for (int i = 0; i < tokens.Length;)
    //        {
    //            int j = i;
    //            while (j < tokens.Length && tokens[j].All(char.IsLetter)) j++;
    //            if (j == i) { output.Add(tokens[i++]); continue; }      // digits / punctuation: never touched

    //            var span = tokens[i..j];
    //            string joined = string.Concat(span);
    //            string lower = joined.ToLowerInvariant();

    //            bool letterSpaced = span.Any(t => t.Length == 1) ||
    //                                (span.Length == 1 && joined.Length >= 10 && !_lex.Contains(lower));
    //            bool damaged = letterSpaced || (span.Length >= 2 && span.Any(t => !_lex.Contains(t)));

    //            if (!damaged) { output.AddRange(span); i = j; continue; }

    //            List<string>? words = null;
    //            if (_lex.Contains(lower))
    //            {
    //                words = new List<string> { lower };                      // glued fragments = one known word (TAM + BAHAN)
    //            }
    //            else if (letterSpaced)
    //            {
    //                var (score, split) = Segment(lower);
    //                double original = span.Sum(t => _lex.LogP(t.ToLowerInvariant()));
    //                if (score > original && split.All(w => _lex.Contains(w) && (w.Length >= 3 || ShortWords.Contains(w))))
    //                    words = split;                                       // run-together words, complete plausible split
    //            }

    //            if (words == null) { _onSuspect?.Invoke(string.Join(" ", span)); output.AddRange(span); }
    //            else output.AddRange(words.Select(w => ApplyCase(span, w)));

    //            i = j;
    //        }

    //        return string.Join(" ", output);
    //    }

    //    /// <summary>Most probable split of a string without spaces (dynamic programming over word frequencies).</summary>
    //    private (double Score, List<string> Words) Segment(string s)
    //    {
    //        var best = new double[s.Length + 1];
    //        var back = new int[s.Length + 1];
    //        for (int i = 1; i <= s.Length; i++)
    //        {
    //            best[i] = double.NegativeInfinity;
    //            for (int j = Math.Max(0, i - _lex.MaxWordLength); j < i; j++)
    //            {
    //                double score = best[j] + _lex.LogP(s.Substring(j, i - j));
    //                if (score > best[i]) { best[i] = score; back[i] = j; }
    //            }
    //        }

    //        var words = new List<string>();
    //        for (int i = s.Length; i > 0; i = back[i]) words.Insert(0, s.Substring(back[i], i - back[i]));
    //        return (best[s.Length], words);
    //    }

    //    private static string ApplyCase(string[] span, string word) =>
    //        span.All(t => t.All(char.IsUpper)) ? word.ToUpperInvariant()
    //        : char.IsUpper(span[0][0]) ? char.ToUpperInvariant(word[0]) + word[1..]
    //        : word;
    //}
}