namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    public enum DocumentCategory
    {
        Acts,
        CaseLaw
    }

    /// <summary>
    /// Every kind of file the user can choose. To add a kind: add it here, add one line to <see cref="DocumentCatalog.All"/>,
    /// and create a parser class for it (Parsers/*.cs) - nothing else has to change.
    /// </summary>
    public enum DocumentKind
    {
        // ---- Acts ----
        PrincipalAct,
        PuA,
        PuB,
        AmendingAct,
        StateEnactment,

        // ---- Case law ----
        CLJU,
        ILRU,
        SMCU
    }

    /// <summary>One entry of the selection lists. <see cref="Rules"/> is shown to the user as the checks that will be applied.</summary>
    public sealed record DocumentKindInfo(DocumentKind Kind, DocumentCategory Category, string Label, string Rules);

    /// <summary>Single source of truth for the two selection lists (category, then type) and for the parser lookup.</summary>
    public static class DocumentCatalog
    {
        public static IReadOnlyList<DocumentKindInfo> All { get; } = new List<DocumentKindInfo>
        {
            new(DocumentKind.PrincipalAct, DocumentCategory.Acts, "Principal Act",
                "Principal Act (Laws of Malaysia Act PDF to XML). Extracts front matter, preamble, amendment list, parts/subparts, sections, notes, and schedules. Output: MY_FS_ACT_{year}_{number}."),

            new(DocumentKind.PuA, DocumentCategory.Acts, "PU(A)",
                "Subsidiary legislation printed as \"P.U. (A) nnn.\" (Malay version, then English version, per instrument). " +
                "Checked: P.U. (A) headings present (and not P.U. (B)), the preamble of the selected language (\"In exercise of the powers...\" / " +
                "\"Pada menjalankan kuasa...\"), the gazette date on the cover, numbered sections, well-formed XML. Output: MY_FS_PUA_{year}_{number}."),

            new(DocumentKind.PuB, DocumentCategory.Acts, "PU(B)",
                "Gazette notices printed as \"P.U. (B) nnn.\". Same checks as PU(A) but for P.U. (B) headings. " +
                "Output: MY_FS_PUB_{year}_{number}. Based on the PU(A) rules - verify against a real PU(B) sample."),

            new(DocumentKind.AmendingAct, DocumentCategory.Acts, "Amending",
                "Amending enactments (state layout \"Enactment A88\" / \"Enakmen A88\") and Federal Amending Acts (\"Act A1633\" / \"Akta A1633\" with include/delete/substitute tagging). " +
                "Checked: enactment/act header present, preamble, numbered sections, well-formed XML. Output: MY_{state}E_SOB_{year}_{number} or MY_FS_ACT_{year}_A{number}."),

            new(DocumentKind.StateEnactment, DocumentCategory.Acts, "State Enactment (SOA)",
                "Principal State Enactments (\"Enactment 21\" / \"Enakmen 21\"). Extracts cover, preamble, numbered sections, and schedules. Output: MY_{state}{E|M}_SOA_{year}_{number}."),

            new(DocumentKind.CLJU, DocumentCategory.CaseLaw, "CLJU (Superior Courts)",
                "Current Law Journal Unreported (Federal Court, Court of Appeal, High Court). Extracts case number, parties, title, coram/judge, counsel, tables, and judgment XML."),

            new(DocumentKind.ILRU, DocumentCategory.CaseLaw, "ILRU (Industrial Court)",
                "Industrial Law Reports Unreported (Industrial Court Awards). Extracts award number, case/kes number, parties, chairman/pengerusi, and judgment XML."),

            new(DocumentKind.SMCU, DocumentCategory.CaseLaw, "SMCU (Sessions / Magistrates)",
                "Subordinate & Magistrates' Court Unreported (criminal/civil judgments & physical-page tables). Extracts metadata, tables, and publication XML.")
        };

        public static DocumentKindInfo Get(DocumentKind kind) => All.First(k => k.Kind == kind);

        public static IEnumerable<DocumentKindInfo> For(DocumentCategory category) => All.Where(k => k.Category == category);

        public static string CategoryLabel(DocumentCategory category) => category switch
        {
            DocumentCategory.Acts => "Acts",
            DocumentCategory.CaseLaw => "Case Law",
            _ => category.ToString()
        };
    }
}
