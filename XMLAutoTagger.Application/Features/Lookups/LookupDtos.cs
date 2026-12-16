using System;
using System.Collections.Generic;

namespace XMLAutoTagger.Application.Features.Lookups
{
    public sealed record JurisdictionAdminDto(Guid JurisdictionId, string JurisdictionCode, string JurisdictionName, int DisplayOrder, bool Active);
    public sealed record FileCategoryAdminDto(Guid FileCategoryId, Guid JurisdictionId, string JurisdictionName, string CategoryCode, int CategoryNumber, string CategoryName, bool UsesImplicitType, bool Active);
    public sealed record FileTypeAdminDto(Guid FileTypeId, Guid FileCategoryId, string CategoryName, string TypeCode, string? TypeSuffix, string TypeName, bool IsImplicit, bool Active);
    public sealed record ExtractionStatusAdminDto(Guid ExtractionStatusId, string StatusCode, string DisplayName, int DisplayOrder, bool Active);
    public sealed record ActSubjectAdminDto(Guid ActSubjectsId, string ActSubjectsCode, string ActSubjectsName, int DisplayOrder, bool Active);

    public sealed record AllLookupsAdminDto(
        List<JurisdictionAdminDto> Jurisdictions,
        List<FileCategoryAdminDto> FileCategories,
        List<FileTypeAdminDto> FileTypes,
        List<ExtractionStatusAdminDto> ExtractionStatuses,
        List<ActSubjectAdminDto> ActSubjects);

    public sealed class UpsertJurisdictionRequest
    {
        public string JurisdictionCode { get; set; } = string.Empty;
        public string JurisdictionName { get; set; } = string.Empty;
        public int DisplayOrder { get; set; } = 1;
        public bool Active { get; set; } = true;
    }

    public sealed class UpsertFileCategoryRequest
    {
        public Guid JurisdictionId { get; set; }
        public string CategoryCode { get; set; } = string.Empty;
        public int CategoryNumber { get; set; } = 1;
        public string CategoryName { get; set; } = string.Empty;
        public bool UsesImplicitType { get; set; }
        public bool Active { get; set; } = true;
    }

    public sealed class UpsertFileTypeRequest
    {
        public Guid FileCategoryId { get; set; }
        public string TypeCode { get; set; } = string.Empty;
        public string? TypeSuffix { get; set; }
        public string TypeName { get; set; } = string.Empty;
        public bool IsImplicit { get; set; }
        public bool Active { get; set; } = true;
    }

    public sealed class UpsertExtractionStatusRequest
    {
        public string StatusCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public int DisplayOrder { get; set; } = 1;
        public bool Active { get; set; } = true;
    }

    public sealed class UpsertActSubjectRequest
    {
        public string ActSubjectsCode { get; set; } = string.Empty;
        public string ActSubjectsName { get; set; } = string.Empty;
        public int DisplayOrder { get; set; } = 1;
        public bool Active { get; set; } = true;
    }
}
