using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Infrastructure.Persistence;
using System.Xml.Linq;

namespace XMLAutoTagger.Infrastructure.Services.StateLegislation;

public static class StateArchive
{
    public static async Task SaveAsync(ApplicationDbContext context, IReadOnlyList<StateDocument> documents,
        string source, byte[] pdf, Guid user, CancellationToken ct)
    {
        if (documents.Count == 0 || user == Guid.Empty) throw new InvalidDataException("Missing documents or user.");
        var db = context.Database;
        await using var transaction = await db.BeginTransactionAsync(ct);
        var file = Guid.NewGuid();
        await db.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO state.document_files(id,file_name,pdf,uploaded_by)
            VALUES ({file},{source},{pdf},{user})
            """, ct);
        foreach (var item in documents)
        {
            var id = Guid.NewGuid();
            var doc = item.Document;
            var leg = item.Legislation;
            var warnings = string.Join("\n", doc.Warnings);
            await db.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO state.legislation
                (id,file_id,state_code,kind,language,document_year,number,title,xml_name,xml_content,warnings)
                VALUES ({id},{file},{item.Code},{item.Kind},{item.Language},{item.Year},
                        {doc.Number},{doc.Title},{doc.FileName},{doc.Xml},{warnings})
                """, ct);
            if (leg.Element("PREAMBLE") is XElement preamble)
                await db.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO state.preamble(legislation_id,content) VALUES ({id},{preamble.ToString()})
                    """, ct);
            string Field(string name) => leg.Element(name)?.Value ?? "";
            if (item.Kind == "STATEAMENDING")
                await db.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO state.amendment(legislation_id,principal_number,principal_title,principal_reference)
                    VALUES ({id},{Field("PRINCIPALACTNO")},{Field("PRINCIPALACTTITLE")},{Field("PRINCIPALACTDFN")})
                    """, ct);

            if (item.Kind == "STATESUBSIDIARY")
                await db.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO state.subsidiary(legislation_id,parent_reference)
                    VALUES ({id},{Field("PRINCIPALACTDFN")})
                    ON CONFLICT (legislation_id) DO NOTHING
                    """, ct);

            // Persist schedules & schedule tables when present
            var scheduleNodes = leg.Elements("SCHEDULE").ToList();
            for (var si = 0; si < scheduleNodes.Count; si++)
            {
                var sch = scheduleNodes[si];
                var schOrd = si + 1;
                await db.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO state.schedules(legislation_id,ordinal,content)
                    VALUES ({id},{schOrd},{sch.ToString()})
                    """, ct);
                var tableNodes = sch.Descendants("table").Concat(sch.Descendants("TABLE")).ToList();
                for (var ti = 0; ti < tableNodes.Count; ti++)
                {
                    await db.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO state.schedule_tables(legislation_id,schedule_ordinal,ordinal,content)
                        VALUES ({id},{schOrd},{ti + 1},{tableNodes[ti].ToString()})
                        """, ct);
                }
            }

            // Expand whole sets at once instead of issuing one command per paragraph.
            var sections = leg.Elements("SECTION").Select((section, index) => new
            {
                ordinal = index + 1,
                number = section.Descendants("SNO").FirstOrDefault()?.Value,
                title = section.Descendants("ST").FirstOrDefault()?.Value,
                content = section.ToString(),
                paragraphs = section.Descendants("p").Where(p => !p.Descendants("SNO").Any())
                    .Select(p => p.ToString())
            });
            var payload = System.Text.Json.JsonSerializer.Serialize(sections);
            await db.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO state.sections(legislation_id,ordinal,number,title,content)
                SELECT {id},ordinal,number,title,content FROM jsonb_to_recordset({payload}::jsonb)
                    AS s(ordinal int,number text,title text,content text)
                """, ct);
            await db.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO state.paragraphs(legislation_id,section_ordinal,ordinal,content)
                SELECT {id},s.ordinal,p.position,p.content FROM jsonb_to_recordset({payload}::jsonb)
                    AS s(ordinal int,paragraphs jsonb)
                CROSS JOIN LATERAL jsonb_array_elements_text(s.paragraphs) WITH ORDINALITY AS p(content,position)
                """, ct);
        }
        await transaction.CommitAsync(ct);
    }
}
