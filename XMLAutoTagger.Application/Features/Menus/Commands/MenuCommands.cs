using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Domain.Entities;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.Menus.Commands
{
    public sealed record CreateMenuItemCommand(UpsertMenuItemRequest Request) : IRequest<Guid>;
    public sealed record UpdateMenuItemCommand(Guid ScreenId, UpsertMenuItemRequest Request) : IRequest<bool>;
    public sealed record ReorderMenuItemsCommand(List<ReorderMenuItemInput> Items) : IRequest<bool>;
    public sealed record DeleteMenuItemCommand(Guid ScreenId) : IRequest<bool>;

    public sealed record CreateMenuGroupCommand(UpsertMenuGroupRequest Request) : IRequest<Guid>;
    public sealed record UpdateMenuGroupCommand(Guid MenuGroupId, UpsertMenuGroupRequest Request) : IRequest<bool>;
    public sealed record ReorderMenuGroupsCommand(List<ReorderMenuGroupInput> Groups) : IRequest<bool>;
    public sealed record DeleteMenuGroupCommand(Guid MenuGroupId) : IRequest<bool>;

    public sealed class CreateMenuItemCommandHandler : IRequestHandler<CreateMenuItemCommand, Guid>
    {
        private readonly IApplicationDbContext _context;

        public CreateMenuItemCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<Guid> Handle(CreateMenuItemCommand cmd, CancellationToken ct)
        {
            var r = cmd.Request;
            var code = r.ScreenCode.Trim().ToLowerInvariant().Replace(" ", "_");
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(r.ScreenName))
                throw new ArgumentException("Menu code and name are required.");

            bool exists = await _context.Screens.AnyAsync(s => s.ScreenCode.ToLower() == code, ct);
            if (exists)
                throw new InvalidOperationException($"Menu code '{code}' already exists.");

            var screenId = Guid.NewGuid();
            var screen = new Screen
            {
                ScreenId = screenId,
                ScreenCode = code,
                ScreenName = r.ScreenName.Trim(),
                ScreenGroup = string.IsNullOrWhiteSpace(r.ScreenGroup) ? "Main" : r.ScreenGroup.Trim(),
                GroupOrder = r.GroupOrder,
                ParentScreenId = r.ParentScreenId,
                IconName = string.IsNullOrWhiteSpace(r.IconName) ? "ti-circle" : r.IconName.Trim(),
                RoutePath = string.IsNullOrWhiteSpace(r.RoutePath) ? "#" : r.RoutePath.Trim(),
                Description = r.Description?.Trim(),
                SortOrder = r.SortOrder,
                IsActive = r.IsActive
            };
            _context.Screens.Add(screen);

            var roles = await _context.Roles.AsNoTracking().ToListAsync(ct);
            var permMap = (r.RolePermissions ?? new List<MenuRolePermInput>())
                .ToDictionary(x => x.RoleId, x => string.IsNullOrWhiteSpace(x.PermLevel) ? "none" : x.PermLevel.ToLowerInvariant());

            foreach (var role in roles)
            {
                var level = permMap.TryGetValue(role.RoleId, out var specified)
                    ? specified
                    : (role.RoleCode == "admin" ? "admin" : "none");

                _context.RoleScreenPermissions.Add(new RoleScreenPermission
                {
                    RspId = Guid.NewGuid(),
                    RoleId = role.RoleId,
                    ScreenId = screenId,
                    PermLevel = level
                });
            }

            await _context.SaveChangesAsync(ct);
            return screenId;
        }
    }

    public sealed class UpdateMenuItemCommandHandler : IRequestHandler<UpdateMenuItemCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public UpdateMenuItemCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(UpdateMenuItemCommand cmd, CancellationToken ct)
        {
            var screen = await _context.Screens.FirstOrDefaultAsync(s => s.ScreenId == cmd.ScreenId, ct);
            if (screen == null) return false;

            var r = cmd.Request;
            var code = r.ScreenCode.Trim().ToLowerInvariant().Replace(" ", "_");
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(r.ScreenName))
                throw new ArgumentException("Menu code and name are required.");

            bool dup = await _context.Screens.AnyAsync(s => s.ScreenId != cmd.ScreenId && s.ScreenCode.ToLower() == code, ct);
            if (dup)
                throw new InvalidOperationException($"Menu code '{code}' already exists.");

            screen.ScreenCode = code;
            screen.ScreenName = r.ScreenName.Trim();
            screen.ScreenGroup = string.IsNullOrWhiteSpace(r.ScreenGroup) ? "Main" : r.ScreenGroup.Trim();
            screen.GroupOrder = r.GroupOrder;
            screen.ParentScreenId = r.ParentScreenId == cmd.ScreenId ? null : r.ParentScreenId;
            screen.IconName = string.IsNullOrWhiteSpace(r.IconName) ? "ti-circle" : r.IconName.Trim();
            screen.RoutePath = string.IsNullOrWhiteSpace(r.RoutePath) ? "#" : r.RoutePath.Trim();
            screen.Description = r.Description?.Trim();
            screen.SortOrder = r.SortOrder;
            screen.IsActive = r.IsActive;

            if (r.RolePermissions != null && r.RolePermissions.Count > 0)
            {
                var existingPerms = await _context.RoleScreenPermissions
                    .Where(p => p.ScreenId == cmd.ScreenId)
                    .ToListAsync(ct);
                var byRole = existingPerms.ToDictionary(p => p.RoleId);

                foreach (var rp in r.RolePermissions)
                {
                    var lvl = string.IsNullOrWhiteSpace(rp.PermLevel) ? "none" : rp.PermLevel.ToLowerInvariant();
                    if (byRole.TryGetValue(rp.RoleId, out var existing))
                    {
                        existing.PermLevel = lvl;
                    }
                    else
                    {
                        _context.RoleScreenPermissions.Add(new RoleScreenPermission
                        {
                            RspId = Guid.NewGuid(),
                            RoleId = rp.RoleId,
                            ScreenId = cmd.ScreenId,
                            PermLevel = lvl
                        });
                    }
                }
            }

            await _context.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class ReorderMenuItemsCommandHandler : IRequestHandler<ReorderMenuItemsCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public ReorderMenuItemsCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(ReorderMenuItemsCommand cmd, CancellationToken ct)
        {
            var ids = cmd.Items.Select(x => x.ScreenId).ToList();
            var screens = await _context.Screens.Where(s => ids.Contains(s.ScreenId)).ToDictionaryAsync(s => s.ScreenId, ct);

            foreach (var item in cmd.Items)
            {
                if (!screens.TryGetValue(item.ScreenId, out var s)) continue;
                if (!string.IsNullOrWhiteSpace(item.ScreenGroup)) s.ScreenGroup = item.ScreenGroup.Trim();
                s.GroupOrder = item.GroupOrder;
                s.SortOrder = item.SortOrder;
                s.ParentScreenId = item.ParentScreenId;
            }

            await _context.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class DeleteMenuItemCommandHandler : IRequestHandler<DeleteMenuItemCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public DeleteMenuItemCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(DeleteMenuItemCommand cmd, CancellationToken ct)
        {
            var screen = await _context.Screens.FirstOrDefaultAsync(s => s.ScreenId == cmd.ScreenId, ct);
            if (screen == null) return false;

            // Detach any child items, remove permissions, and delete screen
            var children = await _context.Screens.Where(s => s.ParentScreenId == cmd.ScreenId).ToListAsync(ct);
            foreach (var c in children) c.ParentScreenId = null;

            var rolePerms = await _context.RoleScreenPermissions.Where(p => p.ScreenId == cmd.ScreenId).ToListAsync(ct);
            _context.RoleScreenPermissions.RemoveRange(rolePerms);

            var userOverrides = await _context.UserScreenOverrides.Where(o => o.ScreenId == cmd.ScreenId).ToListAsync(ct);
            _context.UserScreenOverrides.RemoveRange(userOverrides);

            _context.Screens.Remove(screen);
            await _context.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class CreateMenuGroupCommandHandler : IRequestHandler<CreateMenuGroupCommand, Guid>
    {
        private readonly IApplicationDbContext _context;

        public CreateMenuGroupCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<Guid> Handle(CreateMenuGroupCommand cmd, CancellationToken ct)
        {
            var name = cmd.Request.GroupName.Trim();
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Group name is required.");

            var code = name.ToLowerInvariant().Replace(" ", "_");
            bool exists = await _context.MenuGroups.AnyAsync(g => g.GroupCode == code || g.GroupName.ToLower() == name.ToLower(), ct);
            if (exists)
                throw new InvalidOperationException($"Group '{name}' already exists.");

            var groupId = Guid.NewGuid();
            _context.MenuGroups.Add(new MenuGroup
            {
                MenuGroupId = groupId,
                GroupCode = code,
                GroupName = name,
                GroupOrder = cmd.Request.GroupOrder,
                IsActive = cmd.Request.IsActive
            });
            await _context.SaveChangesAsync(ct);
            return groupId;
        }
    }

    public sealed class UpdateMenuGroupCommandHandler : IRequestHandler<UpdateMenuGroupCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public UpdateMenuGroupCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(UpdateMenuGroupCommand cmd, CancellationToken ct)
        {
            var grp = await _context.MenuGroups.FirstOrDefaultAsync(g => g.MenuGroupId == cmd.MenuGroupId, ct);
            if (grp == null) return false;

            var newName = cmd.Request.GroupName.Trim();
            if (string.IsNullOrWhiteSpace(newName))
                throw new ArgumentException("Group name is required.");

            var oldName = grp.GroupName;
            grp.GroupName = newName;
            grp.GroupCode = newName.ToLowerInvariant().Replace(" ", "_");
            grp.GroupOrder = cmd.Request.GroupOrder;
            grp.IsActive = cmd.Request.IsActive;

            var screens = await _context.Screens
                .Where(s => s.ScreenGroup.ToLower() == oldName.ToLower())
                .ToListAsync(ct);
            foreach (var s in screens)
            {
                s.ScreenGroup = newName;
                s.GroupOrder = cmd.Request.GroupOrder;
            }

            await _context.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class ReorderMenuGroupsCommandHandler : IRequestHandler<ReorderMenuGroupsCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public ReorderMenuGroupsCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(ReorderMenuGroupsCommand cmd, CancellationToken ct)
        {
            var ids = cmd.Groups.Select(g => g.MenuGroupId).ToList();
            var groups = await _context.MenuGroups.Where(g => ids.Contains(g.MenuGroupId)).ToDictionaryAsync(g => g.MenuGroupId, ct);
            var allScreens = await _context.Screens.ToListAsync(ct);

            foreach (var item in cmd.Groups)
            {
                if (!groups.TryGetValue(item.MenuGroupId, out var grp)) continue;
                grp.GroupOrder = item.GroupOrder;
                foreach (var s in allScreens.Where(s => string.Equals(s.ScreenGroup, grp.GroupName, StringComparison.OrdinalIgnoreCase)))
                {
                    s.GroupOrder = item.GroupOrder;
                }
            }

            await _context.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class DeleteMenuGroupCommandHandler : IRequestHandler<DeleteMenuGroupCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public DeleteMenuGroupCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(DeleteMenuGroupCommand cmd, CancellationToken ct)
        {
            var grp = await _context.MenuGroups.FirstOrDefaultAsync(g => g.MenuGroupId == cmd.MenuGroupId, ct);
            if (grp == null) return false;

            bool hasItems = await _context.Screens.AnyAsync(s => s.ScreenGroup.ToLower() == grp.GroupName.ToLower(), ct);
            if (hasItems)
                throw new InvalidOperationException($"Cannot delete group '{grp.GroupName}' because it still has menu items. Move or delete its items first.");

            _context.MenuGroups.Remove(grp);
            await _context.SaveChangesAsync(ct);
            return true;
        }
    }
}
