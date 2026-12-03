namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Parsing;

/// <summary>Explicit publication-family selection; unknown families retain the legacy conversion path.</summary>
public sealed class CaseParserRegistry {
 private readonly IReadOnlyDictionary<string,ICaseParser> parsers;
 public CaseParserRegistry(IEnumerable<ICaseParser>? registered=null) {
  parsers=(registered??new ICaseParser[]{new CLJUParser(),new ILRUParser(),new SMCUParser()}).ToDictionary(p=>p.FileType,StringComparer.OrdinalIgnoreCase);
 }
 public ICaseParser? Find(string documentId) => parsers.GetValueOrDefault(documentId.Split('_')[0]);
 public CaseRuleMetadata? Parse(CaseTextDocument document,CancellationToken cancellationToken=default)=>Find(document.DocumentId)?.ParseDocument(document,cancellationToken);
}
