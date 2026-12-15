using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.Menus.Queries
{
    public sealed record GetAllMenuItemsQuery : IRequest<List<MenuItemDto>>;

    public sealed record GetMenuGroupsQuery : IRequest<List<MenuGroupDto>>;

    public sealed record GetSidebarMenuQuery(Dictionary<string, string> Permissions) : IRequest<List<SidebarGroupDto>>;

    public sealed class GetAllMenuItemsQueryHandler : IRequestHandler<GetAllMenuItemsQuery, List<MenuItemDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetAllMenuItemsQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<List<MenuItemDto>> Handle(GetAllMenuItemsQuery request, CancellationToken ct)
        {
            var screens = await _context.Screens.AsNoTracking()
                .OrderBy(s => s.GroupOrder).ThenBy(s => s.ScreenGroup).ThenBy(s => s.SortOrder).ThenBy(s => s.ScreenName)
                .ToListAsync(ct);

            var roles = await _context.Roles.AsNoTracking()
                .Where(r => r.IsActive)
                .OrderByDescending(r => r.IsSystem).ThenBy(r => r.RoleName)
                .ToListAsync(ct);

            var perms = await _context.RoleScreenPermissions.AsNoTracking().ToListAsync(ct);
            var permLookup = perms.ToDictionary(p => (p.ScreenId, p.RoleId), p => p.PermLevel);

            return screens.Select(s => new MenuItemDto(
                s.ScreenId,
                s.ScreenCode,
                s.ScreenName,
                s.ScreenGroup,
                s.GroupOrder,
                s.ParentScreenId,
                s.IconName,
                s.RoutePath,
                s.Description,
                s.SortOrder,
                s.IsActive,
                roles.Select(r => new MenuRoleAccessDto(
                    r.RoleId,
                    r.RoleCode,
                    r.RoleName,
                    permLookup.TryGetValue((s.ScreenId, r.RoleId), out var lvl) ? lvl : "none"
                )).ToList()
            )).ToList();
        }
    }

    public sealed class GetSidebarMenuQueryHandler : IRequestHandler<GetSidebarMenuQuery, List<SidebarGroupDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetSidebarMenuQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<List<SidebarGroupDto>> Handle(GetSidebarMenuQuery request, CancellationToken ct)
        {
            bool CanView(string code) =>
                request.Permissions.TryGetValue(code, out var lvl) &&
                !string.Equals(lvl, "none", StringComparison.OrdinalIgnoreCase);

            var screens = await _context.Screens.AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.GroupOrder).ThenBy(s => s.ScreenGroup).ThenBy(s => s.SortOrder).ThenBy(s => s.ScreenName)
                .ToListAsync(ct);

            var activeGroups = await _context.MenuGroups.AsNoTracking()
                .ToDictionaryAsync(g => g.GroupName.ToLower(), g => g, ct);

            var visible = screens.Where(s =>
                CanView(s.ScreenCode) &&
                (!activeGroups.TryGetValue(s.ScreenGroup.ToLowerInvariant(), out var grp) || grp.IsActive)).ToList();

            var childrenByParent = visible
                .Where(s => s.ParentScreenId.HasValue)
                .ToLookup(s => s.ParentScreenId!.Value);

            var groups = visible
                .Where(s => !s.ParentScreenId.HasValue)
                .GroupBy(s => s.ScreenGroup)
                .Select(g =>
                {
                    var order = activeGroups.TryGetValue(g.Key.ToLowerInvariant(), out var mg)
                        ? mg.GroupOrder
                        : g.Min(x => x.GroupOrder);
                    var displayName = activeGroups.TryGetValue(g.Key.ToLowerInvariant(), out var mg2)
                        ? mg2.GroupName
                        : g.Key;
                    return new SidebarGroupDto(
                        displayName,
                        order,
                        g.OrderBy(s => s.SortOrder).ThenBy(s => s.ScreenName)
                            .Select(s => new SidebarMenuItemDto(
                                s.ScreenId,
                                s.ScreenCode,
                                s.ScreenName,
                                s.IconName,
                                s.RoutePath,
                                s.SortOrder,
                                childrenByParent[s.ScreenId]
                                    .OrderBy(c => c.SortOrder).ThenBy(c => c.ScreenName)
                                    .Select(c => new SidebarMenuItemDto(
                                        c.ScreenId, c.ScreenCode, c.ScreenName, c.IconName, c.RoutePath, c.SortOrder, new List<SidebarMenuItemDto>()))
                                    .ToList()
                            )).ToList()
                    );
                })
                .Where(g => g.Items.Count > 0)
                .OrderBy(g => g.GroupOrder).ThenBy(g => g.GroupName)
                .ToList();

            return groups;
        }
    }

    public sealed class GetMenuGroupsQueryHandler : IRequestHandler<GetMenuGroupsQuery, List<MenuGroupDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetMenuGroupsQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<List<MenuGroupDto>> Handle(GetMenuGroupsQuery request, CancellationToken ct)
        {
            var groups = await _context.MenuGroups.AsNoTracking()
                .OrderBy(g => g.GroupOrder).ThenBy(g => g.GroupName)
                .ToListAsync(ct);

            var counts = await _context.Screens.AsNoTracking()
                .GroupBy(s => s.ScreenGroup.ToLower())
                .Select(g => new { Key = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

            return groups.Select(g => new MenuGroupDto(
                g.MenuGroupId,
                g.GroupCode,
                g.GroupName,
                g.GroupOrder,
                g.IsActive,
                counts.GetValueOrDefault(g.GroupName.ToLowerInvariant(), 0)
            )).ToList();
        }
    }
}
