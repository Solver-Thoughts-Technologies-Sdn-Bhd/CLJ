using Microsoft.AspNetCore.Mvc;
using TemplateHub.Application;

namespace TemplateHub.Web.Controllers.Api;

[ApiController]
[Route("api/v1/templatehub")]
public class TemplateHubController(ITemplateService service) : ControllerBase
{
    [HttpGet("templates")]
    public async Task<IActionResult> List(
        [FromQuery] string? q = null,
        [FromQuery] string? type = null,
        [FromQuery] string? status = null,
        [FromQuery] string? sort = null)
    {
        var itemsTask = service.SearchAsync(q, type, status, sort);
        var countsTask = service.GetTabCountsAsync();
        await Task.WhenAll(itemsTask, countsTask);
        return Ok(new { items = itemsTask.Result, counts = countsTask.Result });
    }

    [HttpGet("templates/{id:guid}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var t = await service.GetByIdAsync(id);
        return t is null ? NotFound() : Ok(t);
    }

    [HttpPost("templates")]
    public async Task<IActionResult> Create([FromBody] CreateTemplateRequest req)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var created = await service.CreateAsync(req);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("templates/{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateTemplateRequest req)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var updated = await service.UpdateAsync(id, req);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpPatch("templates/{id:guid}/status")]
    public async Task<IActionResult> SetStatus(Guid id, [FromBody] StatusUpdateRequest req)
    {
        var ok = await service.SetStatusAsync(id, req.Status);
        return ok ? Ok(new { success = true }) : BadRequest(new { error = "Invalid status or template not found." });
    }

    [HttpPost("templates/{id:guid}/duplicate")]
    public async Task<IActionResult> Duplicate(Guid id)
    {
        try
        {
            var copy = await service.DuplicateAsync(id);
            return CreatedAtAction(nameof(Get), new { id = copy.Id }, copy);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("templates/bulk")]
    public async Task<IActionResult> Bulk([FromBody] BulkTemplateRequest req)
    {
        var affected = await service.BulkAsync(req);
        return Ok(new { affected });
    }

    [HttpDelete("templates/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var ok = await service.DeleteAsync(id);
        return ok ? Ok(new { success = true }) : NotFound();
    }

    [HttpGet("views")]
    public async Task<IActionResult> ListViews() => Ok(await service.GetViewsAsync());

    [HttpPost("views")]
    public async Task<IActionResult> CreateView([FromBody] CreateViewRequest req)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var v = await service.CreateViewAsync(req);
        return Ok(v);
    }

    [HttpDelete("views/{id:guid}")]
    public async Task<IActionResult> DeleteView(Guid id)
    {
        var ok = await service.DeleteViewAsync(id);
        return ok ? Ok(new { success = true }) : NotFound();
    }

    [HttpGet("scenarios")]
    public async Task<IActionResult> ListScenarios() => Ok(await service.GetScenariosAsync());
}
