using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Domain.Entities.Legislation;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.Lookups.Commands
{
    public sealed record CreateJurisdictionCommand(UpsertJurisdictionRequest Request, Guid UserId) : IRequest<Guid>;
    public sealed record UpdateJurisdictionCommand(Guid Id, UpsertJurisdictionRequest Request, Guid UserId) : IRequest<bool>;
    public sealed record DeleteJurisdictionCommand(Guid Id, Guid UserId) : IRequest<bool>;

    public sealed record CreateFileCategoryCommand(UpsertFileCategoryRequest Request, Guid UserId) : IRequest<Guid>;
    public sealed record UpdateFileCategoryCommand(Guid Id, UpsertFileCategoryRequest Request, Guid UserId) : IRequest<bool>;
    public sealed record DeleteFileCategoryCommand(Guid Id, Guid UserId) : IRequest<bool>;

    public sealed record CreateFileTypeCommand(UpsertFileTypeRequest Request, Guid UserId) : IRequest<Guid>;
    public sealed record UpdateFileTypeCommand(Guid Id, UpsertFileTypeRequest Request, Guid UserId) : IRequest<bool>;
    public sealed record DeleteFileTypeCommand(Guid Id, Guid UserId) : IRequest<bool>;

    public sealed record CreateExtractionStatusCommand(UpsertExtractionStatusRequest Request, Guid UserId) : IRequest<Guid>;
    public sealed record UpdateExtractionStatusCommand(Guid Id, UpsertExtractionStatusRequest Request, Guid UserId) : IRequest<bool>;
    public sealed record DeleteExtractionStatusCommand(Guid Id, Guid UserId) : IRequest<bool>;

    public sealed record CreateActSubjectAdminCommand(UpsertActSubjectRequest Request, Guid UserId) : IRequest<Guid>;
    public sealed record UpdateActSubjectAdminCommand(Guid Id, UpsertActSubjectRequest Request, Guid UserId) : IRequest<bool>;
    public sealed record DeleteActSubjectAdminCommand(Guid Id, Guid UserId) : IRequest<bool>;

    internal static class LookupHelper
    {
        public static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        public static Guid ResolveUser(Guid id) => id == Guid.Empty ? SystemUserFallback : id;
    }

    // ---- Jurisdictions ----
    public sealed class CreateJurisdictionCommandHandler : IRequestHandler<CreateJurisdictionCommand, Guid>
    {
        private readonly IApplicationDbContext _ctx;
        public CreateJurisdictionCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<Guid> Handle(CreateJurisdictionCommand c, CancellationToken ct)
        {
            var code = c.Request.JurisdictionCode.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(c.Request.JurisdictionName))
                throw new ArgumentException("Code and Name are required.");
            var uid = LookupHelper.ResolveUser(c.UserId);
            var e = new Jurisdiction
            {
                JurisdictionId = Guid.NewGuid(),
                JurisdictionCode = code,
                JurisdictionName = c.Request.JurisdictionName.Trim(),
                DisplayOrder = c.Request.DisplayOrder,
                Active = c.Request.Active,
                CreatedBy = uid,
                UpdatedBy = uid
            };
            _ctx.Jurisdictions.Add(e);
            await _ctx.SaveChangesAsync(ct);
            return e.JurisdictionId;
        }
    }

    public sealed class UpdateJurisdictionCommandHandler : IRequestHandler<UpdateJurisdictionCommand, bool>
    {
        private readonly IApplicationDbContext _ctx;
        public UpdateJurisdictionCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<bool> Handle(UpdateJurisdictionCommand c, CancellationToken ct)
        {
            var e = await _ctx.Jurisdictions.FirstOrDefaultAsync(x => x.JurisdictionId == c.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            e.JurisdictionCode = c.Request.JurisdictionCode.Trim().ToUpperInvariant();
            e.JurisdictionName = c.Request.JurisdictionName.Trim();
            e.DisplayOrder = c.Request.DisplayOrder;
            e.Active = c.Request.Active;
            e.UpdatedBy = LookupHelper.ResolveUser(c.UserId);
            await _ctx.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class DeleteJurisdictionCommandHandler : IRequestHandler<DeleteJurisdictionCommand, bool>
    {
        private readonly IApplicationDbContext _ctx;
        public DeleteJurisdictionCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<bool> Handle(DeleteJurisdictionCommand c, CancellationToken ct)
        {
            var e = await _ctx.Jurisdictions.FirstOrDefaultAsync(x => x.JurisdictionId == c.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            e.DeletedAt = DateTime.UtcNow;
            e.Active = false;
            e.UpdatedBy = LookupHelper.ResolveUser(c.UserId);
            await _ctx.SaveChangesAsync(ct);
            return true;
        }
    }

    // ---- File Categories ----
    public sealed class CreateFileCategoryCommandHandler : IRequestHandler<CreateFileCategoryCommand, Guid>
    {
        private readonly IApplicationDbContext _ctx;
        public CreateFileCategoryCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<Guid> Handle(CreateFileCategoryCommand c, CancellationToken ct)
        {
            var code = c.Request.CategoryCode.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(c.Request.CategoryName))
                throw new ArgumentException("Code and Name are required.");
            var uid = LookupHelper.ResolveUser(c.UserId);
            var e = new FileCategory
            {
                FileCategoryId = Guid.NewGuid(),
                JurisdictionId = c.Request.JurisdictionId,
                CategoryCode = code,
                CategoryNumber = c.Request.CategoryNumber,
                CategoryName = c.Request.CategoryName.Trim(),
                UsesImplicitType = c.Request.UsesImplicitType,
                Active = c.Request.Active,
                CreatedBy = uid,
                UpdatedBy = uid
            };
            _ctx.FileCategories.Add(e);
            await _ctx.SaveChangesAsync(ct);
            return e.FileCategoryId;
        }
    }

    public sealed class UpdateFileCategoryCommandHandler : IRequestHandler<UpdateFileCategoryCommand, bool>
    {
        private readonly IApplicationDbContext _ctx;
        public UpdateFileCategoryCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<bool> Handle(UpdateFileCategoryCommand c, CancellationToken ct)
        {
            var e = await _ctx.FileCategories.FirstOrDefaultAsync(x => x.FileCategoryId == c.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            e.JurisdictionId = c.Request.JurisdictionId;
            e.CategoryCode = c.Request.CategoryCode.Trim().ToUpperInvariant();
            e.CategoryNumber = c.Request.CategoryNumber;
            e.CategoryName = c.Request.CategoryName.Trim();
            e.UsesImplicitType = c.Request.UsesImplicitType;
            e.Active = c.Request.Active;
            e.UpdatedBy = LookupHelper.ResolveUser(c.UserId);
            await _ctx.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class DeleteFileCategoryCommandHandler : IRequestHandler<DeleteFileCategoryCommand, bool>
    {
        private readonly IApplicationDbContext _ctx;
        public DeleteFileCategoryCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<bool> Handle(DeleteFileCategoryCommand c, CancellationToken ct)
        {
            var e = await _ctx.FileCategories.FirstOrDefaultAsync(x => x.FileCategoryId == c.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            e.DeletedAt = DateTime.UtcNow;
            e.Active = false;
            e.UpdatedBy = LookupHelper.ResolveUser(c.UserId);
            await _ctx.SaveChangesAsync(ct);
            return true;
        }
    }

    // ---- File Types ----
    public sealed class CreateFileTypeCommandHandler : IRequestHandler<CreateFileTypeCommand, Guid>
    {
        private readonly IApplicationDbContext _ctx;
        public CreateFileTypeCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<Guid> Handle(CreateFileTypeCommand c, CancellationToken ct)
        {
            var code = c.Request.TypeCode.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(c.Request.TypeName))
                throw new ArgumentException("Code and Name are required.");
            var uid = LookupHelper.ResolveUser(c.UserId);
            var e = new FileType
            {
                FileTypeId = Guid.NewGuid(),
                FileCategoryId = c.Request.FileCategoryId,
                TypeCode = code,
                TypeSuffix = c.Request.TypeSuffix?.Trim(),
                TypeName = c.Request.TypeName.Trim(),
                IsImplicit = c.Request.IsImplicit,
                Active = c.Request.Active,
                CreatedBy = uid,
                UpdatedBy = uid
            };
            _ctx.FileTypes.Add(e);
            await _ctx.SaveChangesAsync(ct);
            return e.FileTypeId;
        }
    }

    public sealed class UpdateFileTypeCommandHandler : IRequestHandler<UpdateFileTypeCommand, bool>
    {
        private readonly IApplicationDbContext _ctx;
        public UpdateFileTypeCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<bool> Handle(UpdateFileTypeCommand c, CancellationToken ct)
        {
            var e = await _ctx.FileTypes.FirstOrDefaultAsync(x => x.FileTypeId == c.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            e.FileCategoryId = c.Request.FileCategoryId;
            e.TypeCode = c.Request.TypeCode.Trim().ToUpperInvariant();
            e.TypeSuffix = c.Request.TypeSuffix?.Trim();
            e.TypeName = c.Request.TypeName.Trim();
            e.IsImplicit = c.Request.IsImplicit;
            e.Active = c.Request.Active;
            e.UpdatedBy = LookupHelper.ResolveUser(c.UserId);
            await _ctx.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class DeleteFileTypeCommandHandler : IRequestHandler<DeleteFileTypeCommand, bool>
    {
        private readonly IApplicationDbContext _ctx;
        public DeleteFileTypeCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<bool> Handle(DeleteFileTypeCommand c, CancellationToken ct)
        {
            var e = await _ctx.FileTypes.FirstOrDefaultAsync(x => x.FileTypeId == c.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            e.DeletedAt = DateTime.UtcNow;
            e.Active = false;
            e.UpdatedBy = LookupHelper.ResolveUser(c.UserId);
            await _ctx.SaveChangesAsync(ct);
            return true;
        }
    }

    // ---- Extraction Statuses ----
    public sealed class CreateExtractionStatusCommandHandler : IRequestHandler<CreateExtractionStatusCommand, Guid>
    {
        private readonly IApplicationDbContext _ctx;
        public CreateExtractionStatusCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<Guid> Handle(CreateExtractionStatusCommand c, CancellationToken ct)
        {
            var code = c.Request.StatusCode.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(c.Request.DisplayName))
                throw new ArgumentException("Code and Display Name are required.");
            var uid = LookupHelper.ResolveUser(c.UserId);
            var e = new ExtractionStatus
            {
                ExtractionStatusId = Guid.NewGuid(),
                StatusCode = code,
                DisplayName = c.Request.DisplayName.Trim(),
                DisplayOrder = c.Request.DisplayOrder,
                Active = c.Request.Active,
                CreatedBy = uid,
                UpdatedBy = uid
            };
            _ctx.ExtractionStatuses.Add(e);
            await _ctx.SaveChangesAsync(ct);
            return e.ExtractionStatusId;
        }
    }

    public sealed class UpdateExtractionStatusCommandHandler : IRequestHandler<UpdateExtractionStatusCommand, bool>
    {
        private readonly IApplicationDbContext _ctx;
        public UpdateExtractionStatusCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<bool> Handle(UpdateExtractionStatusCommand c, CancellationToken ct)
        {
            var e = await _ctx.ExtractionStatuses.FirstOrDefaultAsync(x => x.ExtractionStatusId == c.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            e.StatusCode = c.Request.StatusCode.Trim().ToUpperInvariant();
            e.DisplayName = c.Request.DisplayName.Trim();
            e.DisplayOrder = c.Request.DisplayOrder;
            e.Active = c.Request.Active;
            e.UpdatedBy = LookupHelper.ResolveUser(c.UserId);
            await _ctx.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class DeleteExtractionStatusCommandHandler : IRequestHandler<DeleteExtractionStatusCommand, bool>
    {
        private readonly IApplicationDbContext _ctx;
        public DeleteExtractionStatusCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<bool> Handle(DeleteExtractionStatusCommand c, CancellationToken ct)
        {
            var e = await _ctx.ExtractionStatuses.FirstOrDefaultAsync(x => x.ExtractionStatusId == c.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            e.DeletedAt = DateTime.UtcNow;
            e.Active = false;
            e.UpdatedBy = LookupHelper.ResolveUser(c.UserId);
            await _ctx.SaveChangesAsync(ct);
            return true;
        }
    }

    // ---- Act Subjects ----
    public sealed class CreateActSubjectAdminCommandHandler : IRequestHandler<CreateActSubjectAdminCommand, Guid>
    {
        private readonly IApplicationDbContext _ctx;
        public CreateActSubjectAdminCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<Guid> Handle(CreateActSubjectAdminCommand c, CancellationToken ct)
        {
            var code = c.Request.ActSubjectsCode.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(c.Request.ActSubjectsName))
                throw new ArgumentException("Code and Name are required.");
            var uid = LookupHelper.ResolveUser(c.UserId);
            var e = new ActSubject
            {
                ActSubjectsId = Guid.NewGuid(),
                ActSubjectsCode = code,
                ActSubjectsName = c.Request.ActSubjectsName.Trim(),
                DisplayOrder = c.Request.DisplayOrder,
                Active = c.Request.Active,
                CreatedBy = uid,
                UpdatedBy = uid
            };
            _ctx.ActSubjects.Add(e);
            await _ctx.SaveChangesAsync(ct);
            return e.ActSubjectsId;
        }
    }

    public sealed class UpdateActSubjectAdminCommandHandler : IRequestHandler<UpdateActSubjectAdminCommand, bool>
    {
        private readonly IApplicationDbContext _ctx;
        public UpdateActSubjectAdminCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<bool> Handle(UpdateActSubjectAdminCommand c, CancellationToken ct)
        {
            var e = await _ctx.ActSubjects.FirstOrDefaultAsync(x => x.ActSubjectsId == c.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            e.ActSubjectsCode = c.Request.ActSubjectsCode.Trim().ToUpperInvariant();
            e.ActSubjectsName = c.Request.ActSubjectsName.Trim();
            e.DisplayOrder = c.Request.DisplayOrder;
            e.Active = c.Request.Active;
            e.UpdatedBy = LookupHelper.ResolveUser(c.UserId);
            await _ctx.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class DeleteActSubjectAdminCommandHandler : IRequestHandler<DeleteActSubjectAdminCommand, bool>
    {
        private readonly IApplicationDbContext _ctx;
        public DeleteActSubjectAdminCommandHandler(IApplicationDbContext ctx) => _ctx = ctx;
        public async Task<bool> Handle(DeleteActSubjectAdminCommand c, CancellationToken ct)
        {
            var e = await _ctx.ActSubjects.FirstOrDefaultAsync(x => x.ActSubjectsId == c.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            e.DeletedAt = DateTime.UtcNow;
            e.Active = false;
            e.UpdatedBy = LookupHelper.ResolveUser(c.UserId);
            await _ctx.SaveChangesAsync(ct);
            return true;
        }
    }
}
