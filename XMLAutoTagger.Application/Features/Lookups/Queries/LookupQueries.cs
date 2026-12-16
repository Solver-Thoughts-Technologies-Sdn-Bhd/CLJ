using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.Lookups.Queries
{
    public sealed record GetAllLookupsAdminQuery : IRequest<AllLookupsAdminDto>;

    public sealed class GetAllLookupsAdminQueryHandler : IRequestHandler<GetAllLookupsAdminQuery, AllLookupsAdminDto>
    {
        private readonly IApplicationDbContext _context;

        public GetAllLookupsAdminQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<AllLookupsAdminDto> Handle(GetAllLookupsAdminQuery request, CancellationToken ct)
        {
            var jurisdictions = await _context.Jurisdictions.AsNoTracking()
                .Where(x => x.DeletedAt == null)
                .OrderBy(x => x.DisplayOrder).ThenBy(x => x.JurisdictionName)
                .Select(x => new JurisdictionAdminDto(x.JurisdictionId, x.JurisdictionCode, x.JurisdictionName, x.DisplayOrder, x.Active))
                .ToListAsync(ct);

            var categories = await _context.FileCategories.AsNoTracking()
                .Where(x => x.DeletedAt == null)
                .OrderBy(x => x.CategoryNumber).ThenBy(x => x.CategoryName)
                .Select(x => new FileCategoryAdminDto(
                    x.FileCategoryId, x.JurisdictionId, x.Jurisdiction.JurisdictionName,
                    x.CategoryCode, x.CategoryNumber, x.CategoryName, x.UsesImplicitType, x.Active))
                .ToListAsync(ct);

            var types = await _context.FileTypes.AsNoTracking()
                .Where(x => x.DeletedAt == null)
                .OrderBy(x => x.TypeName)
                .Select(x => new FileTypeAdminDto(
                    x.FileTypeId, x.FileCategoryId, x.FileCategory.CategoryName,
                    x.TypeCode, x.TypeSuffix, x.TypeName, x.IsImplicit, x.Active))
                .ToListAsync(ct);

            var statuses = await _context.ExtractionStatuses.AsNoTracking()
                .Where(x => x.DeletedAt == null)
                .OrderBy(x => x.DisplayOrder).ThenBy(x => x.DisplayName)
                .Select(x => new ExtractionStatusAdminDto(x.ExtractionStatusId, x.StatusCode, x.DisplayName, x.DisplayOrder, x.Active))
                .ToListAsync(ct);

            var subjects = await _context.ActSubjects.AsNoTracking()
                .Where(x => x.DeletedAt == null)
                .OrderBy(x => x.DisplayOrder).ThenBy(x => x.ActSubjectsName)
                .Select(x => new ActSubjectAdminDto(x.ActSubjectsId, x.ActSubjectsCode, x.ActSubjectsName, x.DisplayOrder, x.Active))
                .ToListAsync(ct);

            return new AllLookupsAdminDto(jurisdictions, categories, types, statuses, subjects);
        }
    }
}
