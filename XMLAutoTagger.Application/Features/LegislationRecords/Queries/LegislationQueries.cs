using System;
using System.Collections.Generic;
using MediatR;

namespace XMLAutoTagger.Application.Features.LegislationRecords.Queries
{
    public sealed record GetLegislationLookupsQuery : IRequest<LegislationLookupsDto>;

    public sealed record SearchLegislationRecordsQuery(LegislationRecordFilter Filter) : IRequest<List<LegislationRecordSummaryDto>>;

    public sealed record GetLegislationRecordByIdQuery(Guid LegislationId) : IRequest<LegislationRecordDetailDto?>;

    public sealed record GenerateLegislationXmlQuery(Guid LegislationId) : IRequest<string?>;

    public sealed record GetStoredLegislationPdfQuery(Guid LegislationId) : IRequest<(byte[] Bytes, string FileName)?>;

    public sealed record GetUserDashboardQuery(
        Guid CurrentUserId,
        string CurrentUserName,
        string CurrentUserRole,
        bool CanViewAllUsers) : IRequest<UserDashboardDto>;

    public sealed record GetMySectionsQuery(Guid CurrentUserId, string? Query = null, int Limit = 200) : IRequest<List<MySectionSummaryDto>>;
}
