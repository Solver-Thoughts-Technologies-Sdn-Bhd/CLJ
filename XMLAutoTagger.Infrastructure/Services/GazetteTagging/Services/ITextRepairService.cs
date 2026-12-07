namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    public interface ITextRepairService
    {
        /// <summary>Normalizes whitespace and repairs broken / glued words in one line of text.</summary>
        string Repair(string text);

        /// <summary>Number of words in the loaded lexicon (0 means the files did not load).</summary>
        int LexiconWordCount { get; }

        /// <summary>Lines where an unknown word was guessed ("original =&gt; result"). Use it to grow domain.tsv.</summary>
        IReadOnlyCollection<string> GetSuspectLines();

        /// <summary>Writes the suspect lines to suspect-lines.log and clears them.</summary>
        void FlushSuspectLog();
    }
}
