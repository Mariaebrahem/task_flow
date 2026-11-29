using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Services.Tasks.Duplication;
using TaskFlow.Services.Tasks.Models;

namespace TaskFlow.Web.Controllers;

[Authorize]
public class TaskDuplicateController : Controller
{
    private readonly ITaskDuplicationService _duplicationService;

    public TaskDuplicateController(ITaskDuplicationService duplicationService)
    {
        _duplicationService = duplicationService;
    }

    // POST: /TaskDuplicate/Duplicate
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Duplicate(Guid taskId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Challenge();

        var result = await _duplicationService.DuplicateAsync(taskId, userId);

        if (result.Succeeded && result.NewTaskId.HasValue)
        {
            TempData["Success"] = "Task duplicated. You are now on the copy.";
            return RedirectToAction("Details", "Task", new { id = result.NewTaskId.Value });
        }

        if (result.Reason == TaskFailureReason.NotFound)
            return NotFound();

        TempData["Error"] = result.ErrorMessage ?? "The task could not be duplicated.";
        return RedirectToAction("Details", "Task", new { id = taskId });
    }
}