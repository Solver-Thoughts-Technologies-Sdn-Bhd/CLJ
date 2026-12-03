namespace XMLAutoTagger.Infrastructure.Services.Legislation.Models;

/// <summary>Values required by the target XML that are not in the PDF text.</summary>
public sealed class LegislationMetadata
{
    public string CountryCode { get; set; } = "MY";
    public string Country { get; set; } = "MALAYSIA";
    public string LevelCode { get; set; } = "FS";
    public string Kind { get; set; } = "ACT";
    public int Year { get; set; } = 2020;
    //must be get from the act pdf
    public string Number { get; set; } = "828";
    public string Level { get; set; } = "FEDERALPRINCIPAL";
    public string WebsiteList { get; set; } = "LAW,PRIME";
    public string Subject { get; set; } = "LAND LAW";
    public string Language { get; set; } = "ENGLISH";
    public string DocumentId => $"{CountryCode}_{LevelCode}_{Kind}_{Year}_{Number}";
}
