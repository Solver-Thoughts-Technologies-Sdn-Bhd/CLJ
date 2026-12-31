using System;
using System.Collections.Generic;

namespace XMLAutoTagger.Application.Features.StateLegislation;

public sealed record StateRecordRowDto(
    Guid Id, string Code, string Kind, string Title, string Number,
    int? Year, string Language, string Status, DateTime Created, int Revision);

public sealed record StateRecordDetailDto(
    Guid Id, string Name, string Code, string Kind, string Language,
    int? Year, string Number, string Title, string Xml, string Warnings, string Note,
    string Status, int Revision, string Source);

public sealed record StateAmendmentDto(string? PrincipalNumber, string? PrincipalTitle, string? PrincipalReference);
public sealed record StateSectionDto(int Ordinal, string? Number, string? Title, string Content);
public sealed record StateParagraphDto(int SectionOrdinal, int Ordinal, string Content);
public sealed record StateScheduleDto(int Ordinal, string Content);
public sealed record StateScheduleTableDto(int ScheduleOrdinal, int Ordinal, string Content);

public sealed record StateRecordFullDto(
    StateRecordDetailDto Detail,
    string? PreambleContent,
    StateAmendmentDto? Amendment,
    string? SubsidiaryParent,
    List<StateSectionDto> Sections,
    List<StateParagraphDto> Paragraphs,
    List<StateScheduleDto> Schedules,
    List<StateScheduleTableDto> ScheduleTables);

public sealed record StateCountDto(string Key, int Count);

public sealed record StateDashboardDto(
    int TotalRecords,
    int NeedsReview,
    int Reviewed,
    int TotalSections,
    int TotalSchedules,
    List<StateCountDto> ByKind,
    List<StateCountDto> ByState,
    List<StateRecordRowDto> Recent);

public sealed record StateFileDownloadDto(byte[] Content, string FileName, string ContentType);

public sealed record StateReviewResult(bool Success, int StatusCode, string? Error = null);
