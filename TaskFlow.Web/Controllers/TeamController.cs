using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Invitations;
using TaskFlow.Services.Invitations.Models;
using TaskFlow.Services.Projects;
using TaskFlow.Services.Teams;
using TaskFlow.Services.Workspaces;
using TaskFlow.Web.Models;

namespace TaskFlow.Web.Controllers;

[Authorize]
public sealed class TeamController : Controller
{
    private readonly ITeamService _teamService;
    private readonly IWorkspaceService _workspaceService;
    private readonly IProjectService _projectService;
    private readonly IInvitationService _invitationService;

    public TeamController(
        ITeamService teamService,
        IWorkspaceService workspaceService,
        IProjectService projectService,
        IInvitationService invitationService)
    {
        _teamService = teamService;
        _workspaceService = workspaceService;
        _projectService = projectService;
        _invitationService = invitationService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(Guid workspaceId)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var workspace = await _workspaceService.GetWorkspaceAsync(workspaceId, userId);
        if (workspace is null)
        {
            return NotFound();
        }

        var teams = await _teamService.GetTeamsAsync(workspaceId, userId);
        return View(new TeamListViewModel
        {
            WorkspaceId = workspaceId,
            WorkspaceName = workspace.Name,
            CanViewArchived = WorkspaceManagementRules.CanEdit(workspace.Role),
            Teams = teams
        });
    }

    [HttpGet]
    public async Task<IActionResult> Create(Guid workspaceId)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var workspace = await _workspaceService.GetWorkspaceAsync(workspaceId, userId);
        if (workspace is null)
        {
            return NotFound();
        }

        if (!WorkspaceManagementRules.CanEdit(workspace.Role))
            return Forbid();

        ViewData["WorkspaceName"] = workspace.Name;
        ViewData["WorkspaceId"] = workspaceId;
        return View(new CreateTeamViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Guid workspaceId, CreateTeamViewModel model)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var workspace = await _workspaceService.GetWorkspaceAsync(workspaceId, userId);
        if (workspace is null) return NotFound();
        if (!WorkspaceManagementRules.CanEdit(workspace.Role)) return Forbid();
        ViewData["WorkspaceName"] = workspace.Name;
        ViewData["WorkspaceId"] = workspaceId;
        if (!ModelState.IsValid) return View(model);

        var result = await _teamService.CreateTeamAsync(
            workspaceId,
            userId,
            model.Name,
            model.Description,
            model.IsPrivate);

        if (!result.Succeeded || result.TeamId is null)
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "The team could not be created.");
            return View(model);
        }

        return RedirectToAction(nameof(Details), new { id = result.TeamId.Value, workspaceId });
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, Guid? workspaceId = null)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var team = await _teamService.GetTeamAsync(id, workspaceId, userId);
        if (team is null)
        {
            return NotFound();
        }

        var access = await _teamService.GetTeamManagementAccessAsync(id, userId);

        var members = await _teamService.GetTeamMembersAsync(id, userId);

        var projects = await _projectService.GetProjectsAsync(
            team.Id,
            team.WorkspaceId,
            userId);

        var invitations = access?.CanManageMembers == true
            ? await _invitationService.GetResourceInvitationsAsync(
                InvitationResourceType.Team,
                id,
                userId)
            : Array.Empty<ResourceInvitationItem>();

        return View(new TeamDetailsViewModel
        {
            Id = team.Id,
            WorkspaceId = team.WorkspaceId,
            WorkspaceName = team.WorkspaceName,
            Name = team.Name,
            Description = team.Description,
            IsPrivate = team.IsPrivate,
            CurrentUserRole = team.CurrentUserRole,
            CanEdit = access?.CanEdit ?? false,
            CanArchive = access?.CanArchive ?? false,
            CanManageMembers = access?.CanManageMembers ?? false,
            AssignableRoles = access?.AssignableRoles ?? Array.Empty<TaskFlow.Data.Enums.TeamRole>(),
            Members = members,
            Projects = projects,
            PendingInvitations = invitations
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMember(AddTeamMemberViewModel model)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please enter a valid email address and role.";
            return RedirectToAction(nameof(Details), new { id = model.TeamId });
        }

        var result = await _invitationService.InviteToTeamAsync(
            model.TeamId,
            userId,
            model.Email,
            model.Role);

        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error ?? "Unable to send the team invitation.";
        }
        else
        {
            TempData["Success"] = result.AlreadyPending
                ? "An invitation was already pending. Its role was updated."
                : "Team invitation sent. Access starts when it is accepted.";
        }

        return RedirectToAction(nameof(Details), new { id = model.TeamId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMemberRole(
        UpdateTeamMemberRoleViewModel model)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Invalid member role information.";
            return RedirectToAction(nameof(Details), new { id = model.TeamId });
        }

        var result = await _teamService.UpdateTeamMemberRoleAsync(
            model.TeamId,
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

        return RedirectToAction(nameof(Details), new { id = model.TeamId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeactivateMember(
        DeactivateTeamMemberViewModel model)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Invalid member information.";
            return RedirectToAction(nameof(Details), new { id = model.TeamId });
        }

        var result = await _teamService.DeactivateTeamMemberAsync(
            model.TeamId,
            model.MembershipId,
            userId);

        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error ?? "Unable to deactivate the member.";
        }
        else
        {
            TempData["Success"] = "Team member deactivated successfully.";
        }

        return RedirectToAction(nameof(Details), new { id = model.TeamId });
    }

    // ---------------------------------------------------------
    // Edit, archive and restore
    //
    // The service enforces every permission. GET Edit also checks access
    // so someone who may not edit gets the 403 page, not an empty form.
    // ---------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var access = await _teamService.GetTeamManagementAccessAsync(id, userId);
        if (access is null)
        {
            return NotFound();
        }

        if (!access.CanEdit)
        {
            return Forbid();
        }

        var team = await _teamService.GetTeamAsync(id, null, userId);
        if (team is null)
        {
            return NotFound();
        }

        return View(new EditTeamViewModel
        {
            Id = team.Id,
            Name = team.Name,
            Description = team.Description,
            IsPrivate = team.IsPrivate
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, EditTeamViewModel model)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        // The route decides which team is edited, not the form.
        model.Id = id;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _teamService.UpdateTeamAsync(
            id,
            userId,
            model.Name,
            model.Description,
            model.IsPrivate);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Error ?? "The team could not be updated.");

            return View(model);
        }

        TempData["Success"] = "Team updated successfully.";

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(Guid id, Guid workspaceId)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var result = await _teamService.ArchiveTeamAsync(id, userId);

        if (result.Succeeded)
        {
            TempData["Success"] =
                "Team archived. You can restore it from Archived teams.";
        }
        else
        {
            TempData["Error"] = result.Error ?? "Unable to archive the team.";
        }

        return RedirectToAction(nameof(Index), new { workspaceId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unarchive(Guid id, Guid workspaceId)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var result = await _teamService.UnarchiveTeamAsync(id, userId);

        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error ?? "Unable to restore the team.";

            return RedirectToAction(nameof(Archived), new { workspaceId });
        }

        TempData["Success"] = "Team restored successfully.";

        return RedirectToAction(nameof(Details), new { id, workspaceId });
    }

    [HttpGet]
    public async Task<IActionResult> Archived(Guid workspaceId)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var workspace = await _workspaceService.GetWorkspaceAsync(workspaceId, userId);
        if (workspace is null)
        {
            return NotFound();
        }

        // Owners and Admins only (the same people who may restore teams).
        if (!WorkspaceManagementRules.CanEdit(workspace.Role))
        {
            return Forbid();
        }

        var teams = await _teamService.GetArchivedTeamsAsync(workspaceId, userId);

        return View(new ArchivedTeamListViewModel
        {
            WorkspaceId = workspaceId,
            WorkspaceName = workspace.Name,
            Teams = teams
        });
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier);
    }
}
