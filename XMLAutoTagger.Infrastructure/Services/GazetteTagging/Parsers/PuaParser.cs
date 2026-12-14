using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers
{
    /// <summary>
    /// PU(A) - subsidiary legislation printed as "P.U. (A) 268." (orders, rules, regulations).
    /// Validation and extraction rules come from <see cref="GazetteInstrumentParserBase"/>; this file holds what is
    /// specific to PU(A): kind letter, XML level, root names, type codes. Output sample: MY_FS_PUA_2025_268.xml
    /// </summary>
    public sealed class PuaParser : GazetteInstrumentParserBase
    {
        public PuaParser(PrincipalActRegistry registry) : base(registry, "A")
        {
        }

        public override DocumentKind Kind => DocumentKind.PuA;

        protected override string Level => "FEDERALPUA";
        protected override string RootPrefixEnglish => "MY_FS_PUA";
        protected override string RootPrefixMalay => "MY_BM_PUA";   // assumption - check against a Malay sample XML

        // TYPE codes: only ORDER = ORD is confirmed by the sample. Add e.g. ["RULES"] = "...", ["REGULATIONS"] = "..." here.
        protected override IReadOnlyDictionary<string, string> TypeCodes { get; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["ORDER"] = "ORD",
                ["PERINTAH"] = "ORD",
                ["RULES"] = "RUL",
                ["KAEDAH-KAEDAH"] = "RUL",
                ["REGULATIONS"] = "REG",
                ["PERATURAN-PERATURAN"] = "REG"
            };
    }
}
