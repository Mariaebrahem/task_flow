using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Projects;
using TaskFlow.Services.Workspaces;
using TaskFlow.Web.Models;

namespace TaskFlow.Web.Controllers;

[Authorize]
public class ActivityController : Controller
{
    private readonly IActivityLogService _activityLogService;
    private readonly IWorkspaceService _workspaceService;
    private readonly IProjectService _projectService;

    public ActivityController(
        IActivityLogService activityLogService,
        IWorkspaceService workspaceService,
        IProjectService projectService)
    {
        _activityLogService = activityLogService;
        _workspaceService = workspaceService;
        _projectService = projectService;
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    // GET: /Activity/Workspace/{id}
    public async Task<IActionResult> Workspace(Guid id)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var workspace = await _workspaceService.GetWorkspaceAsync(id, userId);

        if (workspace is null)
        {
            return NotFound();
        }

        // Mirrors GetWorkspaceActivityAsync: only active Owners and Admins
        // may read workspace activity.
        if (workspace.Role != WorkspaceRole.Owner &&
            workspace.Role != WorkspaceRole.Admin)
        {
            return Forbid();
        }

        var items = await _activityLogService.GetWorkspaceActivityAsync(
            id,
            userId);

        return View(new ActivityFeedViewModel
        {
            Title = $"{workspace.Name} activity",
            WorkspaceId = workspace.Id,
            Items = items
        });
    }

    // GET: /Activity/Project/{id}
    public async Task<IActionResult> Project(Guid id)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        // Returns null when the project is archived, outside the user's
        // workspaces, or they are not a member of it.
        var project = await _projectService.GetProjectAsync(id, null, userId);

        if (project is null)
        {
            return NotFound();
        }

        var items = await _activityLogService.GetProjectActivityAsync(
            id,
            userId);

        return View(new ActivityFeedViewModel
        {
            Title = $"{project.Name} activity",
            WorkspaceId = project.WorkspaceId,
            ProjectId = project.Id,
            Items = items
        });
    }
}