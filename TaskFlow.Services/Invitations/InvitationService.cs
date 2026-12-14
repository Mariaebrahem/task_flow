using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Invitations.Models;
using TaskFlow.Services.Notifications;
using TaskFlow.Services.Projects;
using TaskFlow.Services.Teams;
using TaskFlow.Services.Workspaces;

namespace TaskFlow.Services.Invitations;

/// <summary>
/// One invitation pipeline for Workspace, Team and Project membership.
///
/// Sending an invitation never creates a membership. The invited account
/// only receives access after accepting, and acceptance is always executed
/// for the signed-in user: the caller passes the authenticated user id, and
/// the invitation is matched against the id/email stored when it was sent.
/// </summary>
public sealed class InvitationService : IInvitationService
{
    private readonly ApplicationDbContext _dbContext;

    public InvitationService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // ------------------------------------------------------------------
    // Sending invitations
    // ------------------------------------------------------------------

    public Task<InvitationOperationResult> InviteToWorkspaceAsync(
        Guid workspaceId,
        string actorUserId,
        string email,
        WorkspaceRole role)
    {
        return InviteToWorkspaceCoreAsync(workspaceId, actorUserId, email, role);
    }

    public Task<InvitationOperationResult> InviteToTeamAsync(
        Guid teamId,
        string actorUserId,
        string email,
        TeamRole role)
    {
        return InviteToTeamCoreAsync(teamId, actorUserId, email, role);
    }

    public Task<InvitationOperationResult> InviteToProjectAsync(
        Guid projectId,
        string actorUserId,
        string email,
        ProjectRole role)
    {
        return InviteToProjectCoreAsync(projectId, actorUserId, email, role);
    }

    private async Task<InvitationOperationResult> InviteToWorkspaceCoreAsync(
        Guid workspaceId,
        string actorUserId,
        string email,
        WorkspaceRole role)
    {
        if (workspaceId == Guid.Empty || string.IsNullOrWhiteSpace(actorUserId))
        {
            return InvitationOperationResult.Failure("Workspace not found.");
        }

        var workspace = await _dbContext.Workspaces
            .AsNoTracking()
            .Where(item => item.Id == workspaceId && !item.IsArchived)
            .Select(item => new { item.Id, item.Name })
            .SingleOrDefaultAsync();

        if (workspace is null)
        {
            return InvitationOperationResult.Failure("Workspace not found.");
        }

        var actorRole = await _dbContext.WorkspaceMembers
            .AsNoTracking()
            .Where(member =>
                member.WorkspaceId == workspaceId &&
                member.UserId == actorUserId &&
                member.IsActive)
            .Select(member => (WorkspaceRole?)member.Role)
            .SingleOrDefaultAsync();

        if (actorRole is null)
        {
            return InvitationOperationResult.Failure("Workspace not found.");
        }

        if (!Enum.IsDefined(role) ||
            !WorkspaceMemberRules.CanAssign(actorRole.Value, role))
        {
            return InvitationOperationResult.Failure(
                "You cannot assign that workspace role.");
        }

        var target = await FindTargetUserAsync(email);

        if (target is null)
        {
            return InvitationOperationResult.Failure(
                "No registered account was found with this email.");
        }

        if (target.Id == actorUserId)
        {
            return InvitationOperationResult.Failure(
                "You cannot invite yourself.");
        }

        var activeMembership = await _dbContext.WorkspaceMembers
            .AnyAsync(member =>
                member.WorkspaceId == workspaceId &&
                member.UserId == target.Id &&
                member.IsActive);

        if (activeMembership)
        {
            return InvitationOperationResult.Failure(
                "This user is already a workspace member.");
        }

        var pending = await FindPendingAsync(
            InvitationResourceType.Workspace,
            workspaceId,
            target.Id);

        if (pending is not null)
        {
            pending.InvitedRole = role;
            pending.InvitedTeamRole = null;
            pending.InvitedProjectRole = null;
            pending.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();

            return InvitationOperationResult.Success(
                pending.Id,
                alreadyPending: true);
        }

        var invitation = CreateInvitation(
            workspaceId: workspaceId,
            resourceType: InvitationResourceType.Workspace,
            resourceId: workspaceId,
            invitedEmail: target.Email ?? NormalizeDisplayEmail(email),
            invitedUserId: target.Id,
            invitedRole: role,
            invitedTeamRole: null,
            invitedProjectRole: null,
            invitedByUserId: actorUserId);

        _dbContext.WorkspaceInvitations.Add(invitation);

        var inviterName = await NotificationRecipients.DisplayNameAsync(
            _dbContext,
            actorUserId);

        AddInvitationNotification(
            invitation,
            target.Id,
            inviterName,
            resourceLabel: "workspace",
            resourceName: workspace.Name,
            roleName: role.ToString(),
            actionUrl: "/Invitation");

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return InvitationOperationResult.Failure(
                "The invitation could not be sent.");
        }

        return InvitationOperationResult.Success(invitation.Id);
    }

    private async Task<InvitationOperationResult> InviteToTeamCoreAsync(
        Guid teamId,
        string actorUserId,
        string email,
        TeamRole role)
    {
        if (teamId == Guid.Empty || string.IsNullOrWhiteSpace(actorUserId))
        {
            return InvitationOperationResult.Failure("Team not found.");
        }

        var team = await _dbContext.Teams
            .AsNoTracking()
            .ReadableBy(actorUserId)
            .Where(item => item.Id == teamId)
            .Select(item => new
            {
                item.Id,
                item.Name,
                item.WorkspaceId,
                WorkspaceName = item.Workspace.Name,
                WorkspaceRole = item.Workspace.Members
                    .Where(member =>
                        member.UserId == actorUserId &&
                        member.IsActive)
                    .Select(member => (WorkspaceRole?)member.Role)
                    .FirstOrDefault(),
                TeamRole = item.Members
                    .Where(member =>
                        member.UserId == actorUserId &&
                        member.IsActive)
                    .Select(member => (TeamRole?)member.Role)
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync();

        if (team is null)
        {
            return InvitationOperationResult.Failure("Team not found.");
        }

        if (!TeamMemberRules.CanManage(team.WorkspaceRole, team.TeamRole))
        {
            return InvitationOperationResult.Failure(
                "You do not have permission to manage team members.");
        }

        if (!Enum.IsDefined(role) ||
            !TeamMemberRules.CanAssign(team.WorkspaceRole, team.TeamRole, role))
        {
            return InvitationOperationResult.Failure(
                "You cannot assign that team role.");
        }

        var target = await FindTargetUserAsync(email);

        if (target is null)
        {
            return InvitationOperationResult.Failure(
                "No registered account was found with this email.");
        }

        if (target.Id == actorUserId)
        {
            return InvitationOperationResult.Failure(
                "You cannot invite yourself.");
        }

        if (!await IsWorkspaceMemberAsync(team.WorkspaceId, target.Id))
        {
            return InvitationOperationResult.Failure(
                "This user must join the workspace before they can be invited to a team.");
        }

        if (await _dbContext.TeamMembers.AnyAsync(member =>
                member.TeamId == teamId &&
                member.UserId == target.Id &&
                member.IsActive))
        {
            return InvitationOperationResult.Failure(
                "This user is already a team member.");
        }

        var pending = await FindPendingAsync(
            InvitationResourceType.Team,
            teamId,
            target.Id);

        if (pending is not null)
        {
            pending.InvitedTeamRole = role;
            pending.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();

            return InvitationOperationResult.Success(
                pending.Id,
                alreadyPending: true);
        }

        var invitation = CreateInvitation(
            workspaceId: team.WorkspaceId,
            resourceType: InvitationResourceType.Team,
            resourceId: teamId,
            invitedEmail: target.Email ?? NormalizeDisplayEmail(email),
            invitedUserId: target.Id,
            invitedRole: WorkspaceRole.Viewer,
            invitedTeamRole: role,
            invitedProjectRole: null,
            invitedByUserId: actorUserId);

        _dbContext.WorkspaceInvitations.Add(invitation);

        var inviterName = await NotificationRecipients.DisplayNameAsync(
            _dbContext,
            actorUserId);

        AddInvitationNotification(
            invitation,
            target.Id,
            inviterName,
            resourceLabel: "team",
            resourceName: team.Name,
            roleName: role.ToString(),
            actionUrl: "/Invitation");

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return InvitationOperationResult.Failure(
                "The invitation could not be sent.");
        }

        return InvitationOperationResult.Success(invitation.Id);
    }

    private async Task<InvitationOperationResult> InviteToProjectCoreAsync(
        Guid projectId,
        string actorUserId,
        string email,
        ProjectRole role)
    {
        if (projectId == Guid.Empty || string.IsNullOrWhiteSpace(actorUserId))
        {
            return InvitationOperationResult.Failure("Project not found.");
        }

        var project = await _dbContext.Projects
            .AsNoTracking()
            .ReadableBy(actorUserId)
            .Where(item => item.Id == projectId)
            .Select(item => new
            {
                item.Id,
                item.Name,
                WorkspaceId = item.Team.WorkspaceId,
                WorkspaceName = item.Team.Workspace.Name,
                WorkspaceRole = item.Team.Workspace.Members
                    .Where(member =>
                        member.UserId == actorUserId &&
                        member.IsActive)
                    .Select(member => (WorkspaceRole?)member.Role)
                    .FirstOrDefault(),
                ProjectRole = item.Members
                    .Where(member =>
                        member.UserId == actorUserId &&
                        member.IsActive)
                    .Select(member => (ProjectRole?)member.Role)
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync();

        if (project is null)
        {
            return InvitationOperationResult.Failure("Project not found.");
        }

        var canManage =
            project.WorkspaceRole is WorkspaceRole.Owner or WorkspaceRole.Admin ||
            (project.WorkspaceRole is not null &&
             project.WorkspaceRole != WorkspaceRole.Viewer &&
             project.ProjectRole == ProjectRole.Manager);

        if (!canManage)
        {
            return InvitationOperationResult.Failure(
                "You do not have permission to manage project members.");
        }

        if (!Enum.IsDefined(role))
        {
            return InvitationOperationResult.Failure(
                "You cannot assign that project role.");
        }

        var target = await FindTargetUserAsync(email);

        if (target is null)
        {
            return InvitationOperationResult.Failure(
                "No registered account was found with this email.");
        }

        if (target.Id == actorUserId)
        {
            return InvitationOperationResult.Failure(
                "You cannot invite yourself.");
        }

        if (!await IsWorkspaceMemberAsync(project.WorkspaceId, target.Id))
        {
            return InvitationOperationResult.Failure(
                "This user must join the workspace before they can be invited to a project.");
        }

        if (await _dbContext.ProjectMembers.AnyAsync(member =>
                member.ProjectId == projectId &&
                member.UserId == target.Id &&
                member.IsActive))
        {
            return InvitationOperationResult.Failure(
                "This user is already a project member.");
        }

        var pending = await FindPendingAsync(
            InvitationResourceType.Project,
            projectId,
            target.Id);

        if (pending is not null)
        {
            pending.InvitedProjectRole = role;
            pending.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();

            return InvitationOperationResult.Success(
                pending.Id,
                alreadyPending: true);
        }

        var invitation = CreateInvitation(
            workspaceId: project.WorkspaceId,
            resourceType: InvitationResourceType.Project,
            resourceId: projectId,
            invitedEmail: target.Email ?? NormalizeDisplayEmail(email),
            invitedUserId: target.Id,
            invitedRole: WorkspaceRole.Viewer,
            invitedTeamRole: null,
            invitedProjectRole: role,
            invitedByUserId: actorUserId);

        _dbContext.WorkspaceInvitations.Add(invitation);

        var inviterName = await NotificationRecipients.DisplayNameAsync(
            _dbContext,
            actorUserId);

        AddInvitationNotification(
            invitation,
            target.Id,
            inviterName,
            resourceLabel: "project",
            resourceName: project.Name,
            roleName: role.ToString(),
            actionUrl: "/Invitation");

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return InvitationOperationResult.Failure(
                "The invitation could not be sent.");
        }

        return InvitationOperationResult.Success(invitation.Id);
    }

    // ------------------------------------------------------------------
    // Reading invitations for the signed-in invited user
    // ------------------------------------------------------------------

    public async Task<IReadOnlyList<InvitationListItem>> GetInvitationsAsync(
        string userId,
        bool pendingOnly = false)
    {
        var normalizedEmail = await NormalizedEmailAsync(userId);

        if (normalizedEmail is null)
        {
            return Array.Empty<InvitationListItem>();
        }

        var query = _dbContext.WorkspaceInvitations
            .AsNoTracking()
            .Where(invitation =>
                invitation.InvitedUserId == userId ||
                (invitation.InvitedUserId == null &&
                 invitation.InvitedEmail == normalizedEmail));

        if (pendingOnly)
        {
            query = query.Where(invitation =>
                invitation.Status == InvitationStatus.Pending);
        }

        var rows = await query
            .OrderByDescending(invitation => invitation.CreatedAt)
            .Select(invitation => new
            {
                invitation.Id,
                invitation.ResourceType,
                invitation.ResourceId,
                invitation.WorkspaceId,
                WorkspaceName = invitation.Workspace.Name,
                TeamName = invitation.ResourceType == InvitationResourceType.Team
                    ? _dbContext.Teams
                        .Where(team => team.Id == invitation.ResourceId)
                        .Select(team => team.Name)
                        .FirstOrDefault()
                    : null,
                ProjectName = invitation.ResourceType == InvitationResourceType.Project
                    ? _dbContext.Projects
                        .Where(project => project.Id == invitation.ResourceId)
                        .Select(project => project.Name)
                        .FirstOrDefault()
                    : null,
                IsPrivate = invitation.ResourceType == InvitationResourceType.Team &&
                    _dbContext.Teams
                        .Where(team => team.Id == invitation.ResourceId)
                        .Select(team => team.IsPrivate)
                        .FirstOrDefault() ||
                    invitation.ResourceType == InvitationResourceType.Project &&
                    _dbContext.Projects
                        .Where(project => project.Id == invitation.ResourceId)
                        .Select(project => project.IsPrivate)
                        .FirstOrDefault(),
                invitation.InvitedRole,
                invitation.InvitedTeamRole,
                invitation.InvitedProjectRole,
                invitation.Status,
                invitation.CreatedAt,
                invitation.ExpiresAt,
                InviterFirstName = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.FirstName,
                InviterLastName = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.LastName,
                InviterUserName = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.UserName,
                InviterEmail = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.Email
            })
            .ToListAsync();

        return rows
            .Select(row => new InvitationListItem(
                row.Id,
                row.ResourceType,
                row.ResourceId,
                row.WorkspaceId,
                ResourceName(row.ResourceType, row.WorkspaceName, row.TeamName, row.ProjectName),
                row.WorkspaceName,
                RoleName(row.ResourceType, row.InvitedRole, row.InvitedTeamRole, row.InvitedProjectRole),
                FormatName(row.InviterFirstName, row.InviterLastName, row.InviterUserName, row.InviterEmail),
                row.Status,
                row.CreatedAt,
                row.ExpiresAt,
                row.IsPrivate))
            .ToList();
    }

    public async Task<InvitationDetails?> GetInvitationAsync(
        Guid invitationId,
        string userId)
    {
        if (invitationId == Guid.Empty)
        {
            return null;
        }

        var normalizedEmail = await NormalizedEmailAsync(userId);

        if (normalizedEmail is null)
        {
            return null;
        }

        var row = await _dbContext.WorkspaceInvitations
            .AsNoTracking()
            .Where(invitation =>
                invitation.Id == invitationId &&
                (invitation.InvitedUserId == userId ||
                 (invitation.InvitedUserId == null &&
                  invitation.InvitedEmail == normalizedEmail)))
            .Select(invitation => new
            {
                invitation.Id,
                invitation.ResourceType,
                invitation.ResourceId,
                invitation.WorkspaceId,
                WorkspaceName = invitation.Workspace.Name,
                TeamName = invitation.ResourceType == InvitationResourceType.Team
                    ? _dbContext.Teams
                        .Where(team => team.Id == invitation.ResourceId)
                        .Select(team => team.Name)
                        .FirstOrDefault()
                    : null,
                ProjectName = invitation.ResourceType == InvitationResourceType.Project
                    ? _dbContext.Projects
                        .Where(project => project.Id == invitation.ResourceId)
                        .Select(project => project.Name)
                        .FirstOrDefault()
                    : null,
                invitation.InvitedRole,
                invitation.InvitedTeamRole,
                invitation.InvitedProjectRole,
                invitation.Status,
                invitation.CreatedAt,
                invitation.ExpiresAt,
                InviterFirstName = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.FirstName,
                InviterLastName = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.LastName,
                InviterUserName = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.UserName,
                InviterEmail = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.Email
            })
            .SingleOrDefaultAsync();

        if (row is null)
        {
            return null;
        }

        return new InvitationDetails(
            row.Id,
            row.ResourceType,
            row.ResourceId,
            row.WorkspaceId,
            ResourceName(row.ResourceType, row.WorkspaceName, row.TeamName, row.ProjectName),
            row.WorkspaceName,
            RoleName(row.ResourceType, row.InvitedRole, row.InvitedTeamRole, row.InvitedProjectRole),
            FormatName(row.InviterFirstName, row.InviterLastName, row.InviterUserName, row.InviterEmail),
            row.Status,
            row.CreatedAt,
            row.ExpiresAt);
    }

    public async Task<IReadOnlyList<ResourceInvitationItem>> GetResourceInvitationsAsync(
        InvitationResourceType resourceType,
        Guid resourceId,
        string actorUserId)
    {
        if (resourceId == Guid.Empty ||
            string.IsNullOrWhiteSpace(actorUserId) ||
            !await CanManageResourceAsync(resourceType, resourceId, actorUserId))
        {
            return Array.Empty<ResourceInvitationItem>();
        }

        var rows = await _dbContext.WorkspaceInvitations
            .AsNoTracking()
            .Where(invitation =>
                invitation.ResourceType == resourceType &&
                invitation.ResourceId == resourceId &&
                (invitation.Status == InvitationStatus.Pending ||
                 invitation.Status == InvitationStatus.Expired))
            .OrderByDescending(invitation => invitation.CreatedAt)
            .Select(invitation => new
            {
                invitation.Id,
                invitation.InvitedEmail,
                invitation.InvitedRole,
                invitation.InvitedTeamRole,
                invitation.InvitedProjectRole,
                invitation.Status,
                invitation.CreatedAt,
                invitation.ExpiresAt,
                InviterFirstName = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.FirstName,
                InviterLastName = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.LastName,
                InviterUserName = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.UserName,
                InviterEmail = invitation.InvitedByUser == null
                    ? null
                    : invitation.InvitedByUser.Email
            })
            .ToListAsync();

        return rows
            .Select(row => new ResourceInvitationItem(
                row.Id,
                row.InvitedEmail,
                RoleName(resourceType, row.InvitedRole, row.InvitedTeamRole, row.InvitedProjectRole),
                FormatName(row.InviterFirstName, row.InviterLastName, row.InviterUserName, row.InviterEmail),
                row.Status,
                row.CreatedAt,
                row.ExpiresAt))
            .ToList();
    }

    // ------------------------------------------------------------------
    // Accept / decline
    // ------------------------------------------------------------------

    public async Task<InvitationActionResult> AcceptAsync(
        Guid invitationId,
        string userId)
    {
        var invitation = await FindOwnedInvitationAsync(invitationId, userId);

        if (invitation is null)
        {
            return InvitationActionResult.Failure("Invitation not found.");
        }

        if (invitation.Status == InvitationStatus.Accepted)
        {
            return InvitationActionResult.Failure(
                "This invitation has already been accepted.");
        }

        if (invitation.Status != InvitationStatus.Pending)
        {
            return InvitationActionResult.Failure(
                "This invitation is no longer available.");
        }

        if (invitation.ExpiresAt <= DateTime.UtcNow)
        {
            invitation.Status = InvitationStatus.Expired;
            invitation.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();

            return InvitationActionResult.Failure(
                "This invitation has expired.");
        }

        var resource = await LoadResourceAsync(
            invitation.ResourceType,
            invitation.ResourceId);

        if (resource is null ||
            invitation.WorkspaceId != resource.WorkspaceId)
        {
            return InvitationActionResult.Failure(
                "The invited resource is no longer available.");
        }

        if (invitation.ResourceType != InvitationResourceType.Workspace &&
            !await IsWorkspaceMemberAsync(resource.WorkspaceId, userId))
        {
            return InvitationActionResult.Failure(
                "You must be an active workspace member to accept this invitation.");
        }

        switch (invitation.ResourceType)
        {
            case InvitationResourceType.Workspace:
                await UpsertWorkspaceMembershipAsync(
                    invitation.ResourceId,
                    userId,
                    invitation.InvitedRole);
                break;

            case InvitationResourceType.Team:
                await UpsertTeamMembershipAsync(
                    invitation.ResourceId,
                    userId,
                    invitation.InvitedTeamRole ?? TeamRole.Member);
                break;

            case InvitationResourceType.Project:
                await UpsertProjectMembershipAsync(
                    invitation.ResourceId,
                    userId,
                    invitation.InvitedProjectRole ?? ProjectRole.Member);
                break;
        }

        invitation.Status = InvitationStatus.Accepted;
        invitation.AcceptedAt = DateTime.UtcNow;
        invitation.UpdatedAt = DateTime.UtcNow;

        await AddResponseNotificationAsync(
            invitation,
            userId,
            accepted: true,
            resource);

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return InvitationActionResult.Failure(
                "The invitation could not be accepted.");
        }

        return InvitationActionResult.Success(
            invitation.ResourceId,
            invitation.ResourceType);
    }

    public async Task<InvitationActionResult> DeclineAsync(
        Guid invitationId,
        string userId)
    {
        var invitation = await FindOwnedInvitationAsync(invitationId, userId);

        if (invitation is null)
        {
            return InvitationActionResult.Failure("Invitation not found.");
        }

        if (invitation.Status == InvitationStatus.Declined)
        {
            return InvitationActionResult.Failure(
                "This invitation has already been declined.");
        }

        if (invitation.Status != InvitationStatus.Pending)
        {
            return InvitationActionResult.Failure(
                "This invitation is no longer available.");
        }

        if (invitation.ExpiresAt <= DateTime.UtcNow)
        {
            invitation.Status = InvitationStatus.Expired;
            invitation.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();

            return InvitationActionResult.Failure(
                "This invitation has expired.");
        }

        var resource = await LoadResourceAsync(
            invitation.ResourceType,
            invitation.ResourceId);

        if (resource is null)
        {
            return InvitationActionResult.Failure(
                "The invited resource is no longer available.");
        }

        // Declining never creates or reactivates a membership.
        invitation.Status = InvitationStatus.Declined;
        invitation.DeclinedAt = DateTime.UtcNow;
        invitation.UpdatedAt = DateTime.UtcNow;

        await AddResponseNotificationAsync(
            invitation,
            userId,
            accepted: false,
            resource);

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return InvitationActionResult.Failure(
                "The invitation could not be declined.");
        }

        return InvitationActionResult.Success(
            invitation.ResourceId,
            invitation.ResourceType);
    }

    // ------------------------------------------------------------------
    // Cancel / resend / expiry
    // ------------------------------------------------------------------

    public async Task<InvitationOperationResult> CancelAsync(
        Guid invitationId,
        string actorUserId)
    {
        var invitation = await _dbContext.WorkspaceInvitations
            .FirstOrDefaultAsync(item => item.Id == invitationId);

        if (invitation is null)
        {
            return InvitationOperationResult.Failure("Invitation not found.");
        }

        if (!await CanManageResourceAsync(
                invitation.ResourceType,
                invitation.ResourceId,
                actorUserId))
        {
            return InvitationOperationResult.Failure(
                "You do not have permission to manage this invitation.");
        }

        if (invitation.Status != InvitationStatus.Pending)
        {
            return InvitationOperationResult.Failure(
                "Only pending invitations can be cancelled.");
        }

        invitation.Status = InvitationStatus.Cancelled;
        invitation.CancelledAt = DateTime.UtcNow;
        invitation.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return InvitationOperationResult.Failure(
                "The invitation could not be cancelled.");
        }

        return InvitationOperationResult.Success(invitation.Id);
    }

    public async Task<InvitationOperationResult> ResendAsync(
        Guid invitationId,
        string actorUserId)
    {
        var invitation = await _dbContext.WorkspaceInvitations
            .FirstOrDefaultAsync(item => item.Id == invitationId);

        if (invitation is null)
        {
            return InvitationOperationResult.Failure("Invitation not found.");
        }

        if (!await CanManageResourceAsync(
                invitation.ResourceType,
                invitation.ResourceId,
                actorUserId))
        {
            return InvitationOperationResult.Failure(
                "You do not have permission to manage this invitation.");
        }

        if (invitation.Status is InvitationStatus.Accepted or
            InvitationStatus.Declined or
            InvitationStatus.Cancelled or
            InvitationStatus.Revoked)
        {
            return InvitationOperationResult.Failure(
                "Only pending or expired invitations can be resent.");
        }

        var resource = await LoadResourceAsync(
            invitation.ResourceType,
            invitation.ResourceId);

        if (resource is null)
        {
            return InvitationOperationResult.Failure(
                "The invited resource is no longer available.");
        }

        invitation.Status = InvitationStatus.Pending;
        invitation.ExpiresAt = DateTime.UtcNow.AddDays(InvitationDefaults.ExpiryDays);
        invitation.TokenHash = NewTokenHash();
        invitation.UpdatedAt = DateTime.UtcNow;
        invitation.RevokedAt = null;

        var inviterName = await NotificationRecipients.DisplayNameAsync(
            _dbContext,
            actorUserId);

        if (!string.IsNullOrWhiteSpace(invitation.InvitedUserId))
        {
            AddInvitationNotification(
                invitation,
                invitation.InvitedUserId,
                inviterName,
                ResourceLabel(invitation.ResourceType),
                resource.Name,
                RoleName(
                    invitation.ResourceType,
                    invitation.InvitedRole,
                    invitation.InvitedTeamRole,
                    invitation.InvitedProjectRole),
                actionUrl: "/Invitation");
        }

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return InvitationOperationResult.Failure(
                "The invitation could not be resent.");
        }

        return InvitationOperationResult.Success(invitation.Id);
    }

    public async Task<int> ExpireOverdueAsync(string? userId = null)
    {
        var now = DateTime.UtcNow;

        var query = _dbContext.WorkspaceInvitations
            .Where(invitation =>
                invitation.Status == InvitationStatus.Pending &&
                invitation.ExpiresAt <= now);

        if (!string.IsNullOrWhiteSpace(userId))
        {
            var normalizedEmail = await NormalizedEmailAsync(userId);

            if (normalizedEmail is null)
            {
                return 0;
            }

            query = query.Where(invitation =>
                invitation.InvitedUserId == userId ||
                (invitation.InvitedUserId == null &&
                 invitation.InvitedEmail == normalizedEmail));
        }

        var overdue = await query.ToListAsync();

        foreach (var invitation in overdue)
        {
            invitation.Status = InvitationStatus.Expired;
            invitation.UpdatedAt = now;
        }

        if (overdue.Count > 0)
        {
            await _dbContext.SaveChangesAsync();
        }

        return overdue.Count;
    }

    // ------------------------------------------------------------------
    // Membership upserts used only on acceptance
    // ------------------------------------------------------------------

    private async System.Threading.Tasks.Task UpsertWorkspaceMembershipAsync(
        Guid workspaceId,
        string userId,
        WorkspaceRole role)
    {
        var membership = await _dbContext.WorkspaceMembers
            .FirstOrDefaultAsync(member =>
                member.WorkspaceId == workspaceId &&
                member.UserId == userId);

        if (membership is null)
        {
            _dbContext.WorkspaceMembers.Add(new WorkspaceMember
            {
                WorkspaceId = workspaceId,
                UserId = userId,
                Role = role,
                JoinedAt = DateTime.UtcNow,
                IsActive = true
            });

            return;
        }

        if (!membership.IsActive)
        {
            membership.Role = role;
            membership.IsActive = true;
            membership.JoinedAt = DateTime.UtcNow;
        }
    }

    private async System.Threading.Tasks.Task UpsertTeamMembershipAsync(
        Guid teamId,
        string userId,
        TeamRole role)
    {
        var membership = await _dbContext.TeamMembers
            .FirstOrDefaultAsync(member =>
                member.TeamId == teamId &&
                member.UserId == userId);

        if (membership is null)
        {
            _dbContext.TeamMembers.Add(new TeamMember
            {
                TeamId = teamId,
                UserId = userId,
                Role = role,
                JoinedAt = DateTime.UtcNow,
                IsActive = true
            });

            return;
        }

        if (!membership.IsActive)
        {
            membership.Role = role;
            membership.IsActive = true;
            membership.JoinedAt = DateTime.UtcNow;
        }
    }

    private async System.Threading.Tasks.Task UpsertProjectMembershipAsync(
        Guid projectId,
        string userId,
        ProjectRole role)
    {
        var membership = await _dbContext.ProjectMembers
            .FirstOrDefaultAsync(member =>
                member.ProjectId == projectId &&
                member.UserId == userId);

        if (membership is null)
        {
            _dbContext.ProjectMembers.Add(new ProjectMember
            {
                ProjectId = projectId,
                UserId = userId,
                Role = role,
                JoinedAt = DateTime.UtcNow,
                IsActive = true
            });

            return;
        }

        if (!membership.IsActive)
        {
            membership.Role = role;
            membership.IsActive = true;
            membership.JoinedAt = DateTime.UtcNow;
        }
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private sealed record TargetUser(
        string Id,
        string? Email);

    private sealed record ResourceContext(
        string Name,
        Guid WorkspaceId);

    private async Task<TargetUser?> FindTargetUserAsync(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var trimmed = email.Trim();

        if (trimmed.Length > 320 || !trimmed.Contains('@'))
        {
            return null;
        }

        var normalized = trimmed.ToUpperInvariant();

        return await _dbContext.Users
            .AsNoTracking()
            .Where(user => user.NormalizedEmail == normalized)
            .Select(user => new TargetUser(user.Id, user.Email))
            .FirstOrDefaultAsync();
    }

    private async Task<string?> NormalizedEmailAsync(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return await _dbContext.Users
            .AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.NormalizedEmail)
            .FirstOrDefaultAsync();
    }

    private async Task<bool> IsWorkspaceMemberAsync(
        Guid workspaceId,
        string userId)
    {
        return await _dbContext.WorkspaceMembers
            .AnyAsync(member =>
                member.WorkspaceId == workspaceId &&
                member.UserId == userId &&
                member.IsActive);
    }

    private async Task<WorkspaceInvitation?> FindPendingAsync(
        InvitationResourceType resourceType,
        Guid resourceId,
        string invitedUserId)
    {
        var now = DateTime.UtcNow;

        var pending = await _dbContext.WorkspaceInvitations
            .Where(invitation =>
                invitation.ResourceType == resourceType &&
                invitation.ResourceId == resourceId &&
                invitation.InvitedUserId == invitedUserId &&
                invitation.Status == InvitationStatus.Pending)
            .ToListAsync();

        foreach (var stale in pending.Where(item => item.ExpiresAt <= now))
        {
            stale.Status = InvitationStatus.Expired;
            stale.UpdatedAt = now;
        }

        return pending.FirstOrDefault(item => item.ExpiresAt > now);
    }

    private async Task<WorkspaceInvitation?> FindOwnedInvitationAsync(
        Guid invitationId,
        string userId)
    {
        if (invitationId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var normalizedEmail = await NormalizedEmailAsync(userId);

        if (normalizedEmail is null)
        {
            return null;
        }

        return await _dbContext.WorkspaceInvitations
            .FirstOrDefaultAsync(invitation =>
                invitation.Id == invitationId &&
                (invitation.InvitedUserId == userId ||
                 (invitation.InvitedUserId == null &&
                  invitation.InvitedEmail == normalizedEmail)));
    }

    private async Task<ResourceContext?> LoadResourceAsync(
        InvitationResourceType resourceType,
        Guid resourceId)
    {
        switch (resourceType)
        {
            case InvitationResourceType.Workspace:
                return await _dbContext.Workspaces
                    .AsNoTracking()
                    .Where(workspace =>
                        workspace.Id == resourceId &&
                        !workspace.IsArchived)
                    .Select(workspace => new ResourceContext(
                        workspace.Name,
                        workspace.Id))
                    .SingleOrDefaultAsync();

            case InvitationResourceType.Team:
                return await _dbContext.Teams
                    .AsNoTracking()
                    .Where(team =>
                        team.Id == resourceId &&
                        !team.IsArchived &&
                        !team.Workspace.IsArchived)
                    .Select(team => new ResourceContext(
                        team.Name,
                        team.WorkspaceId))
                    .SingleOrDefaultAsync();

            case InvitationResourceType.Project:
                return await _dbContext.Projects
                    .AsNoTracking()
                    .Where(project =>
                        project.Id == resourceId &&
                        !project.IsArchived &&
                        !project.Team.IsArchived &&
                        !project.Team.Workspace.IsArchived)
                    .Select(project => new ResourceContext(
                        project.Name,
                        project.Team.WorkspaceId))
                    .SingleOrDefaultAsync();

            default:
                return null;
        }
    }

    private async Task<bool> CanManageResourceAsync(
        InvitationResourceType resourceType,
        Guid resourceId,
        string actorUserId)
    {
        if (string.IsNullOrWhiteSpace(actorUserId) ||
            resourceId == Guid.Empty)
        {
            return false;
        }

        switch (resourceType)
        {
            case InvitationResourceType.Workspace:
                return await _dbContext.WorkspaceMembers
                    .AsNoTracking()
                    .AnyAsync(member =>
                        member.WorkspaceId == resourceId &&
                        member.UserId == actorUserId &&
                        member.IsActive &&
                        (member.Role == WorkspaceRole.Owner ||
                         member.Role == WorkspaceRole.Admin));

            case InvitationResourceType.Team:
            {
                var team = await _dbContext.Teams
                    .AsNoTracking()
                    .ReadableBy(actorUserId)
                    .Where(item => item.Id == resourceId)
                    .Select(item => new
                    {
                        WorkspaceRole = item.Workspace.Members
                            .Where(member =>
                                member.UserId == actorUserId &&
                                member.IsActive)
                            .Select(member => (WorkspaceRole?)member.Role)
                            .FirstOrDefault(),
                        TeamRole = item.Members
                            .Where(member =>
                                member.UserId == actorUserId &&
                                member.IsActive)
                            .Select(member => (TeamRole?)member.Role)
                            .FirstOrDefault()
                    })
                    .SingleOrDefaultAsync();

                return team is not null &&
                    TeamMemberRules.CanManage(
                        team.WorkspaceRole,
                        team.TeamRole);
            }

            case InvitationResourceType.Project:
                return await _dbContext.Projects
                    .AsNoTracking()
                    .ManageableBy(actorUserId)
                    .AnyAsync(project => project.Id == resourceId);

            default:
                return false;
        }
    }

    private async System.Threading.Tasks.Task AddResponseNotificationAsync(
        WorkspaceInvitation invitation,
        string userId,
        bool accepted,
        ResourceContext resource)
    {
        if (string.IsNullOrWhiteSpace(invitation.InvitedByUserId) ||
            invitation.InvitedByUserId == userId)
        {
            return;
        }

        var actorName = await NotificationRecipients.DisplayNameAsync(
            _dbContext,
            userId);

        var roleName = RoleName(
            invitation.ResourceType,
            invitation.InvitedRole,
            invitation.InvitedTeamRole,
            invitation.InvitedProjectRole);

        var resourceLabel = ResourceLabel(invitation.ResourceType);

        var relatedType = invitation.ResourceType switch
        {
            InvitationResourceType.Workspace => ActivityEntityTypes.Workspace,
            InvitationResourceType.Team => ActivityEntityTypes.Team,
            _ => ActivityEntityTypes.Project
        };

        _dbContext.AddNotification(
            userId: invitation.InvitedByUserId,
            type: accepted
                ? NotificationType.InvitationAccepted
                : NotificationType.InvitationDeclined,
            title: accepted ? "Invitation accepted" : "Invitation declined",
            message: accepted
                ? $"{actorName} accepted your invitation to join the {resourceLabel} \"{resource.Name}\" as {roleName}."
                : $"{actorName} declined your invitation to join the {resourceLabel} \"{resource.Name}\".",
            relatedEntityType: relatedType,
            relatedEntityId: invitation.ResourceId,
            actionUrl: ResourceUrl(
                invitation.ResourceType,
                invitation.ResourceId));
    }

    private void AddInvitationNotification(
        WorkspaceInvitation invitation,
        string userId,
        string inviterName,
        string resourceLabel,
        string resourceName,
        string roleName,
        string actionUrl)
    {
        _dbContext.AddNotification(
            userId: userId,
            type: InvitationType(invitation.ResourceType),
            title: $"{Capitalize(resourceLabel)} invitation",
            message: $"{inviterName} invited you to join the {resourceLabel} \"{resourceName}\" as {roleName}. Sent {DateTime.UtcNow:yyyy-MM-dd}. Expires {invitation.ExpiresAt:yyyy-MM-dd}.",
            relatedEntityType: InvitationEntityTypes.Invitation,
            relatedEntityId: invitation.Id,
            actionUrl: actionUrl);
    }

    private static WorkspaceInvitation CreateInvitation(
        Guid workspaceId,
        InvitationResourceType resourceType,
        Guid resourceId,
        string invitedEmail,
        string invitedUserId,
        WorkspaceRole invitedRole,
        TeamRole? invitedTeamRole,
        ProjectRole? invitedProjectRole,
        string invitedByUserId)
    {
        return new WorkspaceInvitation
        {
            WorkspaceId = workspaceId,
            ResourceType = resourceType,
            ResourceId = resourceId,
            InvitedEmail = invitedEmail,
            InvitedUserId = invitedUserId,
            InvitedRole = invitedRole,
            InvitedTeamRole = invitedTeamRole,
            InvitedProjectRole = invitedProjectRole,
            TokenHash = NewTokenHash(),
            ExpiresAt = DateTime.UtcNow.AddDays(InvitationDefaults.ExpiryDays),
            Status = InvitationStatus.Pending,
            InvitedByUserId = invitedByUserId,
            CreatedAt = DateTime.UtcNow
        };
    }

    private static NotificationType InvitationType(
        InvitationResourceType resourceType)
    {
        return resourceType switch
        {
            InvitationResourceType.Team => NotificationType.TeamInvitation,
            InvitationResourceType.Project => NotificationType.ProjectInvitation,
            _ => NotificationType.WorkspaceInvitation
        };
    }

    private static string ResourceLabel(
        InvitationResourceType resourceType)
    {
        return resourceType switch
        {
            InvitationResourceType.Team => "team",
            InvitationResourceType.Project => "project",
            _ => "workspace"
        };
    }

    private static string ResourceUrl(
        InvitationResourceType resourceType,
        Guid resourceId)
    {
        return resourceType switch
        {
            InvitationResourceType.Team => $"/Team/Details/{resourceId}",
            InvitationResourceType.Project => $"/Project/Details/{resourceId}",
            _ => $"/Workspace/Details/{resourceId}"
        };
    }

    private static string ResourceName(
        InvitationResourceType resourceType,
        string workspaceName,
        string? teamName,
        string? projectName)
    {
        return resourceType switch
        {
            InvitationResourceType.Team => teamName ?? "(removed team)",
            InvitationResourceType.Project => projectName ?? "(removed project)",
            _ => workspaceName
        };
    }

    private static string RoleName(
        InvitationResourceType resourceType,
        WorkspaceRole workspaceRole,
        TeamRole? teamRole,
        ProjectRole? projectRole)
    {
        return resourceType switch
        {
            InvitationResourceType.Team => (teamRole ?? TeamRole.Member).ToString(),
            InvitationResourceType.Project => (projectRole ?? ProjectRole.Member).ToString(),
            _ => workspaceRole.ToString()
        };
    }

    private static string FormatName(
        string? firstName,
        string? lastName,
        string? userName,
        string? email)
    {
        var name = $"{firstName} {lastName}".Trim();

        if (name.Length > 0)
        {
            return name;
        }

        if (!string.IsNullOrWhiteSpace(userName))
        {
            return userName;
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            return email;
        }

        return "System";
    }

    private static string Capitalize(string value)
    {
        return value.Length == 0
            ? value
            : char.ToUpperInvariant(value[0]) + value[1..];
    }

    private static string NormalizeDisplayEmail(string email)
    {
        return email.Trim();
    }

    private static string NewTokenHash()
    {
        return Convert.ToHexString(
                RandomNumberGenerator.GetBytes(32))
            .ToLowerInvariant();
    }
}
