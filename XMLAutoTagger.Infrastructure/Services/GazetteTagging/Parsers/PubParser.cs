using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers
{
    /// <summary>
    /// PU(B) - gazette notices printed as "P.U. (B) 123.".
    /// Built from the PU(A) rules (same gazette layout, only the kind letter differs). There is no PU(B) sample yet, so
    /// treat everything below as a template: when a real PU(B) PDF + XML are available, change the values here, or
    /// override Validate / the other virtual members of <see cref="GazetteInstrumentParserBase"/> for PU(B)-only rules.
    /// </summary>
    public sealed class PubParser : GazetteInstrumentParserBase
    {
        public PubParser(PrincipalActRegistry registry) : base(registry, "B")
        {
        }

        public override DocumentKind Kind => DocumentKind.PuB;

        protected override string Level => "FEDERALPUB";
        protected override string RootPrefixEnglish => "MY_FS_PUB";
        protected override string RootPrefixMalay => "MY_BM_PUB";   // assumption

        // TYPE codes for PU(B): not known yet. ORDER = ORD is carried over from PU(A); add the real ones here.
        protected override IReadOnlyDictionary<string, string> TypeCodes { get; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["ORDER"] = "ORD",
                ["PERINTAH"] = "ORD"
            };
    }
}
