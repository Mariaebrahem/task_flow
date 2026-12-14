
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Services.Invitations;
using TaskFlow.Services.Invitations.Models;
using TaskFlow.Services.Projects;
using TaskFlow.Services.Teams;
using TaskFlow.Services.Teams.Models;
using TaskFlow.Services.Workspaces;
using TaskFlow.Services.Workspaces.Models;
using TaskFlow.Web.Models;
using TaskFlow.Data.Enums;

namespace TaskFlow.Web.Controllers;

[Authorize]
public sealed class ProjectController : Controller
{
    private readonly IProjectService _projectService;
    private readonly ITeamService _teamService;
    private readonly IWorkspaceService _workspaceService;
    private readonly IInvitationService _invitationService;

    public ProjectController(
        IProjectService projectService,
        ITeamService teamService,
        IWorkspaceService workspaceService,
        IInvitationService invitationService)
    {
        _projectService = projectService;
        _teamService = teamService;
        _workspaceService = workspaceService;
        _invitationService = invitationService;
    }

    [HttpGet]
    public async Task<IActionResult> MyProjects(Guid? workspaceId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        WorkspaceDetails? workspace = null;

        if (workspaceId.HasValue && workspaceId.Value != Guid.Empty)
        {
            workspace = await _workspaceService.GetWorkspaceAsync(
                workspaceId.Value,
                userId);

            if (workspace is null)
                return NotFound();
        }

        var projects = await _projectService.GetMyProjectsAsync(
            userId,
            workspace?.Id);

        ViewData["WorkspaceId"] = workspace?.Id;
        ViewData["WorkspaceName"] = workspace?.Name;

        return View(projects);
    }

    [HttpGet]
    public async Task<IActionResult> ArchivedProjects(Guid? workspaceId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        WorkspaceDetails? workspace = null;

        if (workspaceId.HasValue && workspaceId.Value != Guid.Empty)
        {
            workspace = await _workspaceService.GetWorkspaceAsync(
                workspaceId.Value,
                userId);

            if (workspace is null)
                return NotFound();
        }

        var projects = await _projectService.GetMyArchivedProjectsAsync(
            userId,
            workspace?.Id);

        ViewData["WorkspaceId"] = workspace?.Id;
        ViewData["WorkspaceName"] = workspace?.Name;

        return View(projects);
    }

    [HttpGet]
    public async Task<IActionResult> Index(Guid teamId, Guid? workspaceId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        var team = await _teamService.GetTeamAsync(teamId, workspaceId, userId);

        if (team is null)
            return NotFound();

        var projects = await _projectService.GetProjectsAsync(
            teamId,
            team.WorkspaceId,
            userId);

        return View(new ProjectListViewModel
        {
            TeamId = team.Id,
            WorkspaceId = team.WorkspaceId,
            WorkspaceName = team.WorkspaceName,
            TeamName = team.Name,
            Projects = projects
        });
    }

    [HttpGet]
    public async Task<IActionResult> Create(Guid teamId, Guid? workspaceId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        var team = await _teamService.GetTeamAsync(teamId, workspaceId, userId);

        if (team is null)
            return NotFound();

        SetCreateViewData(team);

        return View(new CreateProjectViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        Guid teamId,
        CreateProjectViewModel model,
        Guid? workspaceId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        var team = await _teamService.GetTeamAsync(teamId, workspaceId, userId);

        if (team is null)
            return NotFound();

        if (!ModelState.IsValid)
        {
            SetCreateViewData(team);
            return View(model);
        }

        var result = await _projectService.CreateProjectAsync(
            team.Id,
            team.WorkspaceId,
            userId,
            model.Name,
            model.Description,
            model.IsPrivate);

        if (!result.Succeeded || result.ProjectId is null)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Error ?? "The project could not be created.");

            SetCreateViewData(team);
            return View(model);
        }

        return RedirectToAction(
            nameof(Details),
            new { id = result.ProjectId.Value, teamId = team.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, Guid? teamId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        var project = await _projectService.GetProjectAsync(id, teamId, userId);

        if (project is null)
            return NotFound();

        var members = await _projectService.GetProjectMembersAsync(
            project.Id,
            userId);

        var canManageMembers =
            await _projectService.CanManageProjectMembersAsync(
                project.Id,
                userId);

        // A guest added to just this project cannot open its team page.
        var canOpenTeam =
            await _teamService.GetTeamAsync(
                project.TeamId,
                project.WorkspaceId,
                userId) is not null;

        var canManageProject =
            await _projectService.CanManageProjectAsync(
                project.Id,
                userId);

        var invitations = canManageMembers
            ? await _invitationService.GetResourceInvitationsAsync(
                InvitationResourceType.Project,
                id,
                userId)
            : Array.Empty<ResourceInvitationItem>();

        return View(new ProjectDetailsViewModel
        {
            Id = project.Id,
            TeamId = project.TeamId,
            WorkspaceId = project.WorkspaceId,
            WorkspaceName = project.WorkspaceName,
            TeamName = project.TeamName,
            Name = project.Name,
            Description = project.Description,
            Status = project.Status,
            IsPrivate = project.IsPrivate,
            CurrentUserRole = project.CurrentUserRole,
            ///
            StartDate = project.StartDate,
            EndDate = project.EndDate,
            CanManageProject = canManageProject,
            ///
            CanManageMembers = canManageMembers,
            CanOpenTeam = canOpenTeam,
            Members = members,
            PendingInvitations = invitations
        });
    }

    // Add a member to the project.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMember(AddProjectMemberViewModel model)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please enter a valid email address and role.";

            return RedirectToAction(
                nameof(Details),
                new { id = model.ProjectId });
        }

        var result = await _invitationService.InviteToProjectAsync(
            model.ProjectId,
            userId,
            model.Email,
            model.Role);

        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error ?? "Unable to send the project invitation.";
        }
        else
        {
            TempData["Success"] = result.AlreadyPending
                ? "An invitation was already pending. Its role was updated."
                : "Project invitation sent. Access starts when it is accepted.";
        }

        return RedirectToAction(
            nameof(Details),
            new { id = model.ProjectId });
    }

    // Change an existing project member's role.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMemberRole(
        UpdateProjectMemberRoleViewModel model)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Invalid member role information.";

            return RedirectToAction(
                nameof(Details),
                new { id = model.ProjectId });
        }

        var result = await _projectService.UpdateProjectMemberRoleAsync(
            model.ProjectId,
            model.MembershipId,
            userId,
            model.Role);

        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error ?? "Unable to update the member role.";
        }
        else
        {
            TempData["Success"] = "Member role updated successfully.";
        }

        return RedirectToAction(
            nameof(Details),
            new { id = model.ProjectId });
    }

    // Deactivate a project member.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeactivateMember(
        DeactivateProjectMemberViewModel model)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Invalid member information.";

            return RedirectToAction(
                nameof(Details),
                new { id = model.ProjectId });
        }

        var result = await _projectService.DeactivateProjectMemberAsync(
            model.ProjectId,
            model.MembershipId,
            userId);

        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error ?? "Unable to deactivate the member.";
        }
        else
        {
            TempData["Success"] = "Project member deactivated successfully.";
        }

        return RedirectToAction(
            nameof(Details),
            new { id = model.ProjectId });
    }

    // ---------------------------------------------------------
    // Edit, status, archive and restore
    //
    // The service enforces every permission. GET Edit also checks access
    // so someone who may not edit gets the 403 page, not an empty form.
    // ---------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        var project = await _projectService.GetProjectAsync(id, null, userId);

        if (project is null)
            return NotFound();

        if (!await _projectService.CanManageProjectAsync(id, userId))
            return Forbid();

        return View(new EditProjectViewModel
        {
            Id = project.Id,
            Name = project.Name,
            Description = project.Description,
            StartDate = project.StartDate,
            EndDate = project.EndDate,
            IsPrivate = project.IsPrivate
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, EditProjectViewModel model)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        // The route decides which project is edited, not the form.
        model.Id = id;

        if (!ModelState.IsValid)
            return View(model);

        var result = await _projectService.UpdateProjectAsync(
            id,
            userId,
            model.Name,
            model.Description,
            model.StartDate,
            model.EndDate,
            model.IsPrivate);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Error ?? "The project could not be updated.");

            return View(model);
        }

        TempData["Success"] = "Project updated successfully.";

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(Guid id, ProjectStatus status)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        var result = await _projectService.UpdateProjectStatusAsync(
            id,
            userId,
            status);

        if (result.Succeeded)
        {
            TempData["Success"] = "Project status updated.";
        }
        else
        {
            TempData["Error"] = result.Error ?? "Unable to update the project status.";
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(Guid id, Guid teamId, Guid workspaceId)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        var result = await _projectService.ArchiveProjectAsync(id, userId);

        if (result.Succeeded)
        {
            TempData["Success"] =
                "Project archived. You can restore it from Archived projects.";
        }
        else
        {
            TempData["Error"] = result.Error ?? "Unable to archive the project.";
        }

        return RedirectToAction(nameof(Index), new { teamId, workspaceId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unarchive(
        Guid id,
        Guid teamId,
        Guid workspaceId,
        string? returnUrl = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        var result = await _projectService.UnarchiveProjectAsync(id, userId);

        var succeeded = result.Succeeded;

        TempData[succeeded ? "Success" : "Error"] = succeeded
            ? "Project restored successfully."
            : result.Error ?? "Unable to restore the project.";

        // The cross-team archived list passes its own URL so a restore
        // attempt keeps the user there. Existing per-team forms do not.
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return succeeded
            ? RedirectToAction(nameof(Details), new { id })
            : RedirectToAction(nameof(Archived), new { teamId, workspaceId });
    }

    [HttpGet]
    public async Task<IActionResult> Archived(Guid teamId, Guid? workspaceId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
            return Challenge();

        var team = await _teamService.GetTeamAsync(teamId, workspaceId, userId);

        if (team is null)
            return NotFound();

        // The service only returns projects this user is allowed to restore.
        var projects = await _projectService.GetArchivedProjectsAsync(
            team.Id,
            userId);

        return View(new ArchivedProjectListViewModel
        {
            TeamId = team.Id,
            WorkspaceId = team.WorkspaceId,
            WorkspaceName = team.WorkspaceName,
            TeamName = team.Name,
            Projects = projects
        });
    }

    /// 
    private void SetCreateViewData(TeamDetails team)
    {
        ViewData["WorkspaceId"] = team.WorkspaceId;
        ViewData["TeamId"] = team.Id;
        ViewData["TeamName"] = team.Name;
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier);
    }
}
