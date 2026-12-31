using System;

namespace XMLAutoTagger.Domain.Entities.StateLegislation;

public class StateDocumentFile
{
    public Guid Id { get; set; }
    public string FileName { get; set; } = "";
    public byte[] Pdf { get; set; } = [];
    public Guid UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}

public class StateLegislationRecord
{
    public Guid Id { get; set; }
    public Guid FileId { get; set; }
    public string StateCode { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Language { get; set; } = "ENGLISH";
    public int? DocumentYear { get; set; }
    public string Number { get; set; } = "";
    public string Title { get; set; } = "";
    public string XmlName { get; set; } = "";
    public string XmlContent { get; set; } = "";
    public string Warnings { get; set; } = "";
    public string Status { get; set; } = "NEEDS_REVIEW";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeletedAt { get; set; }
    public int Revision { get; set; } = 1;

    public StateDocumentFile? File { get; set; }
}

public class StatePreamble
{
    public Guid LegislationId { get; set; }
    public string Content { get; set; } = "";
}

public class StateAmendment
{
    public Guid LegislationId { get; set; }
    public string? PrincipalNumber { get; set; }
    public string? PrincipalTitle { get; set; }
    public string? PrincipalReference { get; set; }
}

public class StateSubsidiary
{
    public Guid LegislationId { get; set; }
    public string? ParentReference { get; set; }
}

public class StateSection
{
    public Guid LegislationId { get; set; }
    public int Ordinal { get; set; }
    public string? Number { get; set; }
    public string? Title { get; set; }
    public string Content { get; set; } = "";
}

public class StateParagraph
{
    public Guid LegislationId { get; set; }
    public int SectionOrdinal { get; set; }
    public int Ordinal { get; set; }
    public string Content { get; set; } = "";
}

public class StateSchedule
{
    public Guid LegislationId { get; set; }
    public int Ordinal { get; set; }
    public string Content { get; set; } = "";
}

public class StateScheduleTable
{
    public Guid LegislationId { get; set; }
    public int ScheduleOrdinal { get; set; }
    public int Ordinal { get; set; }
    public string Content { get; set; } = "";
}

public class StateReviewHistory
{
    public Guid LegislationId { get; set; }
    public int Revision { get; set; }
    public Guid ActorId { get; set; }
    public string Action { get; set; } = "";
    public string Note { get; set; } = "";
    public string PreviousTitle { get; set; } = "";
    public string NewTitle { get; set; } = "";
    public DateTime ReviewedAt { get; set; } = DateTime.UtcNow;
}
