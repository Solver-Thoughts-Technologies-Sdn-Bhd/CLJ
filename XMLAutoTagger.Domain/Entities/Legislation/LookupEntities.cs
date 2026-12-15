using System;
using System.Collections.Generic;
using XMLAutoTagger.Domain.Common;

namespace XMLAutoTagger.Domain.Entities.Legislation
{
    public class Jurisdiction : BaseEntity
    {
        public Guid JurisdictionId { get; set; }
        public string JurisdictionCode { get; set; } = string.Empty;
        public string JurisdictionName { get; set; } = string.Empty;
        public int DisplayOrder { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public ICollection<FileCategory> FileCategories { get; set; } = new List<FileCategory>();
    }

    public class FileCategory : BaseEntity
    {
        public Guid FileCategoryId { get; set; }
        public Guid JurisdictionId { get; set; }
        public string CategoryCode { get; set; } = string.Empty;
        public int CategoryNumber { get; set; }
        public string CategoryName { get; set; } = string.Empty;
        public bool UsesImplicitType { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public Jurisdiction Jurisdiction { get; set; } = null!;
        public ICollection<FileType> FileTypes { get; set; } = new List<FileType>();
    }

    public class FileType : BaseEntity
    {
        public Guid FileTypeId { get; set; }
        public Guid FileCategoryId { get; set; }
        public string TypeCode { get; set; } = string.Empty;
        public string? TypeSuffix { get; set; }
        public string TypeName { get; set; } = string.Empty;
        public bool IsImplicit { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public FileCategory FileCategory { get; set; } = null!;
    }

    public class ExtractionStatus : BaseEntity
    {
        public Guid ExtractionStatusId { get; set; }
        public string StatusCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public int DisplayOrder { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }
    }

    public class ActSubject : BaseEntity
    {
        public Guid ActSubjectsId { get; set; }
        public string ActSubjectsCode { get; set; } = string.Empty;
        public string ActSubjectsName { get; set; } = string.Empty;
        public int DisplayOrder { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }
    }
}
