namespace LegalXml.Contracts;

/// <summary>
/// State Legislation taxonomy codes wired to the dropdown. Kept in Contracts so
/// both the routing factory and the parsers agree on a single source of truth.
/// </summary>
public static class TaxonomyCodes
{
    /// <summary>State Enactment (principal enactments) -&gt; StateEnactmentParser.</summary>
    public const string StateEnactment = "STATE.1";

    /// <summary>Amending State Enactment -&gt; StateEnactmentAmendmentParser.</summary>
    public const string StateAmendingEnactment = "STATE.2";

    /// <summary>State Subsidiary legislation (by-laws, P.U.) -&gt; StateSubsidiaryParser.</summary>
    public const string StateSubsidiary = "STATE.4";
}
