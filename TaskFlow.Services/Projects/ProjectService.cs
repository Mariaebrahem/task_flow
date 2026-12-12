
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Projects.Models;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Notifications;

namespace TaskFlow.Services.Projects;

public sealed class ProjectService : IProjectService
{
    private readonly ApplicationDbContext _dbContext;

    public ProjectService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<ProjectListItem>> GetProjectsAsync(
        Guid teamId,
        Guid? expectedWorkspaceId,
        string userId)
    {
        if (teamId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<ProjectListItem>();
        }

        var workspaceAccess = _dbContext.WorkspaceMembers
            .Where(member =>
                member.UserId == userId &&
                member.IsActive &&
                !member.Workspace.IsArchived &&
                (member.Role == WorkspaceRole.Owner ||
                 member.Role == WorkspaceRole.Admin));

        var projectAccess = _dbContext.ProjectMembers
            .Where(member =>
                member.UserId == userId &&
                member.IsActive &&
                !member.Project.IsArchived &&
                !member.Project.Team.IsArchived &&
                !member.Project.Team.Workspace.IsArchived);

        var query = _dbContext.Projects
            .AsNoTracking()
            .Where(project =>
                project.TeamId == teamId &&
                !project.IsArchived &&
                !project.Team.IsArchived &&
                !project.Team.Workspace.IsArchived);

        if (expectedWorkspaceId.HasValue)
        {
            query = query.Where(project =>
                project.Team.WorkspaceId == expectedWorkspaceId.Value);
        }

        return await query
            .Where(project =>
                workspaceAccess.Any(member =>
                    member.WorkspaceId == project.Team.WorkspaceId) ||
                projectAccess.Any(member =>
                    member.ProjectId == project.Id))
            .OrderBy(project => project.Name)
            .Select(project => new ProjectListItem(
                project.Id,
                project.TeamId,
                project.Team.WorkspaceId,
                project.Name,
                project.Description,
                project.Status,
                project.Members
                    .Where(member =>
                        member.UserId == userId && member.IsActive)
                    .Select(member => (ProjectRole?)member.Role)
                    .FirstOrDefault()))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<MyProjectItem>> GetMyProjectsAsync(
        string userId,
        Guid? workspaceId = null)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<MyProjectItem>();
        }

        var query = _dbContext.Projects
            .AsNoTracking()
            .ReadableBy(userId);

        if (workspaceId.HasValue && workspaceId.Value != Guid.Empty)
        {
            query = query.Where(project =>
                project.Team.WorkspaceId == workspaceId.Value);
        }

        return await query
            .OrderBy(project => project.Team.Workspace.Name)
            .ThenBy(project => project.Team.Name)
            .ThenBy(project => project.Name)
            .Select(project => new MyProjectItem(
                project.Id,
                project.Name,
                project.Status,
                project.TeamId,
                project.Team.Name,
                project.Team.WorkspaceId,
                project.Team.Workspace.Name,
                project.Members
                    .Where(member =>
                        member.UserId == userId && member.IsActive)
                    .Select(member => (ProjectRole?)member.Role)
                    .FirstOrDefault()))
            .ToListAsync();
    }

    public async Task<ProjectDetails?> GetProjectAsync(
        Guid projectId,
        Guid? expectedTeamId,
        string userId)
    {
        if (projectId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var query = _dbContext.Projects
            .AsNoTracking()
            .Where(project =>
                project.Id == projectId &&
                !project.IsArchived &&
                !project.Team.IsArchived &&
                !project.Team.Workspace.IsArchived);

        if (expectedTeamId.HasValue)
        {
            query = query.Where(project =>
                project.TeamId == expectedTeamId.Value);
        }

        return await query
            .Where(project =>
                project.Team.Workspace.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive &&
                    (member.Role == WorkspaceRole.Owner ||
                     member.Role == WorkspaceRole.Admin)) ||
                project.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive))
            .Select(project => new ProjectDetails(
                project.Id,
                project.TeamId,
                project.Team.WorkspaceId,
                project.Team.Workspace.Name,
                project.Team.Name,
                project.Name,
                project.Description,
                project.Status,
                project.Members
                    .Where(member =>
                        member.UserId == userId && member.IsActive)
                                        .Select(member => (ProjectRole?)member.Role)
                    .FirstOrDefault(),
                project.StartDate,
                project.EndDate))
            .SingleOrDefaultAsync();
    }

    public async Task<ProjectCreationResult> CreateProjectAsync(
        Guid teamId,
        Guid? expectedWorkspaceId,
        string userId,
        string name,
        string? description)
    {
        if (teamId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return ProjectCreationResult.Failure(
                "A valid team and authenticated user are required.");
        }

        var trimmedName = name.Trim();

        if (trimmedName.Length == 0 || trimmedName.Length > 200)
        {
            return ProjectCreationResult.Failure(
                "Project name must be between 1 and 200 characters.");
        }

        var normalizedDescription = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();

        if (normalizedDescription?.Length > 2000)
        {
            return ProjectCreationResult.Failure(
                "Project description cannot exceed 2000 characters.");
        }

        var teamQuery = _dbContext.Teams
            .Where(team =>
                team.Id == teamId &&
                !team.IsArchived &&
                !team.Workspace.IsArchived);

        if (expectedWorkspaceId.HasValue)
        {
            teamQuery = teamQuery.Where(team =>
                team.WorkspaceId == expectedWorkspaceId.Value);
        }

        var team = await teamQuery.SingleOrDefaultAsync();

        if (team is null)
        {
            return ProjectCreationResult.Failure(
                "The requested team could not be found.");
        }

        var canCreate = await _dbContext.WorkspaceMembers
            .AnyAsync(member =>
                member.WorkspaceId == team.WorkspaceId &&
                member.UserId == userId &&
                member.IsActive &&
                !member.Workspace.IsArchived &&
                (member.Role == WorkspaceRole.Owner ||
                 member.Role == WorkspaceRole.Admin));

        if (!canCreate)
        {
            canCreate = await _dbContext.TeamMembers
                .AnyAsync(member =>
                    member.TeamId == team.Id &&
                    member.UserId == userId &&
                    member.IsActive &&
                    member.Role == TeamRole.Lead &&
                    !member.Team.IsArchived &&
                    !member.Team.Workspace.IsArchived);
        }

        if (!canCreate)
        {
            return ProjectCreationResult.Failure(
                "You do not have permission to create projects in this team.");
        }

        var project = new Project
        {
            TeamId = team.Id,
            Name = trimmedName,
            Description = normalizedDescription,
            Status = ProjectStatus.Planned,
            CreatedAt = DateTime.UtcNow,
            IsArchived = false
        };

        var membership = new ProjectMember
        {
            Project = project,
            UserId = userId,
            Role = ProjectRole.Manager,
            JoinedAt = DateTime.UtcNow,
            IsActive = true
        };

        _dbContext.Projects.Add(project);
        _dbContext.ProjectMembers.Add(membership);

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: team.WorkspaceId,
            projectId: project.Id,
            entityType: ActivityEntityTypes.Project,
            entityId: project.Id,
            actionType: ActivityActionType.Created,
            description: $"Project \"{trimmedName}\" was created.");

        try
        {
            await _dbContext.SaveChangesAsync();
            return ProjectCreationResult.Success(project.Id);
        }
        catch (DbUpdateException)
        {
            return ProjectCreationResult.Failure(
                "The project could not be created.");
        }
    }

    // Gets project members.
    public async Task<IReadOnlyList<ProjectMemberItem>>
        GetProjectMembersAsync(Guid projectId, string userId)
    {
        var project = await GetActiveProjectAsync(projectId);

        if (project is null)
            return Array.Empty<ProjectMemberItem>();

        var canView =
            await IsWorkspaceAdminAsync(project.Team.WorkspaceId, userId) ||
            await _dbContext.ProjectMembers.AnyAsync(member =>
                member.ProjectId == projectId &&
                member.UserId == userId &&
                member.IsActive);

        if (!canView)
            return Array.Empty<ProjectMemberItem>();

        return await _dbContext.ProjectMembers
            .AsNoTracking()
            .Where(member => member.ProjectId == projectId)
            .OrderByDescending(member => member.IsActive)
            .ThenBy(member => member.User.UserName)
            .Select(member => new ProjectMemberItem
            {
                Id = member.Id,
                UserId = member.UserId,
                DisplayName = member.User.UserName
                    ?? member.User.Email
                    ?? member.UserId,
                Email = member.User.Email ?? string.Empty,
                Role = member.Role,
                IsActive = member.IsActive,
                JoinedAt = member.JoinedAt,
                IsCurrentUser = member.UserId == userId
            })
            .ToListAsync();
    }

    // Adds a new member or reactivates an existing membership.
    public async Task<ProjectMemberOperationResult>
        AddProjectMemberAsync(
            Guid projectId,
            string actorUserId,
            string email,
            ProjectRole role)
    {
        var project = await GetActiveProjectAsync(projectId);

        if (project is null)
            return ProjectMemberOperationResult.Failure(
                "Project not found.");

        if (!await CanManageMembersAsync(project, actorUserId))
            return ProjectMemberOperationResult.Failure(
                "You do not have permission to manage project members.");

        if (!Enum.IsDefined(role))
            return ProjectMemberOperationResult.Failure(
                "Invalid project role.");

        if (string.IsNullOrWhiteSpace(email))
            return ProjectMemberOperationResult.Failure(
                "Please enter a valid email address.");

        var normalizedEmail = email.Trim().ToUpperInvariant();

        var targetUser = await _dbContext.Users
            .FirstOrDefaultAsync(user =>
                user.NormalizedEmail == normalizedEmail);

        if (targetUser is null)
            return ProjectMemberOperationResult.Failure(
                "No registered account was found with this email.");

        var existingMembership = await _dbContext.ProjectMembers
            .FirstOrDefaultAsync(member =>
                member.ProjectId == projectId &&
                member.UserId == targetUser.Id);

        if (existingMembership is not null)
        {
            if (existingMembership.IsActive)
                return ProjectMemberOperationResult.Failure(
                    "This user is already a project member.");

            existingMembership.Role = role;
            existingMembership.IsActive = true;
            existingMembership.JoinedAt = DateTime.UtcNow;
        }
        else
        {
            var membership = new ProjectMember
            {
                ProjectId = projectId,
                UserId = targetUser.Id,
                Role = role,
                JoinedAt = DateTime.UtcNow,
                IsActive = true
            };

            _dbContext.ProjectMembers.Add(membership);
        }

        if (targetUser.Id != actorUserId)
        {
            var actorName = await NotificationRecipients.DisplayNameAsync(
                _dbContext, actorUserId);

            _dbContext.AddNotification(
                userId: targetUser.Id,
                type: NotificationType.ProjectMembership,
                title: "Added to project",
                message: $"{actorName} added you to \"{project.Name}\" as {role}.",
                relatedEntityType: ActivityEntityTypes.Project,
                relatedEntityId: projectId,
                actionUrl: $"/Project/Details/{projectId}");
        }

        try
        {
            await _dbContext.SaveChangesAsync();

            return ProjectMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return ProjectMemberOperationResult.Failure(
                "The project member could not be added.");
        }
    }

    // Changes an existing member's role.
    public async Task<ProjectMemberOperationResult>
        UpdateProjectMemberRoleAsync(
            Guid projectId,
            Guid membershipId,
            string actorUserId,
            ProjectRole role)
    {
        var project = await GetActiveProjectAsync(projectId);

        if (project is null)
            return ProjectMemberOperationResult.Failure(
                "Project not found.");

        if (!await CanManageMembersAsync(project, actorUserId))
            return ProjectMemberOperationResult.Failure(
                "You do not have permission to manage project members.");

        if (!Enum.IsDefined(role))
            return ProjectMemberOperationResult.Failure(
                "Invalid project role.");

        var membership = await _dbContext.ProjectMembers
            .FirstOrDefaultAsync(member =>
                member.Id == membershipId &&
                member.ProjectId == projectId &&
                member.IsActive);

        if (membership is null)
            return ProjectMemberOperationResult.Failure(
                "Active project membership not found.");

        if (membership.UserId == actorUserId &&
            role != ProjectRole.Manager)
        {
            return ProjectMemberOperationResult.Failure(
                "You cannot remove your own Project Manager role.");
        }

        if (membership.Role == ProjectRole.Manager &&
            role != ProjectRole.Manager)
        {
            var managerCount = await _dbContext.ProjectMembers
                .CountAsync(member =>
                    member.ProjectId == projectId &&
                    member.IsActive &&
                    member.Role == ProjectRole.Manager);

            if (managerCount <= 1)
            {
                return ProjectMemberOperationResult.Failure(
                    "The project must have at least one active Manager.");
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
                title: "Project role changed",
                message: $"{actorName} changed your role in \"{project.Name}\" to {role}.",
                relatedEntityType: ActivityEntityTypes.Project,
                relatedEntityId: projectId,
                actionUrl: $"/Project/Details/{projectId}");
        }

        try
        {
            await _dbContext.SaveChangesAsync();

            return ProjectMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return ProjectMemberOperationResult.Failure(
                "The member role could not be updated.");
        }
    }

    // Deactivates a project membership.
    public async Task<ProjectMemberOperationResult>
        DeactivateProjectMemberAsync(
            Guid projectId,
            Guid membershipId,
            string actorUserId)
    {
        var project = await GetActiveProjectAsync(projectId);

        if (project is null)
            return ProjectMemberOperationResult.Failure(
                "Project not found.");

        if (!await CanManageMembersAsync(project, actorUserId))
            return ProjectMemberOperationResult.Failure(
                "You do not have permission to manage project members.");

        var membership = await _dbContext.ProjectMembers
            .FirstOrDefaultAsync(member =>
                member.Id == membershipId &&
                member.ProjectId == projectId &&
                member.IsActive);

        if (membership is null)
            return ProjectMemberOperationResult.Failure(
                "Active project membership not found.");

        if (membership.UserId == actorUserId)
        {
            return ProjectMemberOperationResult.Failure(
                "You cannot deactivate your own project membership.");
        }

        if (membership.Role == ProjectRole.Manager)
        {
            var managerCount = await _dbContext.ProjectMembers
                .CountAsync(member =>
                    member.ProjectId == projectId &&
                    member.IsActive &&
                    member.Role == ProjectRole.Manager);

            if (managerCount <= 1)
            {
                return ProjectMemberOperationResult.Failure(
                    "The last active Project Manager cannot be deactivated.");
            }
        }

        membership.IsActive = false;

        if (membership.UserId != actorUserId)
        {
            var actorName = await NotificationRecipients.DisplayNameAsync(
                _dbContext, actorUserId);

            _dbContext.AddNotification(
                userId: membership.UserId,
                type: NotificationType.ProjectMembership,
                title: "Removed from project",
                message: $"{actorName} removed you from \"{project.Name}\".",
                relatedEntityType: ActivityEntityTypes.Project,
                relatedEntityId: projectId,
                actionUrl: $"/Project/Details/{projectId}");
        }

        try
        {
            await _dbContext.SaveChangesAsync();

            return ProjectMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return ProjectMemberOperationResult.Failure(
                "The project member could not be deactivated.");
        }
    }

    // Loads a non-archived project and its workspace.
    private async Task<Project?> GetActiveProjectAsync(Guid projectId)
    {
        if (projectId == Guid.Empty)
            return null;

        return await _dbContext.Projects
            .Include(project => project.Team)
                .ThenInclude(team => team.Workspace)
            .FirstOrDefaultAsync(project =>
                project.Id == projectId &&
                !project.IsArchived &&
                !project.Team.IsArchived &&
                !project.Team.Workspace.IsArchived);
    }

    // Checks Workspace Owner/Admin privileges.
    private async Task<bool> IsWorkspaceAdminAsync(
        Guid workspaceId,
        string userId)
    {
        return await _dbContext.WorkspaceMembers.AnyAsync(member =>
            member.WorkspaceId == workspaceId &&
            member.UserId == userId &&
            member.IsActive &&
            (member.Role == WorkspaceRole.Owner ||
             member.Role == WorkspaceRole.Admin));
    }

    // Checks whether the current user can manage project memberships.
    private async Task<bool> CanManageMembersAsync(
        Project project,
        string actorUserId)
    {
        if (string.IsNullOrWhiteSpace(actorUserId))
            return false;

        return await IsWorkspaceAdminAsync(
                   project.Team.WorkspaceId,
                   actorUserId)
               ||
               await _dbContext.ProjectMembers.AnyAsync(member =>
                   member.ProjectId == project.Id &&
                   member.UserId == actorUserId &&
                   member.IsActive &&
                   member.Role == ProjectRole.Manager);
    }
    public async Task<bool> CanManageProjectMembersAsync(
    Guid projectId,
    string userId)
    {
        var project = await GetActiveProjectAsync(projectId);

        if (project is null || string.IsNullOrWhiteSpace(userId))
            return false;

        return await CanManageMembersAsync(project, userId);
    }


    // ---------------------------------------------------------
    // Edit, status, archive and restore
    //
    // Everything here needs project-management rights: a Workspace
    // Owner/Admin or an active Project Manager (ProjectAccess.ManageableBy).
    // Someone who cannot even see the project gets "Project not found." so
    // its existence is never revealed.
    // ---------------------------------------------------------

    public async Task<bool> CanManageProjectAsync(
        Guid projectId,
        string userId)
    {
        if (projectId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
            return false;

        return await _dbContext.Projects
            .ManageableBy(userId)
            .AnyAsync(project => project.Id == projectId);
    }

    public async Task<ProjectMemberOperationResult> UpdateProjectAsync(
        Guid projectId,
        string actorUserId,
        string name,
        string? description,
        DateTime? startDate,
        DateTime? endDate)
    {
        var state = await GetProjectManagementStateAsync(projectId, actorUserId);

        if (state is null ||
            !state.CanSee ||
            state.IsProjectArchived ||
            state.IsParentArchived)
        {
            return ProjectMemberOperationResult.Failure("Project not found.");
        }

        if (!state.CanManage)
        {
            return ProjectMemberOperationResult.Failure(
                "You do not have permission to edit this project.");
        }

        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length == 0 || trimmedName.Length > 200)
        {
            return ProjectMemberOperationResult.Failure(
                "Project name must be between 1 and 200 characters.");
        }

        var normalizedDescription = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();
        if (normalizedDescription?.Length > 2000)
        {
            return ProjectMemberOperationResult.Failure(
                "Project description cannot exceed 2000 characters.");
        }

        // Dates are whole days; drop any time of day.
        var start = startDate?.Date;
        var end = endDate?.Date;

        if (start.HasValue && end.HasValue && end.Value < start.Value)
        {
            return ProjectMemberOperationResult.Failure(
                "End date cannot be before the start date.");
        }

        var project = await _dbContext.Projects
            .FirstOrDefaultAsync(item =>
                item.Id == projectId &&
                !item.IsArchived &&
                !item.Team.IsArchived &&
                !item.Team.Workspace.IsArchived);

        if (project is null)
        {
            return ProjectMemberOperationResult.Failure("Project not found.");
        }

        project.Name = trimmedName;
        project.Description = normalizedDescription;
        project.StartDate = start;
        project.EndDate = end;
        project.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: actorUserId,
            workspaceId: state.WorkspaceId,
            projectId: project.Id,
            entityType: ActivityEntityTypes.Project,
            entityId: project.Id,
            actionType: ActivityActionType.Updated,
            description: $"Project \"{trimmedName}\" was updated.");

        await NotifyProjectAudienceAsync(
            project.Id,
            actorUserId,
            NotificationType.ProjectUpdate,
            "Project updated",
            actorName => $"{actorName} updated project \"{trimmedName}\".",
            $"/Project/Details/{project.Id}");

        try
        {
            await _dbContext.SaveChangesAsync();

            return ProjectMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return ProjectMemberOperationResult.Failure(
                "The project could not be updated.");
        }
    }

    public async Task<ProjectMemberOperationResult> UpdateProjectStatusAsync(
        Guid projectId,
        string actorUserId,
        ProjectStatus status)
    {
        var state = await GetProjectManagementStateAsync(projectId, actorUserId);

        if (state is null ||
            !state.CanSee ||
            state.IsProjectArchived ||
            state.IsParentArchived)
        {
            return ProjectMemberOperationResult.Failure("Project not found.");
        }

        if (!state.CanManage)
        {
            return ProjectMemberOperationResult.Failure(
                "You do not have permission to change the status of this project.");
        }

        if (!Enum.IsDefined(status))
        {
            return ProjectMemberOperationResult.Failure("Invalid project status.");
        }

        var project = await _dbContext.Projects
            .FirstOrDefaultAsync(item =>
                item.Id == projectId &&
                !item.IsArchived &&
                !item.Team.IsArchived &&
                !item.Team.Workspace.IsArchived);

        if (project is null)
        {
            return ProjectMemberOperationResult.Failure("Project not found.");
        }

        // Nothing to change; leave UpdatedAt alone.
        if (project.Status == status)
        {
            return ProjectMemberOperationResult.Success();
        }

        var previousStatus = project.Status;

        project.Status = status;
        project.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: actorUserId,
            workspaceId: state.WorkspaceId,
            projectId: project.Id,
            entityType: ActivityEntityTypes.Project,
            entityId: project.Id,
            actionType: ActivityActionType.Updated,
            description: $"Project \"{project.Name}\" status changed from {previousStatus} to {status}.",
            oldValue: previousStatus.ToString(),
            newValue: status.ToString());

        await NotifyProjectAudienceAsync(
            project.Id,
            actorUserId,
            NotificationType.ProjectStatus,
            "Project status changed",
            actorName => $"{actorName} changed \"{project.Name}\" to {StatusName(status)}.",
            $"/Project/Details/{project.Id}");

        try
        {
            await _dbContext.SaveChangesAsync();

            return ProjectMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return ProjectMemberOperationResult.Failure(
                "The project status could not be updated.");
        }
    }

    public async Task<ProjectMemberOperationResult> ArchiveProjectAsync(
        Guid projectId,
        string actorUserId)
    {
        var state = await GetProjectManagementStateAsync(projectId, actorUserId);

        if (state is null || !state.CanSee || state.IsParentArchived)
        {
            return ProjectMemberOperationResult.Failure("Project not found.");
        }

        if (!state.CanManage)
        {
            return ProjectMemberOperationResult.Failure(
                "You do not have permission to archive this project.");
        }

        if (state.IsProjectArchived)
        {
            return ProjectMemberOperationResult.Failure(
                "This project is already archived.");
        }

        var project = await _dbContext.Projects
            .FirstOrDefaultAsync(item =>
                item.Id == projectId && !item.IsArchived);

        if (project is null)
        {
            return ProjectMemberOperationResult.Failure(
                "This project is already archived.");
        }

        project.IsArchived = true;
        project.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: actorUserId,
            workspaceId: state.WorkspaceId,
            projectId: project.Id,
            entityType: ActivityEntityTypes.Project,
            entityId: project.Id,
            actionType: ActivityActionType.Archived,
            description: $"Project \"{project.Name}\" was archived.");

        await NotifyProjectAudienceAsync(
            project.Id,
            actorUserId,
            NotificationType.ProjectArchived,
            "Project archived",
            actorName => $"{actorName} archived project \"{project.Name}\".",
            "/Project/ArchivedProjects");

        try
        {
            await _dbContext.SaveChangesAsync();

            return ProjectMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return ProjectMemberOperationResult.Failure(
                "The project could not be archived.");
        }
    }

    public async Task<ProjectMemberOperationResult> UnarchiveProjectAsync(
        Guid projectId,
        string actorUserId)
    {
        var state = await GetProjectManagementStateAsync(projectId, actorUserId);

        if (state is null || !state.CanSee || state.IsParentArchived)
        {
            return ProjectMemberOperationResult.Failure("Project not found.");
        }

        if (!state.CanManage)
        {
            return ProjectMemberOperationResult.Failure(
                "You do not have permission to restore this project.");
        }

        if (!state.IsProjectArchived)
        {
            return ProjectMemberOperationResult.Failure(
                "This project is not archived.");
        }

        var project = await _dbContext.Projects
            .FirstOrDefaultAsync(item =>
                item.Id == projectId && item.IsArchived);

        if (project is null)
        {
            return ProjectMemberOperationResult.Failure(
                "This project is not archived.");
        }

        project.IsArchived = false;
        project.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: actorUserId,
            workspaceId: state.WorkspaceId,
            projectId: project.Id,
            entityType: ActivityEntityTypes.Project,
            entityId: project.Id,
            actionType: ActivityActionType.Restored,
            description: $"Project \"{project.Name}\" was restored.");

        await NotifyProjectAudienceAsync(
            project.Id,
            actorUserId,
            NotificationType.ProjectRestored,
            "Project restored",
            actorName => $"{actorName} restored project \"{project.Name}\".",
            $"/Project/Details/{project.Id}");

        try
        {
            await _dbContext.SaveChangesAsync();

            return ProjectMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return ProjectMemberOperationResult.Failure(
                "The project could not be restored.");
        }
    }

    public async Task<IReadOnlyList<ArchivedProjectItem>> GetArchivedProjectsAsync(
        Guid teamId,
        string userId)
    {
        if (teamId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<ArchivedProjectItem>();
        }

        return await _dbContext.Projects
            .AsNoTracking()
            .Where(project =>
                project.TeamId == teamId &&
                project.IsArchived &&
                !project.Team.IsArchived &&
                !project.Team.Workspace.IsArchived &&
                (project.Team.Workspace.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive &&
                    (member.Role == WorkspaceRole.Owner ||
                     member.Role == WorkspaceRole.Admin)) ||
                 project.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive &&
                    member.Role == ProjectRole.Manager)))
            .OrderBy(project => project.Name)
            .Select(project => new ArchivedProjectItem(
                project.Id,
                project.TeamId,
                project.Team.WorkspaceId,
                project.Name,
                project.Description,
                project.Status,
                project.UpdatedAt))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<MyArchivedProjectItem>> GetMyArchivedProjectsAsync(
        string userId,
        Guid? workspaceId = null)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<MyArchivedProjectItem>();
        }

        var query = _dbContext.Projects
            .AsNoTracking()
            .Where(project =>
                project.IsArchived &&
                !project.Team.IsArchived &&
                !project.Team.Workspace.IsArchived &&
                (project.Team.Workspace.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive &&
                    (member.Role == WorkspaceRole.Owner ||
                     member.Role == WorkspaceRole.Admin)) ||
                 project.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive &&
                    member.Role == ProjectRole.Manager)));

        if (workspaceId.HasValue && workspaceId.Value != Guid.Empty)
        {
            query = query.Where(project =>
                project.Team.WorkspaceId == workspaceId.Value);
        }

        return await query
            .OrderBy(project => project.Team.Workspace.Name)
            .ThenBy(project => project.Team.Name)
            .ThenBy(project => project.Name)
            .Select(project => new MyArchivedProjectItem(
                project.Id,
                project.TeamId,
                project.Team.WorkspaceId,
                project.Name,
                project.Description,
                project.Status,
                project.UpdatedAt,
                project.Team.Name,
                project.Team.Workspace.Name))
            .ToListAsync();
    }

    // Notifies the active project members, never the actor, with one row
    // per person. The actor name is loaded only when someone will receive
    // the notification.
    private async System.Threading.Tasks.Task NotifyProjectAudienceAsync(
        Guid projectId,
        string actorUserId,
        NotificationType type,
        string title,
        Func<string, string> buildMessage,
        string actionUrl)
    {
        var recipients = NotificationRecipients.Excluding(
            await NotificationRecipients.ProjectMembersAsync(
                _dbContext, projectId),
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
                relatedEntityType: ActivityEntityTypes.Project,
                relatedEntityId: projectId,
                actionUrl: actionUrl);
        }
    }

    private static string StatusName(ProjectStatus status)
    {
        return status switch
        {
            ProjectStatus.OnHold => "on hold",
            ProjectStatus.Completed => "completed",
            ProjectStatus.Cancelled => "cancelled",
            ProjectStatus.Active => "active",
            _ => "planned"
        };
    }

    // What the user can do around one project, including archived ones
    // (restoring needs to see them). Null when the project does not exist.
    private async Task<ProjectManagementState?> GetProjectManagementStateAsync(
        Guid projectId,
        string userId)
    {
        if (projectId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return await _dbContext.Projects
            .AsNoTracking()
            .Where(project => project.Id == projectId)
            .Select(project => new ProjectManagementState(
                project.Team.WorkspaceId,
                project.Team.Workspace.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive &&
                    (member.Role == WorkspaceRole.Owner ||
                     member.Role == WorkspaceRole.Admin)) ||
                project.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive),
                project.Team.Workspace.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive &&
                    (member.Role == WorkspaceRole.Owner ||
                     member.Role == WorkspaceRole.Admin)) ||
                project.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive &&
                    member.Role == ProjectRole.Manager),
                project.IsArchived,
                project.Team.IsArchived || project.Team.Workspace.IsArchived))
            .SingleOrDefaultAsync();
    }

    // WorkspaceId      = the workspace that owns the project, for activity logs
    // CanSee           = ProjectAccess.ReadableBy rule (Owner/Admin or any member)
    // CanManage        = ProjectAccess.ManageableBy rule (Owner/Admin or Manager)
    // IsParentArchived = the team or its workspace is archived
    private sealed record ProjectManagementState(
        Guid WorkspaceId,
        bool CanSee,
        bool CanManage,
        bool IsProjectArchived,
        bool IsParentArchived);
}
