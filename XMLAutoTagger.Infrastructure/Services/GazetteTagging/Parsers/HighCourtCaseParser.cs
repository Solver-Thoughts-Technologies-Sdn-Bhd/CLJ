using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers
{
    /// <summary>
    /// High Court cases - PLACEHOLDER. It is registered so the option appears in the selection list, but it cannot run yet.
    /// To build it: implement IDocumentParser here (Validate + Parse) instead of deriving from NotImplementedParserBase.
    /// </summary>
    public sealed class HighCourtCaseParser : NotImplementedParserBase
    {
        public override DocumentKind Kind => DocumentKind.HighCourtCase;
    }
}
