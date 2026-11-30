using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Services.Tasks.Models;
using TaskFlow.Services.Tasks.TimeTracking;

namespace TaskFlow.Web.Controllers;

[Authorize]
public class TaskTimeController : Controller
{
    private readonly ITimeTrackingService _timeService;

    public TaskTimeController(ITimeTrackingService timeService)
    {
        _timeService = timeService;
    }

    private string? GetCurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(Guid taskId)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrEmpty(userId)) return Challenge();
        return Finish(await _timeService.StartTimerAsync(taskId, userId), taskId, "Timer started.");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Pause(Guid taskId)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrEmpty(userId)) return Challenge();
        return Finish(await _timeService.PauseTimerAsync(taskId, userId), taskId, "Timer paused.");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Resume(Guid taskId)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrEmpty(userId)) return Challenge();
        return Finish(await _timeService.ResumeTimerAsync(taskId, userId), taskId, "Timer resumed.");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Stop(Guid taskId)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrEmpty(userId)) return Challenge();
        return Finish(await _timeService.StopTimerAsync(taskId, userId), taskId, "Timer stopped and time saved.");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddEntry(
        Guid taskId, DateTime date, int durationMinutes, string? description)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrEmpty(userId)) return Challenge();
        return Finish(await _timeService.AddEntryAsync(
            taskId, userId, date, durationMinutes, description), taskId, "Time added.");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditEntry(
        Guid taskId, Guid entryId, DateTime date, int durationMinutes, string? description)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrEmpty(userId)) return Challenge();
        return Finish(await _timeService.UpdateEntryAsync(
            taskId, entryId, userId, date, durationMinutes, description), taskId, "Time entry updated.");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteEntry(Guid taskId, Guid entryId)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrEmpty(userId)) return Challenge();
        return Finish(await _timeService.DeleteEntryAsync(taskId, entryId, userId), taskId, "Time entry deleted.");
    }

    private IActionResult Finish(TimeResult result, Guid taskId, string successMessage)
    {
        if (!result.Succeeded && result.Reason == TaskFailureReason.NotFound
            && result.ErrorMessage == "The task could not be found.")
            return NotFound();

        if (result.Succeeded)
        {
            TempData["Success"] = result.Notice ?? successMessage;
        }
        else
        {
            TempData["Error"] = result.ErrorMessage ?? "The time could not be updated.";
        }

        return RedirectToAction("Details", "Task", new { id = taskId }, fragment: "time");
    }
}