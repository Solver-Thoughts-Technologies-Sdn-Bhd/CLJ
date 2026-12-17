using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Domain.Entities.CaseLaw;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/v1/caselaw-lookups")]
    [Produces("application/json")]
    public class CaseLawLookupsController : ControllerBase
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IPermissionService _permissionService;

        public CaseLawLookupsController(
            IApplicationDbContext context,
            ICurrentUserService currentUser,
            IPermissionService permissionService)
        {
            _context = context;
            _currentUser = currentUser;
            _permissionService = permissionService;
        }

        private Guid Uid => _currentUser.UserId ?? Guid.Parse("00000000-0000-0000-0000-000000000001");

        private async Task<bool> CanEditAsync()
            => await _permissionService.CanCurrentUserEditScreenAsync("lookup_management")
               || await _permissionService.CanCurrentUserEditScreenAsync("user_management")
               || await _permissionService.CanCurrentUserEditScreenAsync("caselaw_records");

        [HttpGet]
        public async Task<IActionResult> GetAll(CancellationToken ct)
        {
            var courts = await _context.CaseCourts.AsNoTracking()
                .Where(x => x.DeletedAt == null)
                .OrderBy(x => x.DisplayOrder).ThenBy(x => x.CourtName)
                .Select(x => new { x.CourtId, x.CourtCode, x.CourtName, x.DisplayOrder, x.Active })
                .ToListAsync(ct);

            var judges = await _context.CaseJudgeLookups.AsNoTracking()
                .Where(x => x.DeletedAt == null)
                .OrderBy(x => x.JudgeName)
                .Select(x => new { x.JudgeId, x.JudgeName, x.Active })
                .ToListAsync(ct);

            var languages = await _context.CaseLanguages.AsNoTracking()
                .Where(x => x.DeletedAt == null)
                .OrderBy(x => x.DisplayOrder)
                .Select(x => new { x.LanguageId, x.LanguageCode, x.LanguageName, x.XmlLanguageLabel, x.DisplayOrder, x.Active })
                .ToListAsync(ct);

            var partyRoles = await _context.CasePartyRoles.AsNoTracking()
                .Where(x => x.DeletedAt == null)
                .OrderBy(x => x.DisplayOrder).ThenBy(x => x.PartyRoleName)
                .Select(x => new { x.PartyRoleId, x.PartyRoleCode, x.PartyRoleName, x.PartyRoleNameMs, x.DisplayOrder, x.Active })
                .ToListAsync(ct);

            return Ok(new { courts, judges, languages, partyRoles });
        }

        public sealed record UpsertCourtDto(Guid? Id, string Code, string Name, int DisplayOrder, bool Active);
        public sealed record UpsertJudgeDto(Guid? Id, string Name, bool Active);
        public sealed record UpsertLanguageDto(Guid? Id, string Code, string Name, string XmlLabel, int DisplayOrder, bool Active);
        public sealed record UpsertPartyRoleDto(Guid? Id, string Code, string Name, string? NameMs, int DisplayOrder, bool Active);

        [HttpPost("courts")]
        public async Task<IActionResult> UpsertCourt([FromBody] UpsertCourtDto req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(403, new { message = "Forbidden" });
            var now = DateTime.UtcNow;
            var entity = req.Id.HasValue
                ? await _context.CaseCourts.FirstOrDefaultAsync(x => x.CourtId == req.Id.Value && x.DeletedAt == null, ct)
                : null;
            if (entity == null)
            {
                entity = new CaseCourt
                {
                    CourtId = Guid.NewGuid(),
                    CourtCode = req.Code.Trim().ToUpperInvariant(),
                    CourtName = req.Name.Trim(),
                    DisplayOrder = req.DisplayOrder,
                    Active = req.Active,
                    CreatedAt = now,
                    CreatedBy = Uid,
                    UpdatedAt = now,
                    UpdatedBy = Uid
                };
                _context.CaseCourts.Add(entity);
            }
            else
            {
                entity.CourtCode = req.Code.Trim().ToUpperInvariant();
                entity.CourtName = req.Name.Trim();
                entity.DisplayOrder = req.DisplayOrder;
                entity.Active = req.Active;
                entity.UpdatedAt = now;
                entity.UpdatedBy = Uid;
            }
            await _context.SaveChangesAsync(ct);
            return Ok(new { id = entity.CourtId });
        }

        [HttpDelete("courts/{id:guid}")]
        public async Task<IActionResult> DeleteCourt(Guid id, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(403, new { message = "Forbidden" });
            var entity = await _context.CaseCourts.FirstOrDefaultAsync(x => x.CourtId == id && x.DeletedAt == null, ct);
            if (entity == null) return NotFound();
            entity.Active = false;
            entity.DeletedAt = DateTime.UtcNow;
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedBy = Uid;
            await _context.SaveChangesAsync(ct);
            return Ok(new { deleted = true });
        }

        [HttpPost("judges")]
        public async Task<IActionResult> UpsertJudge([FromBody] UpsertJudgeDto req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(403, new { message = "Forbidden" });
            var now = DateTime.UtcNow;
            var entity = req.Id.HasValue
                ? await _context.CaseJudgeLookups.FirstOrDefaultAsync(x => x.JudgeId == req.Id.Value && x.DeletedAt == null, ct)
                : null;
            if (entity == null)
            {
                entity = new CaseJudgeLookup
                {
                    JudgeId = Guid.NewGuid(),
                    JudgeName = req.Name.Trim(),
                    Active = req.Active,
                    CreatedAt = now,
                    CreatedBy = Uid,
                    UpdatedAt = now,
                    UpdatedBy = Uid
                };
                _context.CaseJudgeLookups.Add(entity);
            }
            else
            {
                entity.JudgeName = req.Name.Trim();
                entity.Active = req.Active;
                entity.UpdatedAt = now;
                entity.UpdatedBy = Uid;
            }
            await _context.SaveChangesAsync(ct);
            return Ok(new { id = entity.JudgeId });
        }

        [HttpDelete("judges/{id:guid}")]
        public async Task<IActionResult> DeleteJudge(Guid id, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(403, new { message = "Forbidden" });
            var entity = await _context.CaseJudgeLookups.FirstOrDefaultAsync(x => x.JudgeId == id && x.DeletedAt == null, ct);
            if (entity == null) return NotFound();
            entity.Active = false;
            entity.DeletedAt = DateTime.UtcNow;
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedBy = Uid;
            await _context.SaveChangesAsync(ct);
            return Ok(new { deleted = true });
        }

        [HttpPost("languages")]
        public async Task<IActionResult> UpsertLanguage([FromBody] UpsertLanguageDto req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(403, new { message = "Forbidden" });
            var now = DateTime.UtcNow;
            var entity = req.Id.HasValue
                ? await _context.CaseLanguages.FirstOrDefaultAsync(x => x.LanguageId == req.Id.Value && x.DeletedAt == null, ct)
                : null;
            if (entity == null)
            {
                entity = new CaseLanguage
                {
                    LanguageId = Guid.NewGuid(),
                    LanguageCode = req.Code.Trim().ToUpperInvariant(),
                    LanguageName = req.Name.Trim(),
                    XmlLanguageLabel = req.XmlLabel.Trim().ToUpperInvariant(),
                    DisplayOrder = req.DisplayOrder,
                    Active = req.Active,
                    CreatedAt = now,
                    CreatedBy = Uid,
                    UpdatedAt = now,
                    UpdatedBy = Uid
                };
                _context.CaseLanguages.Add(entity);
            }
            else
            {
                entity.LanguageCode = req.Code.Trim().ToUpperInvariant();
                entity.LanguageName = req.Name.Trim();
                entity.XmlLanguageLabel = req.XmlLabel.Trim().ToUpperInvariant();
                entity.DisplayOrder = req.DisplayOrder;
                entity.Active = req.Active;
                entity.UpdatedAt = now;
                entity.UpdatedBy = Uid;
            }
            await _context.SaveChangesAsync(ct);
            return Ok(new { id = entity.LanguageId });
        }

        [HttpDelete("languages/{id:guid}")]
        public async Task<IActionResult> DeleteLanguage(Guid id, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(403, new { message = "Forbidden" });
            var entity = await _context.CaseLanguages.FirstOrDefaultAsync(x => x.LanguageId == id && x.DeletedAt == null, ct);
            if (entity == null) return NotFound();
            entity.Active = false;
            entity.DeletedAt = DateTime.UtcNow;
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedBy = Uid;
            await _context.SaveChangesAsync(ct);
            return Ok(new { deleted = true });
        }

        [HttpPost("party-roles")]
        public async Task<IActionResult> UpsertPartyRole([FromBody] UpsertPartyRoleDto req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(403, new { message = "Forbidden" });
            var now = DateTime.UtcNow;
            var entity = req.Id.HasValue
                ? await _context.CasePartyRoles.FirstOrDefaultAsync(x => x.PartyRoleId == req.Id.Value && x.DeletedAt == null, ct)
                : null;
            if (entity == null)
            {
                entity = new CasePartyRole
                {
                    PartyRoleId = Guid.NewGuid(),
                    PartyRoleCode = req.Code.Trim().ToUpperInvariant(),
                    PartyRoleName = req.Name.Trim(),
                    PartyRoleNameMs = req.NameMs?.Trim(),
                    DisplayOrder = req.DisplayOrder,
                    Active = req.Active,
                    CreatedAt = now,
                    CreatedBy = Uid,
                    UpdatedAt = now,
                    UpdatedBy = Uid
                };
                _context.CasePartyRoles.Add(entity);
            }
            else
            {
                entity.PartyRoleCode = req.Code.Trim().ToUpperInvariant();
                entity.PartyRoleName = req.Name.Trim();
                entity.PartyRoleNameMs = req.NameMs?.Trim();
                entity.DisplayOrder = req.DisplayOrder;
                entity.Active = req.Active;
                entity.UpdatedAt = now;
                entity.UpdatedBy = Uid;
            }
            await _context.SaveChangesAsync(ct);
            return Ok(new { id = entity.PartyRoleId });
        }

        [HttpDelete("party-roles/{id:guid}")]
        public async Task<IActionResult> DeletePartyRole(Guid id, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(403, new { message = "Forbidden" });
            var entity = await _context.CasePartyRoles.FirstOrDefaultAsync(x => x.PartyRoleId == id && x.DeletedAt == null, ct);
            if (entity == null) return NotFound();
            entity.Active = false;
            entity.DeletedAt = DateTime.UtcNow;
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedBy = Uid;
            await _context.SaveChangesAsync(ct);
            return Ok(new { deleted = true });
        }
    }
}
