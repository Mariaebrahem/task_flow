using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Invitations;
using TaskFlow.Services.Invitations.Models;
using TaskFlow.Services.Teams;
using TaskFlow.Services.Teams.Models;
using TaskFlow.Services.Workspaces;
using TaskFlow.Web.Models;

namespace TaskFlow.Web.Controllers;

[Authorize]
public sealed class WorkspaceController : Controller
{
    private readonly IWorkspaceService _workspaceService;
    private readonly ITeamService _teamService;
    private readonly IInvitationService _invitationService;

    public WorkspaceController(
        IWorkspaceService workspaceService,
        ITeamService teamService,
        IInvitationService invitationService)
    {
        _workspaceService = workspaceService;
        _teamService = teamService;
        _invitationService = invitationService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? browse)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var workspaces = await _workspaceService.GetUserWorkspacesAsync(userId);

        var teamsByWorkspace = new Dictionary<Guid, IReadOnlyList<TeamListItem>>();
        if (string.Equals(browse, "teams", StringComparison.OrdinalIgnoreCase) &&
            workspaces.Count > 0)
        {
            var teams = await _teamService.GetTeamsForWorkspacesAsync(
                workspaces.Select(workspace => workspace.Id).ToArray(),
                userId);

            teamsByWorkspace = teams
                .GroupBy(team => team.WorkspaceId)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<TeamListItem>)group
                        .OrderBy(team => team.Name)
                        .ToArray());
        }

        return View(new WorkspaceListViewModel
        {
            Workspaces = workspaces,
            TeamsByWorkspace = teamsByWorkspace
        });
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new CreateWorkspaceViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateWorkspaceViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var result = await _workspaceService.CreateWorkspaceAsync(
            userId,
            model.Name,
            model.Description);

        if (!result.Succeeded || result.WorkspaceId is null)
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "The workspace could not be created.");
            return View(model);
        }

        return RedirectToAction(nameof(Details), new { id = result.WorkspaceId.Value });
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var workspace = await _workspaceService.GetWorkspaceAsync(id, userId);
        if (workspace is null)
        {
            return NotFound();
        }

        var members = await _workspaceService.GetWorkspaceMembersAsync(id, userId);

        var canManageMembers = await _workspaceService.CanManageWorkspaceMembersAsync(id, userId);

        var invitations = canManageMembers
            ? await _invitationService.GetResourceInvitationsAsync(
                InvitationResourceType.Workspace,
                id,
                userId)
            : Array.Empty<ResourceInvitationItem>();

        return View(new WorkspaceDetailsViewModel
        {
            Id = workspace.Id,
            Name = workspace.Name,
            Description = workspace.Description,
            CurrentUserRole = workspace.Role,
            CanManageMembers = canManageMembers,
            CanEdit = WorkspaceManagementRules.CanEdit(workspace.Role),
            CanArchive = WorkspaceManagementRules.CanArchive(workspace.Role),
            AssignableRoles = WorkspaceMemberRules.AssignableRoles(workspace.Role),
            Members = members,
            PendingInvitations = invitations
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMember(AddWorkspaceMemberViewModel model)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please enter a valid email address and role.";

            return RedirectToAction(nameof(Details), new { id = model.WorkspaceId });
        }

        var result = await _invitationService.InviteToWorkspaceAsync(
            model.WorkspaceId,
            userId,
            model.Email,
            model.Role);

        if (result.Succeeded)
        {
            TempData["Success"] = result.AlreadyPending
                ? "An invitation was already pending. Its role was updated."
                : "Workspace invitation sent. Access starts when it is accepted.";
        }
        else
        {
            TempData["Error"] = result.Error ?? "Unable to send the workspace invitation.";
        }

        return RedirectToAction(nameof(Details), new { id = model.WorkspaceId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMemberRole(UpdateWorkspaceMemberRoleViewModel model)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Invalid member role information.";

            return RedirectToAction(nameof(Details), new { id = model.WorkspaceId });
        }

        var result = await _workspaceService.UpdateWorkspaceMemberRoleAsync(
            model.WorkspaceId,
            model.MembershipId,
            userId,
            model.Role);

        if (result.Succeeded)
        {
            TempData["Success"] = "Member role updated successfully.";
        }
        else
        {
            TempData["Error"] = result.Error ?? "Unable to update the member role.";
        }

        return RedirectToAction(nameof(Details), new { id = model.WorkspaceId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeactivateMember(DeactivateWorkspaceMemberViewModel model)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Invalid member information.";

            return RedirectToAction(nameof(Details), new { id = model.WorkspaceId });
        }

        var result = await _workspaceService.DeactivateWorkspaceMemberAsync(
            model.WorkspaceId,
            model.MembershipId,
            userId);

        if (result.Succeeded)
        {
            TempData["Success"] = "Workspace member deactivated successfully.";
        }
        else
        {
            TempData["Error"] = result.Error ?? "Unable to deactivate the member.";
        }

        return RedirectToAction(nameof(Details), new { id = model.WorkspaceId });
    }

    // ---------------------------------------------------------
    // Edit, archive and restore
    //
    // The service enforces every permission. GET Edit also checks the role
    // so a Member or Viewer gets the 403 page instead of an empty form.
    // ---------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var workspace = await _workspaceService.GetWorkspaceAsync(id, userId);
        if (workspace is null)
        {
            return NotFound();
        }

        if (!WorkspaceManagementRules.CanEdit(workspace.Role))
        {
            return Forbid();
        }

        return View(new EditWorkspaceViewModel
        {
            Id = workspace.Id,
            Name = workspace.Name,
            Description = workspace.Description
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, EditWorkspaceViewModel model)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        // The route decides which workspace is edited, not the form.
        model.Id = id;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _workspaceService.UpdateWorkspaceAsync(
            id,
            userId,
            model.Name,
            model.Description);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Error ?? "The workspace could not be updated.");

            return View(model);
        }

        TempData["Success"] = "Workspace updated successfully.";

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(Guid id)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var result = await _workspaceService.ArchiveWorkspaceAsync(id, userId);

        if (result.Succeeded)
        {
            TempData["Success"] =
                "Workspace archived. You can restore it from Archived workspaces.";
        }
        else
        {
            TempData["Error"] = result.Error ?? "Unable to archive the workspace.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unarchive(Guid id)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var result = await _workspaceService.UnarchiveWorkspaceAsync(id, userId);

        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error ?? "Unable to restore the workspace.";

            return RedirectToAction(nameof(Archived));
        }

        TempData["Success"] = "Workspace restored successfully.";

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Archived()
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var workspaces = await _workspaceService.GetArchivedWorkspacesAsync(userId);

        return View(new ArchivedWorkspaceListViewModel { Workspaces = workspaces });
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier);
    }
}
