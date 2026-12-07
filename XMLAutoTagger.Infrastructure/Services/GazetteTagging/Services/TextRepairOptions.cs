namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    /// <summary>Settings for the text repair service. Bind from appsettings.json ("TextRepair") or set in code.</summary>
    public sealed class TextRepairOptions
    {
        /// <summary>Folder that holds the .tsv lexicon files.</summary>
        public string LexiconFolder { get; set; } = Path.Combine(AppContext.BaseDirectory, "Data", "lexicon");

        /// <summary>General word lists, loaded with weight 1. Missing files are skipped with a warning.</summary>
        public string[] LexiconFiles { get; set; } = { "english.tsv", "malay.tsv" };

        /// <summary>Optional domain list (legal / gazette words), loaded with DomainWeight.</summary>
        public string DomainFile { get; set; } = "domain.tsv";
        public double DomainWeight { get; set; } = 20;

        /// <summary>Extra words to pin (names, terms) on top of the built-in gazette terms.</summary>
        public string[] ExtraWords { get; set; } = Array.Empty<string>();

        /// <summary>Write lines that contained unknown words to suspect-lines.log in LexiconFolder.</summary>
        public bool WriteSuspectLog { get; set; } = true;
    }
}
