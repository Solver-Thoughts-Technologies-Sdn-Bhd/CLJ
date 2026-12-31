using System.Xml.Linq;
using XMLAutoTagger.Domain.Entities.StateLegislation;
using XMLAutoTagger.Infrastructure.Persistence;

namespace XMLAutoTagger.Infrastructure.Services.StateLegislation;

public static class StateArchive
{
    public static async Task SaveAsync(ApplicationDbContext context, IReadOnlyList<StateDocument> documents,
        string source, byte[] pdf, Guid user, CancellationToken ct)
    {
        if (documents.Count == 0 || user == Guid.Empty) throw new InvalidDataException("Missing documents or user.");
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var fileId = Guid.NewGuid();
        context.StateDocumentFiles.Add(new StateDocumentFile
        {
            Id = fileId,
            FileName = source,
            Pdf = pdf,
            UploadedBy = user,
            UploadedAt = DateTime.UtcNow
        });

        foreach (var item in documents)
        {
            var id = Guid.NewGuid();
            var doc = item.Document;
            var leg = item.Legislation;
            var warnings = string.Join("\n", doc.Warnings);

            context.StateLegislationRecords.Add(new StateLegislationRecord
            {
                Id = id,
                FileId = fileId,
                StateCode = item.Code,
                Kind = item.Kind,
                Language = item.Language,
                DocumentYear = item.Year,
                Number = doc.Number,
                Title = doc.Title,
                XmlName = doc.FileName,
                XmlContent = doc.Xml,
                Warnings = warnings,
                Status = "NEEDS_REVIEW",
                CreatedAt = DateTime.UtcNow,
                Revision = 1
            });

            if (leg.Element("PREAMBLE") is XElement preamble)
            {
                context.StatePreambles.Add(new StatePreamble
                {
                    LegislationId = id,
                    Content = preamble.ToString()
                });
            }

            string Field(string name) => leg.Element(name)?.Value ?? "";
            if (item.Kind == "STATEAMENDING")
            {
                context.StateAmendments.Add(new StateAmendment
                {
                    LegislationId = id,
                    PrincipalNumber = Field("PRINCIPALACTNO"),
                    PrincipalTitle = Field("PRINCIPALACTTITLE"),
                    PrincipalReference = Field("PRINCIPALACTDFN")
                });
            }

            if (item.Kind == "STATESUBSIDIARY")
            {
                context.StateSubsidiaries.Add(new StateSubsidiary
                {
                    LegislationId = id,
                    ParentReference = Field("PRINCIPALACTDFN")
                });
            }

            var scheduleNodes = leg.Elements("SCHEDULE").ToList();
            for (var si = 0; si < scheduleNodes.Count; si++)
            {
                var sch = scheduleNodes[si];
                var schOrd = si + 1;
                context.StateSchedules.Add(new StateSchedule
                {
                    LegislationId = id,
                    Ordinal = schOrd,
                    Content = sch.ToString()
                });

                var tableNodes = sch.Descendants("table").Concat(sch.Descendants("TABLE")).ToList();
                for (var ti = 0; ti < tableNodes.Count; ti++)
                {
                    context.StateScheduleTables.Add(new StateScheduleTable
                    {
                        LegislationId = id,
                        ScheduleOrdinal = schOrd,
                        Ordinal = ti + 1,
                        Content = tableNodes[ti].ToString()
                    });
                }
            }

            var sectionNodes = leg.Elements("SECTION").ToList();
            for (var index = 0; index < sectionNodes.Count; index++)
            {
                var section = sectionNodes[index];
                var secOrd = index + 1;
                context.StateSections.Add(new StateSection
                {
                    LegislationId = id,
                    Ordinal = secOrd,
                    Number = section.Descendants("SNO").FirstOrDefault()?.Value,
                    Title = section.Descendants("ST").FirstOrDefault()?.Value,
                    Content = section.ToString()
                });

                var paraNodes = section.Descendants("p").Where(p => !p.Descendants("SNO").Any()).ToList();
                for (var pi = 0; pi < paraNodes.Count; pi++)
                {
                    context.StateParagraphs.Add(new StateParagraph
                    {
                        LegislationId = id,
                        SectionOrdinal = secOrd,
                        Ordinal = pi + 1,
                        Content = paraNodes[pi].ToString()
                    });
                }
            }
        }

        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
