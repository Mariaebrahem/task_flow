using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Notifications;
using TaskFlow.Services.Workspaces.Models;

namespace TaskFlow.Services.Workspaces;

public sealed class WorkspaceService : IWorkspaceService
{
    private readonly ApplicationDbContext _dbContext;

    public WorkspaceService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<WorkspaceListItem>> GetUserWorkspacesAsync(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<WorkspaceListItem>();
        }

        return await _dbContext.WorkspaceMembers
            .AsNoTracking()
            .Where(member =>
                member.UserId == userId &&
                member.IsActive &&
                !member.Workspace.IsArchived)
            .OrderBy(member => member.Workspace.Name)
            .Select(member => new WorkspaceListItem(
                member.WorkspaceId,
                member.Workspace.Name,
                member.Workspace.Description,
                member.Role))
            .ToListAsync();
    }

    public async Task<WorkspaceDetails?> GetWorkspaceAsync(Guid workspaceId, string userId)
    {
        if (workspaceId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return await _dbContext.WorkspaceMembers
            .AsNoTracking()
            .Where(member =>
                member.WorkspaceId == workspaceId &&
                member.UserId == userId &&
                member.IsActive &&
                !member.Workspace.IsArchived)
            .Select(member => new WorkspaceDetails(
                member.WorkspaceId,
                member.Workspace.Name,
                member.Workspace.Description,
                member.Role))
            .SingleOrDefaultAsync();
    }

    public async Task<WorkspaceCreationResult> CreateWorkspaceAsync(
        string userId,
        string name,
        string? description)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return WorkspaceCreationResult.Failure("A valid authenticated user is required.");
        }

        var trimmedName = name.Trim();
        if (trimmedName.Length == 0 || trimmedName.Length > 150)
        {
            return WorkspaceCreationResult.Failure("Workspace name must be between 1 and 150 characters.");
        }

        var normalizedDescription = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();
        if (normalizedDescription?.Length > 1000)
        {
            return WorkspaceCreationResult.Failure("Workspace description cannot exceed 1000 characters.");
        }

        var userExists = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(user => user.Id == userId);
        if (!userExists)
        {
            return WorkspaceCreationResult.Failure("The authenticated user could not be found.");
        }

        var workspace = new Workspace
        {
            Name = trimmedName,
            Description = normalizedDescription,
            CreatedAt = DateTime.UtcNow,
            IsArchived = false
        };

        var membership = new WorkspaceMember
        {
            Workspace = workspace,
            UserId = userId,
            Role = WorkspaceRole.Owner,
            JoinedAt = DateTime.UtcNow,
            IsActive = true
        };

        _dbContext.Workspaces.Add(workspace);
        _dbContext.WorkspaceMembers.Add(membership);

        // Written together with the workspace itself, in the same
        // transaction: LogActivity only adds the row to the context.
        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: workspace.Id,
            projectId: null,
            entityType: ActivityEntityTypes.Workspace,
            entityId: workspace.Id,
            actionType: ActivityActionType.Created,
            description: $"Workspace \"{trimmedName}\" was created.");

        try
        {
            await _dbContext.SaveChangesAsync();
            return WorkspaceCreationResult.Success(workspace.Id);
        }
        catch (DbUpdateException)
        {
            return WorkspaceCreationResult.Failure("The workspace could not be created.");
        }
    }

    // ---------------------------------------------------------
    // Members
    //
    // Owners can hand out Admin, Member and Viewer. Admins can hand out
    // Member and Viewer. Nobody can create, change or remove an Owner here,
    // and nobody can change their own role or remove themselves. The role
    // hierarchy itself lives in WorkspaceMemberRules.
    // ---------------------------------------------------------

    public async Task<IReadOnlyList<WorkspaceMemberItem>> GetWorkspaceMembersAsync(
        Guid workspaceId,
        string userId)
    {
        var actorRole = await GetActiveRoleAsync(workspaceId, userId);

        if (actorRole is null)
        {
            return Array.Empty<WorkspaceMemberItem>();
        }

        var canManage = WorkspaceMemberRules.AssignableRoles(actorRole.Value).Count > 0;

        var query = _dbContext.WorkspaceMembers
            .AsNoTracking()
            .Where(member => member.WorkspaceId == workspaceId);

        if (!canManage)
        {
            query = query.Where(member => member.IsActive);
        }

        var members = await query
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

        var items = members
            .Select(member => new WorkspaceMemberItem
            {
                Id = member.Id,
                UserId = member.UserId,
                DisplayName = NotificationRecipients.FormatDisplayName(
                    member.UserId,
                    member.FirstName,
                    member.LastName,
                    member.UserName,
                    member.Email),
                Email = member.Email ?? string.Empty,
                Role = member.Role,
                IsActive = member.IsActive,
                JoinedAt = member.JoinedAt
            })
            .ToList();

        foreach (var member in items)
        {
            member.IsCurrentUser = member.UserId == userId;

            member.CanManage =
                member.IsActive &&
                !member.IsCurrentUser &&
                WorkspaceMemberRules.CanAssign(actorRole.Value, member.Role);
        }

        return items;
    }

    public async Task<bool> CanManageWorkspaceMembersAsync(
        Guid workspaceId,
        string userId)
    {
        var role = await GetActiveRoleAsync(workspaceId, userId);

        return role is not null &&
            WorkspaceMemberRules.AssignableRoles(role.Value).Count > 0;
    }

    public async Task<WorkspaceMemberOperationResult> AddWorkspaceMemberAsync(
        Guid workspaceId,
        string actorUserId,
        string email,
        WorkspaceRole role)
    {
        var actorRole = await GetActiveRoleAsync(workspaceId, actorUserId);

        if (actorRole is null)
        {
            return WorkspaceMemberOperationResult.Failure("Workspace not found.");
        }

        if (WorkspaceMemberRules.AssignableRoles(actorRole.Value).Count == 0)
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to manage workspace members.");
        }

        var roleError = CheckAssignableRole(actorRole.Value, role);

        if (roleError is not null)
        {
            return WorkspaceMemberOperationResult.Failure(roleError);
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            return WorkspaceMemberOperationResult.Failure(
                "Please enter a valid email address.");
        }

        var normalizedEmail = email.Trim().ToUpperInvariant();

        var targetUser = await _dbContext.Users
            .FirstOrDefaultAsync(user => user.NormalizedEmail == normalizedEmail);

        if (targetUser is null)
        {
            return WorkspaceMemberOperationResult.Failure(
                "No registered account was found with this email.");
        }

        var existingMembership = await _dbContext.WorkspaceMembers
            .FirstOrDefaultAsync(member =>
                member.WorkspaceId == workspaceId &&
                member.UserId == targetUser.Id);

        if (existingMembership is not null)
        {
            if (existingMembership.Role == WorkspaceRole.Owner)
            {
                return WorkspaceMemberOperationResult.Failure(
                    "The workspace Owner cannot be changed here.");
            }

            if (existingMembership.IsActive)
            {
                return WorkspaceMemberOperationResult.Failure(
                    "This user is already a workspace member.");
            }

            existingMembership.Role = role;
            existingMembership.IsActive = true;
            existingMembership.JoinedAt = DateTime.UtcNow;
        }
        else
        {
            _dbContext.WorkspaceMembers.Add(new WorkspaceMember
            {
                WorkspaceId = workspaceId,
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
            var workspaceName = await WorkspaceNameAsync(workspaceId);

            _dbContext.AddNotification(
                userId: targetUser.Id,
                type: NotificationType.WorkspaceMembership,
                title: "Added to workspace",
                message: $"{actorName} added you to \"{workspaceName}\" as {role}.",
                relatedEntityType: ActivityEntityTypes.Workspace,
                relatedEntityId: workspaceId,
                actionUrl: $"/Workspace/Details/{workspaceId}");
        }

        try
        {
            await _dbContext.SaveChangesAsync();

            return WorkspaceMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return WorkspaceMemberOperationResult.Failure(
                "The workspace member could not be added.");
        }
    }

    public async Task<WorkspaceMemberOperationResult> UpdateWorkspaceMemberRoleAsync(
        Guid workspaceId,
        Guid membershipId,
        string actorUserId,
        WorkspaceRole role)
    {
        var actorRole = await GetActiveRoleAsync(workspaceId, actorUserId);

        if (actorRole is null)
        {
            return WorkspaceMemberOperationResult.Failure("Workspace not found.");
        }

        if (WorkspaceMemberRules.AssignableRoles(actorRole.Value).Count == 0)
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to manage workspace members.");
        }

        var roleError = CheckAssignableRole(actorRole.Value, role);

        if (roleError is not null)
        {
            return WorkspaceMemberOperationResult.Failure(roleError);
        }

        var membership = await _dbContext.WorkspaceMembers
            .FirstOrDefaultAsync(member =>
                member.Id == membershipId &&
                member.WorkspaceId == workspaceId &&
                member.IsActive);

        if (membership is null)
        {
            return WorkspaceMemberOperationResult.Failure(
                "Active workspace membership not found.");
        }

        var memberError = CheckManageableMember(
            actorRole.Value,
            membership,
            actorUserId,
            "You cannot change your own workspace role.");

        if (memberError is not null)
        {
            return WorkspaceMemberOperationResult.Failure(memberError);
        }

        var previousRole = membership.Role;
        membership.Role = role;

        if (previousRole != role && membership.UserId != actorUserId)
        {
            var actorName = await NotificationRecipients.DisplayNameAsync(
                _dbContext, actorUserId);
            var workspaceName = await WorkspaceNameAsync(workspaceId);

            _dbContext.AddNotification(
                userId: membership.UserId,
                type: NotificationType.RoleChange,
                title: "Workspace role changed",
                message: $"{actorName} changed your role in \"{workspaceName}\" to {role}.",
                relatedEntityType: ActivityEntityTypes.Workspace,
                relatedEntityId: workspaceId,
                actionUrl: $"/Workspace/Details/{workspaceId}");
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

    public async Task<WorkspaceMemberOperationResult> DeactivateWorkspaceMemberAsync(
        Guid workspaceId,
        Guid membershipId,
        string actorUserId)
    {
        var actorRole = await GetActiveRoleAsync(workspaceId, actorUserId);

        if (actorRole is null)
        {
            return WorkspaceMemberOperationResult.Failure("Workspace not found.");
        }

        if (WorkspaceMemberRules.AssignableRoles(actorRole.Value).Count == 0)
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to manage workspace members.");
        }

        var membership = await _dbContext.WorkspaceMembers
            .FirstOrDefaultAsync(member =>
                member.Id == membershipId &&
                member.WorkspaceId == workspaceId &&
                member.IsActive);

        if (membership is null)
        {
            return WorkspaceMemberOperationResult.Failure(
                "Active workspace membership not found.");
        }

        var memberError = CheckManageableMember(
            actorRole.Value,
            membership,
            actorUserId,
            "You cannot deactivate your own workspace membership.");

        if (memberError is not null)
        {
            return WorkspaceMemberOperationResult.Failure(memberError);
        }

        membership.IsActive = false;

        if (membership.UserId != actorUserId)
        {
            var actorName = await NotificationRecipients.DisplayNameAsync(
                _dbContext, actorUserId);
            var workspaceName = await WorkspaceNameAsync(workspaceId);

            _dbContext.AddNotification(
                userId: membership.UserId,
                type: NotificationType.WorkspaceMembership,
                title: "Removed from workspace",
                message: $"{actorName} removed you from \"{workspaceName}\".",
                relatedEntityType: ActivityEntityTypes.Workspace,
                relatedEntityId: workspaceId,
                actionUrl: $"/Workspace/Details/{workspaceId}");
        }

        try
        {
            await _dbContext.SaveChangesAsync();

            return WorkspaceMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return WorkspaceMemberOperationResult.Failure(
                "The workspace member could not be deactivated.");
        }
    }

    // ---------------------------------------------------------
    // Edit, archive and restore
    //
    // Who may do what lives in WorkspaceManagementRules. Someone who is not
    // an active member always gets "Workspace not found." so the existence
    // of a workspace is never revealed to outsiders.
    // ---------------------------------------------------------

    public async Task<WorkspaceMemberOperationResult> UpdateWorkspaceAsync(
        Guid workspaceId,
        string actorUserId,
        string name,
        string? description)
    {
        var actorRole = await GetActiveRoleAsync(workspaceId, actorUserId);

        if (actorRole is null)
        {
            return WorkspaceMemberOperationResult.Failure("Workspace not found.");
        }

        if (!WorkspaceManagementRules.CanEdit(actorRole.Value))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to edit this workspace.");
        }

        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length == 0 || trimmedName.Length > 150)
        {
            return WorkspaceMemberOperationResult.Failure(
                "Workspace name must be between 1 and 150 characters.");
        }

        var normalizedDescription = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();
        if (normalizedDescription?.Length > 1000)
        {
            return WorkspaceMemberOperationResult.Failure(
                "Workspace description cannot exceed 1000 characters.");
        }

        var workspace = await _dbContext.Workspaces
            .FirstOrDefaultAsync(item =>
                item.Id == workspaceId && !item.IsArchived);

        if (workspace is null)
        {
            return WorkspaceMemberOperationResult.Failure("Workspace not found.");
        }

        workspace.Name = trimmedName;
        workspace.Description = normalizedDescription;
        workspace.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: actorUserId,
            workspaceId: workspace.Id,
            projectId: null,
            entityType: ActivityEntityTypes.Workspace,
            entityId: workspace.Id,
            actionType: ActivityActionType.Updated,
            description: $"Workspace \"{trimmedName}\" was updated.");

        await NotifyWorkspaceAudienceAsync(
            workspace.Id,
            actorUserId,
            NotificationType.WorkspaceUpdate,
            "Workspace updated",
            actorName => $"{actorName} updated workspace \"{trimmedName}\".",
            $"/Workspace/Details/{workspace.Id}");

        try
        {
            await _dbContext.SaveChangesAsync();

            return WorkspaceMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return WorkspaceMemberOperationResult.Failure(
                "The workspace could not be updated.");
        }
    }

    // Archiving never deletes anything: the workspace, its teams, projects
    // and boards stay as they are and simply stop appearing in normal lists.
    public async Task<WorkspaceMemberOperationResult> ArchiveWorkspaceAsync(
        Guid workspaceId,
        string actorUserId)
    {
        var state = await GetMembershipStateAsync(workspaceId, actorUserId);

        if (state is null)
        {
            return WorkspaceMemberOperationResult.Failure("Workspace not found.");
        }

        if (!WorkspaceManagementRules.CanArchive(state.Value.Role))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to archive this workspace.");
        }

        if (state.Value.IsArchived)
        {
            return WorkspaceMemberOperationResult.Failure(
                "This workspace is already archived.");
        }

        var workspace = await _dbContext.Workspaces
            .FirstOrDefaultAsync(item =>
                item.Id == workspaceId && !item.IsArchived);

        if (workspace is null)
        {
            return WorkspaceMemberOperationResult.Failure(
                "This workspace is already archived.");
        }

        workspace.IsArchived = true;
        workspace.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: actorUserId,
            workspaceId: workspace.Id,
            projectId: null,
            entityType: ActivityEntityTypes.Workspace,
            entityId: workspace.Id,
            actionType: ActivityActionType.Archived,
            description: $"Workspace \"{workspace.Name}\" was archived.");

        await NotifyWorkspaceAudienceAsync(
            workspace.Id,
            actorUserId,
            NotificationType.WorkspaceArchived,
            "Workspace archived",
            actorName => $"{actorName} archived workspace \"{workspace.Name}\".",
            "/Workspace/Archived");

        try
        {
            await _dbContext.SaveChangesAsync();

            return WorkspaceMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return WorkspaceMemberOperationResult.Failure(
                "The workspace could not be archived.");
        }
    }

    // UnarchiveWorkspaceAsync
    public async Task<WorkspaceMemberOperationResult> UnarchiveWorkspaceAsync(
        Guid workspaceId,
        string actorUserId)
    {
        var state = await GetMembershipStateAsync(workspaceId, actorUserId);

        if (state is null)
        {
            return WorkspaceMemberOperationResult.Failure("Workspace not found.");
        }

        if (!WorkspaceManagementRules.CanUnarchive(state.Value.Role))
        {
            return WorkspaceMemberOperationResult.Failure(
                "You do not have permission to restore this workspace.");
        }

        if (!state.Value.IsArchived)
        {
            return WorkspaceMemberOperationResult.Failure(
                "This workspace is not archived.");
        }

        var workspace = await _dbContext.Workspaces
            .FirstOrDefaultAsync(item =>
                item.Id == workspaceId && item.IsArchived);

        if (workspace is null)
        {
            return WorkspaceMemberOperationResult.Failure(
                "This workspace is not archived.");
        }

        workspace.IsArchived = false;
        workspace.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: actorUserId,
            workspaceId: workspace.Id,
            projectId: null,
            entityType: ActivityEntityTypes.Workspace,
            entityId: workspace.Id,
            actionType: ActivityActionType.Restored,
            description: $"Workspace \"{workspace.Name}\" was restored.");

        await NotifyWorkspaceAudienceAsync(
            workspace.Id,
            actorUserId,
            NotificationType.WorkspaceRestored,
            "Workspace restored",
            actorName => $"{actorName} restored workspace \"{workspace.Name}\".",
            $"/Workspace/Details/{workspace.Id}");

        try
        {
            await _dbContext.SaveChangesAsync();

            return WorkspaceMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return WorkspaceMemberOperationResult.Failure(
                "The workspace could not be restored.");
        }
    }

    public async Task<IReadOnlyList<ArchivedWorkspaceItem>> GetArchivedWorkspacesAsync(
        string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<ArchivedWorkspaceItem>();
        }

        var rows = await _dbContext.WorkspaceMembers
            .AsNoTracking()
            .Where(member =>
                member.UserId == userId &&
                member.IsActive &&
                member.Workspace.IsArchived &&
                (member.Role == WorkspaceRole.Owner ||
                 member.Role == WorkspaceRole.Admin))
            .OrderBy(member => member.Workspace.Name)
            .Select(member => new
            {
                member.WorkspaceId,
                member.Workspace.Name,
                member.Workspace.Description,
                member.Role,
                member.Workspace.UpdatedAt
            })
            .ToListAsync();

        return rows
            .Select(row => new ArchivedWorkspaceItem(
                row.WorkspaceId,
                row.Name,
                row.Description,
                row.Role,
                row.UpdatedAt,
                WorkspaceManagementRules.CanUnarchive(row.Role)))
            .ToList();
    }

    // The user's role in a workspace and whether it is archived, or null
    // when they are not an active member. Unlike GetActiveRoleAsync this
    // also sees archived workspaces, which restoring needs.
    private async System.Threading.Tasks.Task NotifyWorkspaceAudienceAsync(
        Guid workspaceId,
        string actorUserId,
        NotificationType type,
        string title,
        Func<string, string> buildMessage,
        string actionUrl)
    {
        var recipients = NotificationRecipients.Excluding(
            await NotificationRecipients.WorkspaceMembersAsync(
                _dbContext, workspaceId),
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
                relatedEntityType: ActivityEntityTypes.Workspace,
                relatedEntityId: workspaceId,
                actionUrl: actionUrl);
        }
    }

    private async Task<string> WorkspaceNameAsync(Guid workspaceId)
    {
        return await _dbContext.Workspaces
            .AsNoTracking()
            .Where(workspace => workspace.Id == workspaceId)
            .Select(workspace => workspace.Name)
            .SingleOrDefaultAsync() ?? "the workspace";
    }

    private async Task<(WorkspaceRole Role, bool IsArchived)?> GetMembershipStateAsync(
        Guid workspaceId,
        string userId)
    {
        if (workspaceId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var state = await _dbContext.WorkspaceMembers
            .AsNoTracking()
            .Where(member =>
                member.WorkspaceId == workspaceId &&
                member.UserId == userId &&
                member.IsActive)
            .Select(member => new
            {
                member.Role,
                member.Workspace.IsArchived
            })
            .SingleOrDefaultAsync();

        return state is null
            ? null
            : (state.Role, state.IsArchived);
    }

    // The user's role in an unarchived workspace, or null when they are not
    // an active member of it.
    private async Task<WorkspaceRole?> GetActiveRoleAsync(
        Guid workspaceId,
        string userId)
    {
        if (workspaceId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return await _dbContext.WorkspaceMembers
            .AsNoTracking()
            .Where(member =>
                member.WorkspaceId == workspaceId &&
                member.UserId == userId &&
                member.IsActive &&
                !member.Workspace.IsArchived)
            .Select(member => (WorkspaceRole?)member.Role)
            .SingleOrDefaultAsync();
    }

    private static string? CheckAssignableRole(
        WorkspaceRole actorRole,
        WorkspaceRole role)
    {
        if (!Enum.IsDefined(role))
        {
            return "Invalid workspace role.";
        }

        if (role == WorkspaceRole.Owner)
        {
            return "The Owner role cannot be assigned here.";
        }

        if (!WorkspaceMemberRules.CanAssign(actorRole, role))
        {
            return "Only the workspace Owner can make someone an Admin.";
        }

        return null;
    }

    private static string? CheckManageableMember(
        WorkspaceRole actorRole,
        WorkspaceMember membership,
        string actorUserId,
        string selfMessage)
    {
        if (membership.UserId == actorUserId)
        {
            return selfMessage;
        }

        if (membership.Role == WorkspaceRole.Owner)
        {
            return "The workspace Owner cannot be changed here.";
        }

        if (!WorkspaceMemberRules.CanAssign(actorRole, membership.Role))
        {
            return "You do not have permission to manage this member.";
        }

        return null;
    }
}
