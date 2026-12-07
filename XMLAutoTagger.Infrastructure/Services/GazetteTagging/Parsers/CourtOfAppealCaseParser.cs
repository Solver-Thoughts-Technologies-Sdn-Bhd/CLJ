using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers
{
    /// <summary>
    /// Court of Appeal cases - PLACEHOLDER. It is registered so the option appears in the selection list, but it cannot run yet.
    /// To build it: implement IDocumentParser here (Validate + Parse) instead of deriving from NotImplementedParserBase.
    /// </summary>
    public sealed class CourtOfAppealCaseParser : NotImplementedParserBase
    {
        public override DocumentKind Kind => DocumentKind.CourtOfAppealCase;
    }
}
