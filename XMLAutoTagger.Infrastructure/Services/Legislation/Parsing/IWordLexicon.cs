namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

/// <summary>Answers "is this a real word?" for English, Bahasa Malaysia and legal terms.</summary>
public interface IWordLexicon
{
    bool IsWord(string word);
    /// <summary>Number of dictionaries / word lists loaded (0 = repair disabled in practice).</summary>
    int Sources { get; }
}
