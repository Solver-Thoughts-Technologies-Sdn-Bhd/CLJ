using System.Text.RegularExpressions;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

public enum BuildMode { Section, Schedule }

/// <summary>
/// Turns lines of legal text into the reference XML block structure:
///   (1) -> &lt;p&gt;;  (a) -> blockquote/&lt;p&gt;&lt;i&gt;(a)&lt;/i&gt;;  (i) -> nested blockquote;  (a) again -> deeper blockquote;
///   "term" -> DEFINITION/TERM.
/// </summary>
public sealed class BlockBuilder
{
    private enum K { Num = 0, L1 = 1, Roman = 2, L2 = 3 }

    private static readonly Regex LabelRx = new(@"^\(([0-9]+[A-Za-z]?|[A-Za-z]{1,4})\)$", RegexOptions.Compiled);
    private static readonly Regex DotNumRx = new(@"^(\d+)([a-z]{0,2})\.$", RegexOptions.Compiled);

    private readonly BuildMode _mode;
    private readonly bool _defs;
    private readonly ConversionOptions _o;
    private readonly List<XElement> _root = new();
    private readonly List<XElement> _quotes = new();
    private readonly List<XElement> _defQuotes = new();
    private readonly List<K> _chain = new();
    private readonly string?[] _last = new string?[4];
    private XElement? _def, _para;
    private string _prev = "";
    private int _lastDot;
    private bool _numAtRoot;

    private BlockBuilder(BuildMode mode, bool definitions, ConversionOptions o) { _mode = mode; _defs = definitions; _o = o; }

    public static List<XElement> Build(IEnumerable<BodyLine> lines, BuildMode mode, bool definitions, ConversionOptions o)
    {
        var b = new BlockBuilder(mode, definitions, o);
        foreach (var l in lines) b.Add(l);
        return b._root;
    }

    // ---------------------------------------------------------------- line handling
    private void Add(BodyLine bl)
    {
        var text = bl.Text.Trim();
        if (text.Length == 0) return;
        var line = bl.Line; int skip = bl.Skip;

        // schedule sub-headings (bold, or short italic centred line)
        if (_mode == BuildMode.Schedule && skip == 0 && !LabelRx.IsMatch(line.Words[0].Text) && !DotNumRx.IsMatch(line.Words[0].Text))
        {
            if (line.AllBold && text.Length < 90) { CloseQuotes(); _root.Add(new XElement("p", new XElement("b", Normalizer.Dash(text)))); Reset(text); return; }
            if (line.AllItalic && text.Length < 90 && !Regex.IsMatch(text, @"[.;:,—]$") && !text.StartsWith("(") && line.GapBefore >= 0.4)
            { CloseQuotes(); _root.Add(new XElement("p", new XAttribute("align", "center"), new XElement("i", Normalizer.Dash(text)))); Reset(text); return; }
        }

        // schedule paragraph "1. text"
        if (_mode == BuildMode.Schedule && skip == 0 && DotNumRx.IsMatch(line.Words[0].Text))
        {
            var m = DotNumRx.Match(line.Words[0].Text);
            int n = int.Parse(m.Groups[1].Value);
            if (n == _lastDot + 1 || n == 1 || m.Groups[2].Length > 0)
            {
                _lastDot = n; CloseQuotes(); _chain.Clear(); _last[0] = null;
                var rest = line.HtmlFrom(1);
                var p = new XElement("p", new XText(line.Words[0].Text + " "));
                _numAtRoot = line.Words.Count > 1 && Regex.IsMatch(line.Words[1].Text, @"^\(1\)$");
                var quoted = Regex.Match(rest, "^(.*?)\"([^\"<]+)\"(\\s+means.*)$");
                if (_defs && quoted.Success && quoted.Groups[1].Value.Length < 40)
                {
                    p.Add(Inline.Nodes(quoted.Groups[1].Value));
                    p.Add(new XElement("TERM", "\"" + quoted.Groups[2].Value + "\""));
                    p.Add(Inline.Nodes(quoted.Groups[3].Value));
                    _root.Add(new XElement("DEFINITION", p));
                }
                else { p.Add(Inline.Nodes(rest)); _root.Add(p); }
                _para = p; _prev = text; return;
            }
        }

        // labelled item
        if (line.Words.Count > skip && LabelRx.IsMatch(line.Words[skip].Text))
        {
            var label = LabelRx.Match(line.Words[skip].Text).Groups[1].Value;
            if (Classify(label, out var kind))
            {
                AddLabelled(kind, label, line.HtmlFrom(skip + 1), text);
                return;
            }
        }

        // definition start
        if (_defs && text.StartsWith("\"") && Regex.IsMatch(bl.Html, "^\"[^\"]+\""))
        {
            var m = Regex.Match(bl.Html, "^\"([^\"]+)\"(.*)$");
            StartDefinition(m.Groups[1].Value, m.Groups[2].Value);
            _prev = text; return;
        }

        // repealed / deleted marker
        if (Regex.IsMatch(text, @"^\((Repealed|Deleted)"))
        {
            CloseQuotes();
            var html = bl.Html; if (!html.StartsWith("<i>")) html = "<i>" + html + "</i>";
            var p = new XElement("p", Inline.Nodes(html)); _root.Add(p); _para = p; _prev = text; return;
        }

        // continuation vs new paragraph
        if (_para != null && !StartsNewParagraph(bl, text))
        {
            _para.Add(new XText(" ")); _para.Add(Inline.Nodes(bl.Html)); _prev = text; return;
        }
        CloseQuotes();
        var np = new XElement("p", Inline.Nodes(bl.Html));
        _root.Add(np); _para = np; _prev = text;
    }

    private bool StartsNewParagraph(BodyLine bl, string t)
    {
        bool gap = bl.Line.GapBefore >= _o.ParagraphGapFactor;
        if (_def != null && !gap) return false;
        if (Regex.IsMatch(t, @"^(Provided\b|And provided\b)")) return true;
        if (gap) return true;
        if (Regex.IsMatch(_prev, @"[.:—]$") && char.IsUpper(t[0])) return true;
        return false;
    }

    private void Reset(string t) { _para = null; _prev = t; }

    // ---------------------------------------------------------------- labels
    private bool Classify(string label, out K kind)
    {
        kind = K.Num;
        if (char.IsDigit(label[0])) return FollowsNum(_last[0], label);

        var l = label.ToLowerInvariant();
        int rv = Roman(l);
        bool deep = _chain.Count > 0 && (_chain[^1] == K.Roman || _chain[^1] == K.L2);
        bool ambiguous = l is "i" or "v" or "x";

        if (rv > 0 && !ambiguous && FollowsRoman(_last[2], rv)) { kind = K.Roman; return true; }
        bool l1 = FollowsLetter(_last[1], l), l2 = FollowsLetter(_last[3], l);
        if (ambiguous)
        {
            if (l1 && _last[1] != null) { kind = K.L1; return true; }
            if (FollowsRoman(_last[2], rv)) { kind = K.Roman; return true; }
        }
        if (l1 && l2) { kind = deep ? K.L2 : K.L1; return true; }
        if (l2 && deep) { kind = K.L2; return true; }
        if (l1) { kind = K.L1; return true; }
        if (l2) { kind = K.L2; return true; }
        return false;
    }

    private static bool FollowsNum(string? prev, string label)
    {
        var m = Regex.Match(label, @"^(\d+)([A-Za-z]?)$"); if (!m.Success) return false;
        int n = int.Parse(m.Groups[1].Value); string suf = m.Groups[2].Value.ToUpperInvariant();
        if (prev == null) return n == 1 && suf == "";
        var p = Regex.Match(prev, @"^(\d+)([A-Za-z]?)$"); int pn = int.Parse(p.Groups[1].Value); string ps = p.Groups[2].Value.ToUpperInvariant();
        if (suf == "") return n == pn + 1;
        return n == pn && string.CompareOrdinal(suf, ps) > 0 || n == pn + 1;
    }

    private static bool FollowsLetter(string? prev, string l)
    {
        if (!Regex.IsMatch(l, "^[a-z]{1,2}$")) return false;
        if (prev == null) return l == "a";
        if (prev.Length == 1)
            return (prev[0] < 'z' && l == ((char)(prev[0] + 1)).ToString()) || l == prev + "a";
        return (l.Length == 2 && l[0] == prev[0] && l[1] == prev[1] + 1) ||
               (l.Length == 1 && prev[0] < 'z' && l[0] == prev[0] + 1) ||
               (l.Length == 2 && l[0] == prev[0] + 1 && l[1] == 'a');
    }

    private static bool FollowsRoman(string? prev, int v) => v > 0 && (prev == null ? v == 1 : Roman(prev) + 1 == v);

    private static int Roman(string s)
    {
        if (!Regex.IsMatch(s, "^(x{0,2})(ix|iv|v?i{0,3})$") || s.Length == 0) return 0;
        var map = new Dictionary<char, int> { ['i'] = 1, ['v'] = 5, ['x'] = 10 };
        int tot = 0;
        for (int i = 0; i < s.Length; i++)
        {
            int c = map[s[i]]; int nx = i + 1 < s.Length ? map[s[i + 1]] : 0;
            tot += c < nx ? -c : c;
        }
        return tot;
    }

    private void AddLabelled(K kind, string label, string html, string text)
    {
        // maintain chain
        while (_chain.Count > 0 && _chain[^1] >= kind) _chain.RemoveAt(_chain.Count - 1);
        _chain.Add(kind);
        for (int k = (int)kind + 1; k < 4; k++) _last[k] = null;
        _last[(int)kind] = label;

        bool numAtRoot = kind == K.Num && (_mode == BuildMode.Section || _numAtRoot);
        int depth = numAtRoot ? 0 : (_mode == BuildMode.Section ? _chain.Count(c => c != K.Num) : _chain.Count);
        if (kind == K.Num && !numAtRoot) depth = 1;

        var lab = kind switch
        {
            K.Num => "(" + label.ToUpperInvariant() + ")",
            _ => "(" + label + ")"
        };
        var p = new XElement("p");
        if (kind == K.L1 || kind == K.L2) p.Add(new XElement("i", lab)); else p.Add(new XText(lab));
        if (html.Length > 0) { p.Add(new XText(" ")); p.Add(Inline.Nodes(html)); }

        if (depth == 0) { CloseQuotes(keepNum: true); _root.Add(p); }
        else Host(depth).Add(p);
        _para = p; _prev = text;
    }

    private XElement Host(int depth)
    {
        var quotes = _def == null ? _quotes : _defQuotes;
        while (quotes.Count > depth) quotes.RemoveAt(quotes.Count - 1);
        while (quotes.Count < depth)
        {
            var q = new XElement("blockquote");
            if (quotes.Count == 0) { if (_def == null) _root.Add(q); else _def.Add(q); }
            else quotes[^1].Add(q);
            quotes.Add(q);
        }
        return quotes[^1];
    }

    private void CloseQuotes(bool keepNum = false)
    {
        _quotes.Clear(); _defQuotes.Clear(); _def = null;
        _chain.RemoveAll(c => !(keepNum && c == K.Num));
        _last[1] = _last[2] = _last[3] = null;
        if (!keepNum) _last[0] = _mode == BuildMode.Section ? _last[0] : _last[0];
    }

    private void StartDefinition(string term, string restHtml)
    {
        _chain.Clear(); _last[1] = _last[2] = _last[3] = null; _defQuotes.Clear(); _def = null;
        bool inQuote = _mode == BuildMode.Section || _prev.EndsWith("—") || _quotes.Count > 0;
        XElement parent;
        if (inQuote)
        {
            if (_quotes.Count == 0) { var q = new XElement("blockquote"); _root.Add(q); _quotes.Add(q); }
            while (_quotes.Count > 1) _quotes.RemoveAt(_quotes.Count - 1);
            parent = _quotes[0];
        }
        else parent = new XElement("tmp");

        var p = new XElement("p", new XElement("TERM", "\"" + term + "\""), Inline.Nodes(restHtml));
        var def = new XElement("DEFINITION", p);
        if (inQuote) parent.Add(def); else _root.Add(def);
        _def = def; _para = p;
    }
}
