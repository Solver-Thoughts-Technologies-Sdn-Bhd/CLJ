using System;
using MediatR;

namespace XMLAutoTagger.Application.Features.LegislationRecords.Commands
{
    public sealed record SavePrincipalActFromXmlCommand(SavePrincipalActFromXmlRequest Request) : IRequest<SavePrincipalActResult>;

    public sealed record UpdateLegislationMetadataCommand(Guid LegislationId, UpdateLegislationMetadataRequest Request) : IRequest<bool>;

    public sealed record UpdateLegislationSectionCommand(Guid LegislationId, Guid SectionId, UpdateSectionRequest Request) : IRequest<bool>;

    public sealed record UpsertLegislationPreambleCommand(Guid LegislationId, UpsertPreambleRequest Request) : IRequest<Guid>;

    public sealed record DeleteLegislationRecordCommand(Guid LegislationId, Guid DeletedBy) : IRequest<bool>;

    public sealed record CreateActSubjectCommand(CreateActSubjectRequest Request) : IRequest<ActSubjectDto>;
}
