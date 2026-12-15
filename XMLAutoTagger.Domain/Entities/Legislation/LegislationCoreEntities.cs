using System;
using System.Collections.Generic;
using XMLAutoTagger.Domain.Common;

namespace XMLAutoTagger.Domain.Entities.Legislation
{
    public class LegislationRecord : BaseEntity
    {
        public Guid LegislationId { get; set; }
        public string LegislationLevel { get; set; } = "FEDERALPRINCIPAL";
        public string? WebsiteList { get; set; }
        public string? LegislationType { get; set; }
        public string? LegislationSubject { get; set; }
        public string? LegislationCategory { get; set; }
        public string? Country { get; set; }
        public string? Language { get; set; }
        public DateTime? RoyalAssent { get; set; }
        public DateTime? TableInParliament { get; set; }
        public string? Number { get; set; }
        public string? Title { get; set; }
        public string? StateApplied { get; set; }
        public string? PrincipalActDfn { get; set; }
        public string? PrincipalActNo { get; set; }
        public string? PrincipalActTitle { get; set; }
        public DateTime? InForceFrom { get; set; }
        public DateTime? GazetteDate { get; set; }
        public bool LegislationAmend { get; set; }
        public int VersionNumber { get; set; } = 1;
        public string? VersionLabel { get; set; }

        public Guid? JurisdictionId { get; set; }
        public Guid? FileCategoryId { get; set; }
        public Guid? FileTypeId { get; set; }
        public Guid? ActSubjectsId { get; set; }

        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public Jurisdiction? Jurisdiction { get; set; }
        public FileCategory? FileCategory { get; set; }
        public FileType? FileType { get; set; }
        public ActSubject? ActSubject { get; set; }

        public ICollection<LegislationPreamble> Preambles { get; set; } = new List<LegislationPreamble>();
        public ICollection<LegislationPart> Parts { get; set; } = new List<LegislationPart>();
        public ICollection<LegislationSection> Sections { get; set; } = new List<LegislationSection>();
        public ICollection<LegislationDocumentFile> DocumentFiles { get; set; } = new List<LegislationDocumentFile>();
    }

    public class LegislationPreamble : BaseEntity
    {
        public Guid LegislationPreambleId { get; set; }
        public Guid LegislationId { get; set; }
        public int ParaOrder { get; set; }
        public string? Content { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public LegislationRecord Legislation { get; set; } = null!;
    }

    public class LegislationPart : BaseEntity
    {
        public Guid LegislationPartId { get; set; }
        public Guid LegislationId { get; set; }
        public Guid? ParentLegislationPartId { get; set; }
        public string PartType { get; set; } = "PART";
        public int PartLevel { get; set; } = 1;
        public int PartOrder { get; set; }
        public string? PartNumber { get; set; }
        public string? PartTitle { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public LegislationRecord Legislation { get; set; } = null!;
        public ICollection<LegislationSection> Sections { get; set; } = new List<LegislationSection>();
    }

    public class LegislationSection : BaseEntity
    {
        public Guid LegislationSectionId { get; set; }
        public Guid LegislationId { get; set; }
        public Guid? LegislationPartId { get; set; }
        public int SectionOrder { get; set; }
        public string? SectionNo { get; set; }
        public string? SectionTitle { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public LegislationRecord Legislation { get; set; } = null!;
        public LegislationPart? Part { get; set; }
        public ICollection<LegislationSectionPara> Paragraphs { get; set; } = new List<LegislationSectionPara>();
    }

    public class LegislationSectionPara : BaseEntity
    {
        public Guid SectionParaId { get; set; }
        public Guid SectionId { get; set; }
        public int ParaOrder { get; set; }
        public string? Content { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public LegislationSection Section { get; set; } = null!;
    }
}
