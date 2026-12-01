using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Tasks.Models;
using TaskFlow.Services.Tasks.Search;

namespace TaskFlow.Web.Controllers;

[Authorize]
public class SavedFilterController : Controller
{
    private readonly ISavedFilterService _service;

    public SavedFilterController(ISavedFilterService service)
    {
        _service = service;
    }

    private string? GetCurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(
        Guid projectId, string? name, bool makeDefault,
        string? text, AssigneeMode assignee, string? assigneeUserId,
        TaskPriority? priority, Guid? labelId, DueFilter due,
        StateFilter state, Guid? columnId, TaskSort sort, bool desc)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrEmpty(userId)) return Challenge();

        var filter = new TaskSearchFilter
        {
            Text = text,
            Assignee = assignee,
            AssigneeUserId = assigneeUserId,
            Priority = priority,
            LabelId = labelId,
            Due = due,
            State = state,
            ColumnId = columnId,
            Sort = sort,
            Descending = desc
        };

        var result = await _service.SaveAsync(
            projectId, userId, name ?? string.Empty, filter, makeDefault);

        return Finish(result, projectId, "Filter saved.");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetDefault(Guid projectId, Guid filterId, bool isDefault)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrEmpty(userId)) return Challenge();

        return Finish(
            await _service.SetDefaultAsync(projectId, filterId, userId, isDefault),
            projectId, "Default filter updated.");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid projectId, Guid filterId)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrEmpty(userId)) return Challenge();

        return Finish(
            await _service.DeleteAsync(projectId, filterId, userId),
            projectId, "Filter deleted.");
    }

    private IActionResult Finish(SavedFilterResult result, Guid projectId, string ok)
    {
        if (!result.Succeeded && result.Reason == TaskFailureReason.NotFound
            && result.ErrorMessage == "The saved filter could not be found.")
        {
            TempData["Error"] = result.ErrorMessage;
        }
        else if (!result.Succeeded && result.Reason == TaskFailureReason.NotFound)
        {
            return NotFound();
        }
        else if (result.Succeeded)
        {
            TempData["Success"] = ok;
        }
        else
        {
            TempData["Error"] = result.ErrorMessage ?? "The filter could not be updated.";
        }

        return RedirectToAction("Index", "TaskList", new { projectId, noDefault = true });
    }
}