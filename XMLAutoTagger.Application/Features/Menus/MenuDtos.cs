using System;
using System.Collections.Generic;

namespace XMLAutoTagger.Application.Features.Menus
{
    public sealed record MenuRoleAccessDto(Guid RoleId, string RoleCode, string RoleName, string PermLevel);

    public sealed record MenuItemDto(
        Guid ScreenId,
        string ScreenCode,
        string ScreenName,
        string ScreenGroup,
        short GroupOrder,
        Guid? ParentScreenId,
        string? IconName,
        string? RoutePath,
        string? Description,
        short SortOrder,
        bool IsActive,
        List<MenuRoleAccessDto> RoleAccess);

    public sealed record SidebarMenuItemDto(
        Guid ScreenId,
        string ScreenCode,
        string ScreenName,
        string? IconName,
        string? RoutePath,
        short SortOrder,
        List<SidebarMenuItemDto> Children);

    public sealed record SidebarGroupDto(
        string GroupName,
        short GroupOrder,
        List<SidebarMenuItemDto> Items);

    public sealed class UpsertMenuItemRequest
    {
        public string ScreenCode { get; set; } = string.Empty;
        public string ScreenName { get; set; } = string.Empty;
        public string ScreenGroup { get; set; } = "Main";
        public short GroupOrder { get; set; } = 100;
        public Guid? ParentScreenId { get; set; }
        public string? IconName { get; set; }
        public string? RoutePath { get; set; }
        public string? Description { get; set; }
        public short SortOrder { get; set; } = 100;
        public bool IsActive { get; set; } = true;
        public List<MenuRolePermInput>? RolePermissions { get; set; }
    }

    public sealed class MenuRolePermInput
    {
        public Guid RoleId { get; set; }
        public string PermLevel { get; set; } = "none";
    }

    public sealed class ReorderMenuItemInput
    {
        public Guid ScreenId { get; set; }
        public string ScreenGroup { get; set; } = string.Empty;
        public short GroupOrder { get; set; }
        public short SortOrder { get; set; }
        public Guid? ParentScreenId { get; set; }
    }

    public sealed record MenuGroupDto(
        Guid MenuGroupId,
        string GroupCode,
        string GroupName,
        short GroupOrder,
        bool IsActive,
        int ItemCount);

    public sealed class UpsertMenuGroupRequest
    {
        public string GroupName { get; set; } = string.Empty;
        public short GroupOrder { get; set; } = 100;
        public bool IsActive { get; set; } = true;
    }

    public sealed class ReorderMenuGroupInput
    {
        public Guid MenuGroupId { get; set; }
        public short GroupOrder { get; set; }
    }
}
