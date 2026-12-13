using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Notifications;
using TaskFlow.Services.Teams.Models;
using TaskFlow.Services.Workspaces.Models;

namespace TaskFlow.Services.Teams;

public sealed class TeamService : ITeamService
{
    private readonly ApplicationDbContext _dbContext;

    public TeamService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<TeamListItem>> GetTeamsAsync(Guid workspaceId, string userId)
    {
        if (workspaceId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<TeamListItem>();
        }

        return await _dbContext.Teams
            .AsNoTracking()
            .Where(team => team.WorkspaceId == workspaceId)
            .ReadableBy(userId)
            .OrderBy(team => team.Name)
            .Select(team => new TeamListItem(
                team.Id,
                team.WorkspaceId,
                team.Name,
                team.Description,
                team.IsPrivate,
                team.Members
                    .Where(member => member.UserId == userId && member.IsActive)
                    .Select(member => (TeamRole?)member.Role)
                    .FirstOrDefault()))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<TeamListItem>> GetTeamsForWorkspacesAsync(
        IReadOnlyCollection<Guid> workspaceIds,
        string userId)
    {
        if (workspaceIds is null ||
            workspaceIds.Count == 0 ||
            string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<TeamListItem>();
        }

        return await _dbContext.Teams
            .AsNoTracking()
            .Where(team => workspaceIds.Contains(team.WorkspaceId))
            .ReadableBy(userId)
            .OrderBy(team => team.Name)
            .Select(team => new TeamListItem(
                team.Id,
                team.WorkspaceId,
                team.Name,
                team.Description,
                team.IsPrivate,
                team.Members
                    .Where(member => member.UserId == userId && member.IsActive)
                    .Select(member => (TeamRole?)member.Role)
                    .FirstOrDefault()))
            .ToListAsync();
    }

    public async Task<TeamDetails?> GetTeamAsync(
        Guid teamId,
        Guid? expectedWorkspaceId,
        string userId)
    {
        if (teamId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var query = _dbContext.Teams
            .AsNoTracking()
            .Where(team => team.Id == teamId);

        if (expectedWorkspaceId.HasValue)
        {
            query = query.Where(team => team.WorkspaceId == expectedWorkspaceId.Value);
        }

        return await query
            .ReadableBy(userId)
            .Select(team => new TeamDetails(
                team.Id,
                team.WorkspaceId,
                team.Workspace.Name,
                team.Name,
                team.Description,
                team.IsPrivate,
                team.Members
                    .Where(member => member.UserId == userId && member.IsActive)
                    .Select(member => (TeamRole?)member.Role)
                    .FirstOrDefault()))
            .SingleOrDefaultAsync();
    }

    public async Task<IReadOnlyList<TeamMemberItem>> GetTeamMembersAsync(
        Guid teamId,
        string userId)
    {
        if (teamId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<TeamMemberItem>();
        }

        var state = await GetTeamAccessStateAsync(teamId, userId);

        if (state is null ||
            !state.IsVisible ||
            state.IsTeamArchived ||
            state.IsWorkspaceArchived)
        {
            return Array.Empty<TeamMemberItem>();
        }

        var members = await _dbContext.TeamMembers
            .AsNoTracking()
            .Where(member => member.TeamId == teamId)
            .OrderByDescending(member => member.IsActive)
            .ThenBy(member => member.Role)
            .ThenBy(member => member.User.UserName)
            .Select(member => new
            {
                member.Id,
                member.UserId,
                member.User.FirstName,
                member.User.LastName,
                member.User.UserName,
                member.User.Email,
                member.Role,
                member.IsActive,
                member.JoinedAt
            })
            .ToListAsync();

        return members
            .Select(member => new TeamMemberItem(
                member.Id,
                member.UserId,
                BuildDisplayName(
                    member.FirstName,
                    member.LastName,
                    member.UserName,
                    member.Email,
                    member.UserId),
                member.Email ?? string.Empty,
                member.Role,
                member.IsActive,
                member.JoinedAt,
                member.UserId == userId,
                member.IsActive &&
                TeamMemberRules.CanManageMember(
                    state.WorkspaceMemberRole,
                    state.TeamMemberRole,
                    member.Role)))
            .ToList();
    }

    // Prefer "First Last", then the account name, then the email address.
    private static string BuildDisplayName(
        string? firstName,
        string? lastName,
        string? userName,
        string? email,
        string userId)
    {
        var fullName = $"{firstName} {lastName}".Trim();

        if (fullName.Length > 0)
        {
            return fullName;
        }

        if (!string.IsNullOrWhiteSpace(userName))
        {
            return userName;
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            return email;
        }

        return userId;
    }

    public async Task<WorkspaceMemberOperationResult> AddTeamMemberAsync(
        Guid teamId,
        string actorUserId,
        string email,
        TeamRole role)
    {
        var team = await GetActiveTeamAsync(teamId);

        if (team is null)
        {
            return WorkspaceMemberOperationResult.Failure("Team not found.");
        }

        var state = await GetTeamAccessStateAsync(teamId, actorUserId);

        if (state is null ||
            !state.IsVisible ||
            !TeamMemberRules.CanManage(
                state.WorkspaceMemberRole,
                state.TeamMemberRole))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to manage team members.");
        }

        if (!Enum.IsDefined(role))
        {
            return WorkspaceMemberOperationResult.Failure(
                "Invalid team role.");
        }

        if (!TeamMemberRules.CanAssign(
                state.WorkspaceMemberRole,
                state.TeamMemberRole,
                role))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You cannot assign that team role.");
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            return WorkspaceMemberOperationResult.Failure(
                "Please enter a valid email address.");
        }

        var normalizedEmail = email.Trim().ToUpperInvariant();

        var targetUser = await _dbContext.Users
            .FirstOrDefaultAsync(user =>
                user.NormalizedEmail == normalizedEmail);

        if (targetUser is null)
        {
            return WorkspaceMemberOperationResult.Failure(
                "No registered account was found with this email.");
        }

        var existingMembership = await _dbContext.TeamMembers
            .FirstOrDefaultAsync(member =>
                member.TeamId == teamId &&
                member.UserId == targetUser.Id);

        if (existingMembership is not null)
        {
            if (existingMembership.IsActive)
            {
                return WorkspaceMemberOperationResult.Failure(
                    "This user is already a team member.");
            }

            existingMembership.Role = role;
            existingMembership.IsActive = true;
            existingMembership.JoinedAt = DateTime.UtcNow;
        }
        else
        {
            _dbContext.TeamMembers.Add(new TeamMember
            {
                TeamId = teamId,
                UserId = targetUser.Id,
                Role = role,
                JoinedAt = DateTime.UtcNow,
                IsActive = true
            });
        }

        if (targetUser.Id != actorUserId)
        {
            var actorName = await NotificationRecipients.DisplayNameAsync(
                _dbContext, actorUserId);

            _dbContext.AddNotification(
                userId: targetUser.Id,
                type: NotificationType.TeamMembership,
                title: "Added to team",
                message: $"{actorName} added you to \"{team.Name}\" as {role}.",
                relatedEntityType: ActivityEntityTypes.Team,
                relatedEntityId: teamId,
                actionUrl: $"/Team/Details/{teamId}");
        }

        try
        {
            await _dbContext.SaveChangesAsync();

            return WorkspaceMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return WorkspaceMemberOperationResult.Failure(
                "The team member could not be added.");
        }
    }

    public async Task<WorkspaceMemberOperationResult> UpdateTeamMemberRoleAsync(
        Guid teamId,
        Guid membershipId,
        string actorUserId,
        TeamRole role)
    {
        var team = await GetActiveTeamAsync(teamId);

        if (team is null)
        {
            return WorkspaceMemberOperationResult.Failure("Team not found.");
        }

        var state = await GetTeamAccessStateAsync(teamId, actorUserId);

        if (state is null ||
            !state.IsVisible ||
            !TeamMemberRules.CanManage(
                state.WorkspaceMemberRole,
                state.TeamMemberRole))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to manage team members.");
        }

        if (!Enum.IsDefined(role))
        {
            return WorkspaceMemberOperationResult.Failure(
                "Invalid team role.");
        }

        var membership = await _dbContext.TeamMembers
            .FirstOrDefaultAsync(member =>
                member.Id == membershipId &&
                member.TeamId == teamId &&
                member.IsActive);

        if (membership is null)
        {
            return WorkspaceMemberOperationResult.Failure(
                "Active team membership not found.");
        }

        if (!TeamMemberRules.CanManageMember(
                state.WorkspaceMemberRole,
                state.TeamMemberRole,
                membership.Role))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You cannot change this member's role.");
        }

        if (!TeamMemberRules.CanAssign(
                state.WorkspaceMemberRole,
                state.TeamMemberRole,
                role))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You cannot assign that team role.");
        }

        if (membership.UserId == actorUserId &&
            membership.Role == TeamRole.Lead &&
            role != TeamRole.Lead)
        {
            return WorkspaceMemberOperationResult.Failure(
                "You cannot remove your own Team Lead role.");
        }

        if (membership.Role == TeamRole.Lead && role != TeamRole.Lead)
        {
            var leadCount = await _dbContext.TeamMembers
                .CountAsync(member =>
                    member.TeamId == teamId &&
                    member.IsActive &&
                    member.Role == TeamRole.Lead);

            if (leadCount <= 1)
            {
                return WorkspaceMemberOperationResult.Failure(
                    "The team must have at least one active Lead.");
            }
        }

        var previousRole = membership.Role;
        membership.Role = role;

        if (previousRole != role && membership.UserId != actorUserId)
        {
            var actorName = await NotificationRecipients.DisplayNameAsync(
                _dbContext, actorUserId);

            _dbContext.AddNotification(
                userId: membership.UserId,
                type: NotificationType.RoleChange,
                title: "Team role changed",
                message: $"{actorName} changed your role in \"{team.Name}\" to {role}.",
                relatedEntityType: ActivityEntityTypes.Team,
                relatedEntityId: teamId,
                actionUrl: $"/Team/Details/{teamId}");
        }

        try
        {
            await _dbContext.SaveChangesAsync();

            return WorkspaceMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return WorkspaceMemberOperationResult.Failure(
                "The member role could not be updated.");
        }
    }

    public async Task<WorkspaceMemberOperationResult> DeactivateTeamMemberAsync(
        Guid teamId,
        Guid membershipId,
        string actorUserId)
    {
        var team = await GetActiveTeamAsync(teamId);

        if (team is null)
        {
            return WorkspaceMemberOperationResult.Failure("Team not found.");
        }

        var state = await GetTeamAccessStateAsync(teamId, actorUserId);

        if (state is null ||
            !state.IsVisible ||
            !TeamMemberRules.CanManage(
                state.WorkspaceMemberRole,
                state.TeamMemberRole))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to manage team members.");
        }

        var membership = await _dbContext.TeamMembers
            .FirstOrDefaultAsync(member =>
                member.Id == membershipId &&
                member.TeamId == teamId &&
                member.IsActive);

        if (membership is null)
        {
            return WorkspaceMemberOperationResult.Failure(
                "Active team membership not found.");
        }

        if (!TeamMemberRules.CanManageMember(
                state.WorkspaceMemberRole,
                state.TeamMemberRole,
                membership.Role))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You cannot deactivate this member.");
        }

        if (membership.UserId == actorUserId)
        {
            return WorkspaceMemberOperationResult.Failure(
                "You cannot deactivate your own team membership.");
        }

        if (membership.Role == TeamRole.Lead)
        {
            var leadCount = await _dbContext.TeamMembers
                .CountAsync(member =>
                    member.TeamId == teamId &&
                    member.IsActive &&
                    member.Role == TeamRole.Lead);

            if (leadCount <= 1)
            {
                return WorkspaceMemberOperationResult.Failure(
                    "The last active Team Lead cannot be deactivated.");
            }
        }

        membership.IsActive = false;

        if (membership.UserId != actorUserId)
        {
            var actorName = await NotificationRecipients.DisplayNameAsync(
                _dbContext, actorUserId);

            _dbContext.AddNotification(
                userId: membership.UserId,
                type: NotificationType.TeamMembership,
                title: "Removed from team",
                message: $"{actorName} removed you from \"{team.Name}\".",
                relatedEntityType: ActivityEntityTypes.Team,
                relatedEntityId: teamId,
                actionUrl: $"/Team/Details/{teamId}");
        }

        try
        {
            await _dbContext.SaveChangesAsync();

            return WorkspaceMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return WorkspaceMemberOperationResult.Failure(
                "The team member could not be deactivated.");
        }
    }

    // Loads a non-archived team and its workspace.
    private async Task<Team?> GetActiveTeamAsync(Guid teamId)
    {
        if (teamId == Guid.Empty)
        {
            return null;
        }

        return await _dbContext.Teams
            .Include(team => team.Workspace)
            .FirstOrDefaultAsync(team =>
                team.Id == teamId &&
                !team.IsArchived &&
                !team.Workspace.IsArchived);
    }

    public async Task<TeamCreationResult> CreateTeamAsync(
        Guid workspaceId,
        string userId,
        string name,
        string? description,
        bool isPrivate = false)
    {
        if (workspaceId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return TeamCreationResult.Failure("A valid workspace and authenticated user are required.");
        }

        var trimmedName = name.Trim();
        if (trimmedName.Length == 0 || trimmedName.Length > 150)
        {
            return TeamCreationResult.Failure("Team name must be between 1 and 150 characters.");
        }

        var normalizedDescription = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();
        if (normalizedDescription?.Length > 1000)
        {
            return TeamCreationResult.Failure("Team description cannot exceed 1000 characters.");
        }

        var canCreate = await _dbContext.WorkspaceMembers
            .AnyAsync(member =>
                member.WorkspaceId == workspaceId &&
                member.UserId == userId &&
                member.IsActive &&
                !member.Workspace.IsArchived &&
                (member.Role == WorkspaceRole.Owner || member.Role == WorkspaceRole.Admin));
        if (!canCreate)
        {
            return TeamCreationResult.Failure("You do not have permission to create teams in this workspace.");
        }

        var team = new Team
        {
            WorkspaceId = workspaceId,
            Name = trimmedName,
            Description = normalizedDescription,
            CreatedAt = DateTime.UtcNow,
            IsArchived = false,
            IsPrivate = isPrivate
        };

        var membership = new TeamMember
        {
            Team = team,
            UserId = userId,
            Role = TeamRole.Lead,
            JoinedAt = DateTime.UtcNow,
            IsActive = true
        };

        _dbContext.Teams.Add(team);
        _dbContext.TeamMembers.Add(membership);

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: workspaceId,
            projectId: null,
            entityType: ActivityEntityTypes.Team,
            entityId: team.Id,
            actionType: ActivityActionType.Created,
            description: $"Team \"{trimmedName}\" was created.");

        try
        {
            await _dbContext.SaveChangesAsync();
            return TeamCreationResult.Success(team.Id);
        }
        catch (DbUpdateException)
        {
            return TeamCreationResult.Failure("The team could not be created.");
        }
    }

    // ---------------------------------------------------------
    // Edit, archive and restore
    //
    // Who may do what lives in TeamManagementRules. A user who cannot see
    // the team at all always gets "Team not found." so its existence is
    // never revealed.
    // ---------------------------------------------------------

    public async Task<TeamManagementAccess?> GetTeamManagementAccessAsync(
        Guid teamId,
        string userId)
    {
        var state = await GetTeamAccessStateAsync(teamId, userId);

        if (state is null ||
            !state.IsVisible ||
            state.IsTeamArchived ||
            state.IsWorkspaceArchived)
        {
            return null;
        }

        return new TeamManagementAccess(
            TeamManagementRules.CanEdit(state.WorkspaceMemberRole, state.TeamMemberRole),
            TeamManagementRules.CanArchive(state.WorkspaceMemberRole),
            TeamMemberRules.CanManage(state.WorkspaceMemberRole, state.TeamMemberRole),
            TeamMemberRules.AssignableRoles(state.WorkspaceMemberRole, state.TeamMemberRole));
    }

    public async Task<WorkspaceMemberOperationResult> UpdateTeamAsync(
        Guid teamId,
        string userId,
        string name,
        string? description,
        bool isPrivate)
    {
        var state = await GetTeamAccessStateAsync(teamId, userId);

        if (state is null ||
            !state.IsVisible ||
            state.IsTeamArchived ||
            state.IsWorkspaceArchived)
        {
            return WorkspaceMemberOperationResult.Failure("Team not found.");
        }

        if (!TeamManagementRules.CanEdit(state.WorkspaceMemberRole, state.TeamMemberRole))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to edit this team.");
        }

        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length == 0 || trimmedName.Length > 150)
        {
            return WorkspaceMemberOperationResult.Failure(
                "Team name must be between 1 and 150 characters.");
        }

        var normalizedDescription = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();
        if (normalizedDescription?.Length > 1000)
        {
            return WorkspaceMemberOperationResult.Failure(
                "Team description cannot exceed 1000 characters.");
        }

        var team = await _dbContext.Teams
            .FirstOrDefaultAsync(item =>
                item.Id == teamId &&
                !item.IsArchived &&
                !item.Workspace.IsArchived);

        if (team is null)
        {
            return WorkspaceMemberOperationResult.Failure("Team not found.");
        }

        team.Name = trimmedName;
        team.Description = normalizedDescription;
        team.IsPrivate = isPrivate;
        team.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: team.WorkspaceId,
            projectId: null,
            entityType: ActivityEntityTypes.Team,
            entityId: team.Id,
            actionType: ActivityActionType.Updated,
            description: $"Team \"{trimmedName}\" was updated.");

        await NotifyTeamAudienceAsync(
            team.Id,
            userId,
            NotificationType.TeamUpdate,
            "Team updated",
            actorName => $"{actorName} updated team \"{trimmedName}\".",
            $"/Team/Details/{team.Id}");

        try
        {
            await _dbContext.SaveChangesAsync();

            return WorkspaceMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return WorkspaceMemberOperationResult.Failure(
                "The team could not be updated.");
        }
    }

    public async Task<WorkspaceMemberOperationResult> ArchiveTeamAsync(
        Guid teamId,
        string userId)
    {
        var state = await GetTeamAccessStateAsync(teamId, userId);

        if (state is null ||
            !state.IsVisible ||
            state.IsWorkspaceArchived)
        {
            return WorkspaceMemberOperationResult.Failure("Team not found.");
        }

        if (!TeamManagementRules.CanArchive(state.WorkspaceMemberRole))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to archive this team.");
        }

        if (state.IsTeamArchived)
        {
            return WorkspaceMemberOperationResult.Failure(
                "This team is already archived.");
        }

        var team = await _dbContext.Teams
            .FirstOrDefaultAsync(item =>
                item.Id == teamId && !item.IsArchived);

        if (team is null)
        {
            return WorkspaceMemberOperationResult.Failure(
                "This team is already archived.");
        }

        team.IsArchived = true;
        team.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: team.WorkspaceId,
            projectId: null,
            entityType: ActivityEntityTypes.Team,
            entityId: team.Id,
            actionType: ActivityActionType.Archived,
            description: $"Team \"{team.Name}\" was archived.");

        await NotifyTeamAudienceAsync(
            team.Id,
            userId,
            NotificationType.TeamArchived,
            "Team archived",
            actorName => $"{actorName} archived team \"{team.Name}\".",
            $"/Team/Archived?workspaceId={team.WorkspaceId}");

        try
        {
            await _dbContext.SaveChangesAsync();

            return WorkspaceMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return WorkspaceMemberOperationResult.Failure(
                "The team could not be archived.");
        }
    }

    public async Task<WorkspaceMemberOperationResult> UnarchiveTeamAsync(
        Guid teamId,
        string userId)
    {
        var state = await GetTeamAccessStateAsync(teamId, userId);

        if (state is null ||
            !state.IsVisible ||
            state.IsWorkspaceArchived)
        {
            return WorkspaceMemberOperationResult.Failure("Team not found.");
        }

        if (!TeamManagementRules.CanUnarchive(state.WorkspaceMemberRole))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to restore this team.");
        }

        if (!state.IsTeamArchived)
        {
            return WorkspaceMemberOperationResult.Failure(
                "This team is not archived.");
        }

        var team = await _dbContext.Teams
            .FirstOrDefaultAsync(item =>
                item.Id == teamId && item.IsArchived);

        if (team is null)
        {
            return WorkspaceMemberOperationResult.Failure(
                "This team is not archived.");
        }

        team.IsArchived = false;
        team.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: team.WorkspaceId,
            projectId: null,
            entityType: ActivityEntityTypes.Team,
            entityId: team.Id,
            actionType: ActivityActionType.Restored,
            description: $"Team \"{team.Name}\" was restored.");

        await NotifyTeamAudienceAsync(
            team.Id,
            userId,
            NotificationType.TeamRestored,
            "Team restored",
            actorName => $"{actorName} restored team \"{team.Name}\".",
            $"/Team/Details/{team.Id}");

        try
        {
            await _dbContext.SaveChangesAsync();

            return WorkspaceMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return WorkspaceMemberOperationResult.Failure(
                "The team could not be restored.");
        }
    }

    public async Task<IReadOnlyList<ArchivedTeamItem>> GetArchivedTeamsAsync(
        Guid workspaceId,
        string userId)
    {
        if (workspaceId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<ArchivedTeamItem>();
        }

        return await _dbContext.Teams
            .AsNoTracking()
            .Where(team =>
                team.WorkspaceId == workspaceId &&
                team.IsArchived &&
                !team.Workspace.IsArchived &&
                team.Workspace.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive &&
                    (member.Role == WorkspaceRole.Owner ||
                     member.Role == WorkspaceRole.Admin)))
            .OrderBy(team => team.Name)
            .Select(team => new ArchivedTeamItem(
                team.Id,
                team.WorkspaceId,
                team.Name,
                team.Description,
                team.UpdatedAt))
            .ToListAsync();
    }

    // The user's roles around one team, including archived teams (restoring
    // needs to see them). Null when the team does not exist.
    private async System.Threading.Tasks.Task NotifyTeamAudienceAsync(
        Guid teamId,
        string actorUserId,
        NotificationType type,
        string title,
        Func<string, string> buildMessage,
        string actionUrl)
    {
        var recipients = NotificationRecipients.Excluding(
            await NotificationRecipients.TeamMembersAsync(_dbContext, teamId),
            actorUserId);

        if (recipients.Count == 0)
        {
            return;
        }

        var actorName = await NotificationRecipients.DisplayNameAsync(
            _dbContext, actorUserId);
        var message = buildMessage(actorName);

        foreach (var recipientId in recipients)
        {
            _dbContext.AddNotification(
                userId: recipientId,
                type: type,
                title: title,
                message: message,
                relatedEntityType: ActivityEntityTypes.Team,
                relatedEntityId: teamId,
                actionUrl: actionUrl);
        }
    }

    private async Task<TeamAccessState?> GetTeamAccessStateAsync(
        Guid teamId,
        string userId)
    {
        if (teamId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return await _dbContext.Teams
            .AsNoTracking()
            .Where(team => team.Id == teamId)
            .Select(team => new TeamAccessState(
                team.Workspace.Members
                    .Where(member => member.UserId == userId && member.IsActive)
                    .Select(member => (WorkspaceRole?)member.Role)
                    .FirstOrDefault(),
                team.Members
                    .Where(member => member.UserId == userId && member.IsActive)
                    .Select(member => (TeamRole?)member.Role)
                    .FirstOrDefault(),
                team.IsArchived,
                team.IsPrivate,
                team.Workspace.IsArchived))
            .SingleOrDefaultAsync();
    }

    // A user can see a standard team as soon as they are an active workspace
    // member. A private team requires a Workspace Owner/Admin role or an
    // active team membership.
    private sealed record TeamAccessState(
        WorkspaceRole? WorkspaceMemberRole,
        TeamRole? TeamMemberRole,
        bool IsTeamArchived,
        bool IsPrivate,
        bool IsWorkspaceArchived)
    {
        public bool IsVisible =>
            WorkspaceMemberRole is WorkspaceRole.Owner or WorkspaceRole.Admin ||
            (WorkspaceMemberRole is not null &&
             TeamMemberRole is not null) ||
            (WorkspaceMemberRole is not null && !IsPrivate);
    }
}
