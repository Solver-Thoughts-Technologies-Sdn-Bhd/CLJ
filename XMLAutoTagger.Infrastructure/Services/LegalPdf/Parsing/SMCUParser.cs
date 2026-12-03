using Microsoft.Extensions.Logging;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Parsing;

/// <summary>SMCU metadata rules remain a placeholder; physical-page table extraction is implemented independently of the existing publication formatter.</summary>
public sealed class SMCUParser(ILogger<SMCUParser>? logger=null):CaseParserBase(logger) {
 /// <summary>Extract physical table fragments from raw PDF into the separate Pages/Page export.</summary>
 public XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables.PageAwareTableResult ParsePageTables(byte[] pdf,CancellationToken cancellationToken=default)
  =>new XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables.PageAwareTableExtractionService().Extract(pdf,cancellationToken);
 public override string FileType=>"SMCU";
 protected override CaseRuleMetadata Extract(CaseTextDocument document,List<string> warnings,CancellationToken cancellationToken) {
  warnings.Add("SMCU: new metadata-rule plugin is a placeholder pending supplied rules. Existing SMCU conversion/publication behavior is retained.");
  return new(){IsPlaceholder=true};
 }
}
