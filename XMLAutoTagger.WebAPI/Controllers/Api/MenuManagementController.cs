using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.Menus;
using XMLAutoTagger.Application.Features.Menus.Commands;
using XMLAutoTagger.Application.Features.Menus.Queries;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/v1/menus")]
    [Produces("application/json")]
    public class MenuManagementController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly IPermissionService _permissionService;

        public MenuManagementController(IMediator mediator, IPermissionService permissionService)
        {
            _mediator = mediator;
            _permissionService = permissionService;
        }

        private async Task<bool> CanEditMenusAsync()
            => await _permissionService.CanCurrentUserEditScreenAsync("menu_management")
               || await _permissionService.CanCurrentUserEditScreenAsync("user_management");

        [HttpGet("sidebar")]
        public async Task<ActionResult<List<SidebarGroupDto>>> GetSidebar(CancellationToken ct)
        {
            var perms = await _permissionService.GetCurrentUserPermissionsAsync();
            return Ok(await _mediator.Send(new GetSidebarMenuQuery(perms), ct));
        }

        [HttpGet]
        public async Task<ActionResult<List<MenuItemDto>>> GetAll(CancellationToken ct)
            => Ok(await _mediator.Send(new GetAllMenuItemsQuery(), ct));

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] UpsertMenuItemRequest request, CancellationToken ct)
        {
            if (!await CanEditMenusAsync())
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied: view-only permission." });

            try
            {
                var id = await _mediator.Send(new CreateMenuItemCommand(request), ct);
                return Ok(new { screenId = id, success = true });
            }
            catch (Exception ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpPut("{id:guid}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpsertMenuItemRequest request, CancellationToken ct)
        {
            if (!await CanEditMenusAsync())
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied: view-only permission." });

            try
            {
                var ok = await _mediator.Send(new UpdateMenuItemCommand(id, request), ct);
                return ok ? Ok(new { success = true }) : NotFound(new { message = "Menu item not found." });
            }
            catch (Exception ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpPut("reorder")]
        public async Task<IActionResult> Reorder([FromBody] List<ReorderMenuItemInput> items, CancellationToken ct)
        {
            if (!await CanEditMenusAsync())
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied: view-only permission." });

            await _mediator.Send(new ReorderMenuItemsCommand(items ?? new List<ReorderMenuItemInput>()), ct);
            return Ok(new { success = true });
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
        {
            if (!await CanEditMenusAsync())
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied: view-only permission." });

            var ok = await _mediator.Send(new DeleteMenuItemCommand(id), ct);
            return ok ? Ok(new { success = true }) : NotFound(new { message = "Menu item not found." });
        }

        [HttpGet("groups")]
        public async Task<ActionResult<List<MenuGroupDto>>> GetGroups(CancellationToken ct)
            => Ok(await _mediator.Send(new GetMenuGroupsQuery(), ct));

        [HttpPost("groups")]
        public async Task<IActionResult> CreateGroup([FromBody] UpsertMenuGroupRequest request, CancellationToken ct)
        {
            if (!await CanEditMenusAsync())
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied: view-only permission." });

            try
            {
                var id = await _mediator.Send(new CreateMenuGroupCommand(request), ct);
                return Ok(new { menuGroupId = id, success = true });
            }
            catch (Exception ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpPut("groups/{id:guid}")]
        public async Task<IActionResult> UpdateGroup(Guid id, [FromBody] UpsertMenuGroupRequest request, CancellationToken ct)
        {
            if (!await CanEditMenusAsync())
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied: view-only permission." });

            try
            {
                var ok = await _mediator.Send(new UpdateMenuGroupCommand(id, request), ct);
                return ok ? Ok(new { success = true }) : NotFound(new { message = "Menu group not found." });
            }
            catch (Exception ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpPut("groups/reorder")]
        public async Task<IActionResult> ReorderGroups([FromBody] List<ReorderMenuGroupInput> groups, CancellationToken ct)
        {
            if (!await CanEditMenusAsync())
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied: view-only permission." });

            await _mediator.Send(new ReorderMenuGroupsCommand(groups ?? new List<ReorderMenuGroupInput>()), ct);
            return Ok(new { success = true });
        }

        [HttpDelete("groups/{id:guid}")]
        public async Task<IActionResult> DeleteGroup(Guid id, CancellationToken ct)
        {
            if (!await CanEditMenusAsync())
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied: view-only permission." });

            try
            {
                var ok = await _mediator.Send(new DeleteMenuGroupCommand(id), ct);
                return ok ? Ok(new { success = true }) : NotFound(new { message = "Menu group not found." });
            }
            catch (Exception ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
    }
}
