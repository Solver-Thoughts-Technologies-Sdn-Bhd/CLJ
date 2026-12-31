using System;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MediatR;
using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Domain.Entities.StateLegislation;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.StateLegislation.Commands;

public sealed record SaveStateReviewCommand(
    Guid Id, int Revision, Guid ActorId, string Decision, string? Title,
    string? Number, int? Year, string? Note,
    string? PrincipalNumber, string? PrincipalTitle, string? PrincipalReference) : IRequest<StateReviewResult>;

public class SaveStateReviewCommandHandler(IApplicationDbContext context)
    : IRequestHandler<SaveStateReviewCommand, StateReviewResult>
{
    public async Task<StateReviewResult> Handle(SaveStateReviewCommand cmd, CancellationToken ct)
    {
        if (cmd.Decision is not ("SAVE" or "REVIEWED" or "NEEDS_REVIEW" or "DELETE") || cmd.Note?.Length > 4000)
            return new StateReviewResult(false, 400, "Invalid decision or note.");

        var leg = await context.StateLegislationRecords
            .FirstOrDefaultAsync(l => l.Id == cmd.Id && l.Revision == cmd.Revision && l.DeletedAt == null, ct);

        if (leg is null)
            return new StateReviewResult(false, 409, "Record changed. Refresh before reviewing again.");

        var root = XElement.Parse(leg.XmlContent, LoadOptions.PreserveWhitespace);
        var titleElement = root.Element("LEGISLATION")?.Element("TITLE");
        var originalTitle = titleElement?.Value ?? "";
        var newTitle = cmd.Decision == "DELETE" ? originalTitle : (cmd.Title?.Trim() ?? "");

        if (newTitle.Length > 2000 || (cmd.Decision == "REVIEWED" && newTitle.Length == 0))
            return new StateReviewResult(false, 400, "Enter a title of up to 2000 characters before marking reviewed.");

        if (titleElement != null && cmd.Decision != "DELETE")
            titleElement.Value = newTitle;

        var newXml = originalTitle == newTitle ? leg.XmlContent : root.ToString(SaveOptions.DisableFormatting);

        leg.Revision += 1;
        leg.Title = newTitle;
        if (!string.IsNullOrWhiteSpace(cmd.Number))
            leg.Number = cmd.Number.Trim();
        if (cmd.Year.HasValue)
            leg.DocumentYear = cmd.Year.Value;
        leg.XmlContent = newXml;
        if (cmd.Decision is "REVIEWED" or "NEEDS_REVIEW")
            leg.Status = cmd.Decision;
        if (cmd.Decision == "DELETE")
            leg.DeletedAt = DateTime.UtcNow;

        context.StateReviewHistories.Add(new StateReviewHistory
        {
            LegislationId = leg.Id,
            Revision = leg.Revision,
            ActorId = cmd.ActorId,
            Action = cmd.Decision,
            Note = cmd.Note ?? "",
            PreviousTitle = originalTitle,
            NewTitle = newTitle,
            ReviewedAt = DateTime.UtcNow
        });

        if (cmd.Decision != "DELETE" && (cmd.PrincipalNumber != null || cmd.PrincipalTitle != null || cmd.PrincipalReference != null))
        {
            var amendment = await context.StateAmendments.FirstOrDefaultAsync(a => a.LegislationId == cmd.Id, ct);
            if (amendment != null)
            {
                if (cmd.PrincipalNumber != null) amendment.PrincipalNumber = cmd.PrincipalNumber.Trim();
                if (cmd.PrincipalTitle != null) amendment.PrincipalTitle = cmd.PrincipalTitle.Trim();
                if (cmd.PrincipalReference != null) amendment.PrincipalReference = cmd.PrincipalReference.Trim();
            }
        }

        await context.SaveChangesAsync(ct);
        return new StateReviewResult(true, 200);
    }
}

public sealed record SaveStatePreambleCommand(Guid Id, string? Content) : IRequest<bool>;

public class SaveStatePreambleCommandHandler(IApplicationDbContext context)
    : IRequestHandler<SaveStatePreambleCommand, bool>
{
    public async Task<bool> Handle(SaveStatePreambleCommand cmd, CancellationToken ct)
    {
        var val = cmd.Content ?? "";
        var existing = await context.StatePreambles.FirstOrDefaultAsync(p => p.LegislationId == cmd.Id, ct);
        if (existing is null)
            context.StatePreambles.Add(new StatePreamble { LegislationId = cmd.Id, Content = val });
        else
            existing.Content = val;

        await context.SaveChangesAsync(ct);
        return true;
    }
}

public sealed record SaveStateSectionCommand(Guid Id, int Ordinal, string? Number, string? Title, string? Content) : IRequest<bool>;

public class SaveStateSectionCommandHandler(IApplicationDbContext context)
    : IRequestHandler<SaveStateSectionCommand, bool>
{
    public async Task<bool> Handle(SaveStateSectionCommand cmd, CancellationToken ct)
    {
        var sec = await context.StateSections
            .FirstOrDefaultAsync(s => s.LegislationId == cmd.Id && s.Ordinal == cmd.Ordinal, ct);
        if (sec is null) return false;

        sec.Number = cmd.Number?.Trim() ?? "";
        sec.Title = cmd.Title?.Trim() ?? "";
        sec.Content = cmd.Content ?? "";

        await context.SaveChangesAsync(ct);
        return true;
    }
}
