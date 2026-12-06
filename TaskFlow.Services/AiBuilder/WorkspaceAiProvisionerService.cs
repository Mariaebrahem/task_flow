using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;
using TaskFlow.Services.AiBuilder.Models;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Services.AiBuilder;

public sealed class WorkspaceAiProvisionerService : IWorkspaceAiProvisionerService
{
    private const string NoMatchingTasksError = "لم يتم العثور على المهام المطابقة في المشروع لتحديثها. يرجى تحديد اسم المهمة بدقة.";

    private readonly ApplicationDbContext _dbContext;

    public WorkspaceAiProvisionerService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<AiProvisionResult> ProvisionAsync(
        WorkspaceBlueprint blueprint,
        string creatorUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(creatorUserId))
            return AiProvisionResult.Failure("User must be authenticated.");

        if (string.IsNullOrWhiteSpace(blueprint.ProjectName))
            return AiProvisionResult.Failure("Project name is required.");

        if (blueprint.ExistingProjectId.HasValue)
        {
            return await ProvisionExistingProjectAsync(
                blueprint,
                creatorUserId,
                blueprint.ExistingProjectId.Value,
                cancellationToken);
        }

        var now = DateTime.UtcNow;

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            // 1. Create Workspace & add creator as Owner
            var workspace = new Workspace
            {
                Id = Guid.NewGuid(),
                Name = TrimMax(
                    string.IsNullOrWhiteSpace(blueprint.WorkspaceName)
                        ? $"{blueprint.ProjectName} Workspace"
                        : blueprint.WorkspaceName,
                    150),
                Description = blueprint.WorkspaceDescription,
                CreatedAt = now
            };

            _dbContext.Workspaces.Add(workspace);
            _dbContext.WorkspaceMembers.Add(new WorkspaceMember
            {
                WorkspaceId = workspace.Id,
                UserId = creatorUserId,
                Role = WorkspaceRole.Owner,
                JoinedAt = now
            });

            // 2. Create Team & add creator as Lead
            var team = new Team
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspace.Id,
                Name = TrimMax(
                    string.IsNullOrWhiteSpace(blueprint.TeamName)
                        ? $"{blueprint.ProjectName} Team"
                        : blueprint.TeamName,
                    150),
                CreatedAt = now
            };

            _dbContext.Teams.Add(team);
            _dbContext.TeamMembers.Add(new TeamMember
            {
                TeamId = team.Id,
                UserId = creatorUserId,
                Role = TeamRole.Lead,
                JoinedAt = now
            });

            // 3. Create Project & add creator as Manager
            var project = new Project
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                Name = TrimMax(blueprint.ProjectName, 150),
                Description = blueprint.ProjectDescription,
                CreatedAt = now
            };

            _dbContext.Projects.Add(project);
            _dbContext.ProjectMembers.Add(new ProjectMember
            {
                ProjectId = project.Id,
                UserId = creatorUserId,
                Role = ProjectRole.Manager,
                JoinedAt = now
            });

            // 4. Create Board & BoardColumns
            var board = new Board
            {
                Id = Guid.NewGuid(),
                ProjectId = project.Id,
                Name = TrimMax(
                    string.IsNullOrWhiteSpace(blueprint.BoardName) ? "Main Board" : blueprint.BoardName,
                    150),
                CreatedAt = now
            };
            _dbContext.Boards.Add(board);

            var columnInputs = blueprint.Columns.Count > 0
                ? blueprint.Columns
                : new List<BlueprintColumn>
                {
                    new() { Name = "To Do", Position = 0, IsCompleted = false },
                    new() { Name = "In Progress", Position = 1, IsCompleted = false },
                    new() { Name = "Done", Position = 2, IsCompleted = true }
                };

            var columnMap = new Dictionary<string, BoardColumn>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < columnInputs.Count; i++)
            {
                var colInput = columnInputs[i];
                var colName = TrimMax(
                    string.IsNullOrWhiteSpace(colInput.Name) ? $"Column {i + 1}" : colInput.Name,
                    100);

                var column = new BoardColumn
                {
                    Id = Guid.NewGuid(),
                    BoardId = board.Id,
                    Name = colName,
                    Position = i,
                    WipLimit = colInput.WipLimit is > 0 ? colInput.WipLimit : null,
                    IsDefault = i == 0,
                    IsCompleted = colInput.IsCompleted,
                    CreatedAt = now
                };

                _dbContext.BoardColumns.Add(column);
                columnMap.TryAdd(colName, column);
            }

            var defaultColumn = columnMap.Values.First();

            // 5. Resolve Members & Create Invitations for unregistered emails
            var allEmails = blueprint.Members
                .Select(m => m.Email?.Trim().ToLowerInvariant())
                .Concat(blueprint.Tasks.SelectMany(t => t.AssigneeEmails).Select(e => e?.Trim().ToLowerInvariant()))
                .Where(e => !string.IsNullOrWhiteSpace(e) && e!.Contains('@'))
                .Distinct()
                .Cast<string>()
                .ToList();

            var existingUsers = await _dbContext.Users
                .Where(u => u.Email != null && allEmails.Contains(u.Email.ToLower()))
                .ToListAsync(cancellationToken);

            var userByEmail = existingUsers
                .Where(u => !string.IsNullOrWhiteSpace(u.Email))
                .ToDictionary(u => u.Email!.Trim().ToLowerInvariant(), u => u);

            int addedMembersCount = 0;
            int invitationsCount = 0;

            foreach (var email in allEmails)
            {
                if (userByEmail.TryGetValue(email, out var existingUser))
                {
                    if (existingUser.Id == creatorUserId)
                        continue;

                    var isManager = blueprint.Members.Any(m =>
                        string.Equals(m.Email?.Trim(), email, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(m.Role?.Trim(), "Manager", StringComparison.OrdinalIgnoreCase));

                    _dbContext.WorkspaceMembers.Add(new WorkspaceMember
                    {
                        WorkspaceId = workspace.Id,
                        UserId = existingUser.Id,
                        Role = isManager ? WorkspaceRole.Admin : WorkspaceRole.Member,
                        JoinedAt = now
                    });

                    _dbContext.TeamMembers.Add(new TeamMember
                    {
                        TeamId = team.Id,
                        UserId = existingUser.Id,
                        Role = isManager ? TeamRole.Lead : TeamRole.Member,
                        JoinedAt = now
                    });

                    _dbContext.ProjectMembers.Add(new ProjectMember
                    {
                        ProjectId = project.Id,
                        UserId = existingUser.Id,
                        Role = isManager ? ProjectRole.Manager : ProjectRole.Member,
                        JoinedAt = now
                    });

                    addedMembersCount++;
                }
                else
                {
                    var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
                    var tokenHash = Convert.ToHexString(
                        SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

                    _dbContext.WorkspaceInvitations.Add(new WorkspaceInvitation
                    {
                        Id = Guid.NewGuid(),
                        WorkspaceId = workspace.Id,
                        InvitedEmail = email,
                        InvitedRole = WorkspaceRole.Member,
                        TokenHash = tokenHash,
                        ExpiresAt = now.AddDays(7),
                        Status = InvitationStatus.Pending,
                        InvitedByUserId = creatorUserId,
                        CreatedAt = now
                    });

                    invitationsCount++;
                }
            }

            // 6. Create Tasks & Assignees
            var positionByColumn = new Dictionary<Guid, int>();
            int createdTasksCount = 0;

            foreach (var taskInput in blueprint.Tasks)
            {
                if (string.IsNullOrWhiteSpace(taskInput.Title))
                    continue;

                var targetColumn = !string.IsNullOrWhiteSpace(taskInput.ColumnName) &&
                                   columnMap.TryGetValue(taskInput.ColumnName.Trim(), out var matchedCol)
                    ? matchedCol
                    : defaultColumn;

                positionByColumn.TryGetValue(targetColumn.Id, out var nextPos);
                positionByColumn[targetColumn.Id] = nextPos + 1;

                var task = new TaskEntity
                {
                    Id = Guid.NewGuid(),
                    BoardColumnId = targetColumn.Id,
                    CreatedByUserId = creatorUserId,
                    Title = TrimMax(taskInput.Title.Trim(), 200),
                    Description = taskInput.Description,
                    Priority = taskInput.Priority,
                    Position = nextPos,
                    StartDate = taskInput.StartDate,
                    DueDate = taskInput.DueDate,
                    EstimatedMinutes = taskInput.EstimatedMinutes is > 0 ? taskInput.EstimatedMinutes : null,
                    CreatedAt = now
                };

                _dbContext.Tasks.Add(task);
                createdTasksCount++;

                var assignedUserIds = new HashSet<string>();
                foreach (var rawEmail in taskInput.AssigneeEmails)
                {
                    var normalized = rawEmail?.Trim().ToLowerInvariant();
                    if (!string.IsNullOrWhiteSpace(normalized) &&
                        userByEmail.TryGetValue(normalized, out var assigneeUser) &&
                        assignedUserIds.Add(assigneeUser.Id))
                    {
                        _dbContext.TaskAssignees.Add(new TaskAssignee
                        {
                            Id = Guid.NewGuid(),
                            TaskId = task.Id,
                            UserId = assigneeUser.Id,
                            AssignedAt = now,
                            AssignedByUserId = creatorUserId
                        });
                    }
                }
            }

            if (blueprint.Tasks.Count > 0 && createdTasksCount == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return AiProvisionResult.Failure(NoMatchingTasksError);
            }

            // 7. Log Activity
            _dbContext.ActivityLogs.Add(new ActivityLog
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspace.Id,
                ProjectId = project.Id,
                UserId = creatorUserId,
                EntityType = ActivityEntityTypes.Project,
                EntityId = project.Id,
                ActionType = ActivityActionType.Created,
                Description = $"Created workspace '{workspace.Name}' and project '{project.Name}' with {createdTasksCount} task(s) via AI Workspace Builder.",
                CreatedAt = now
            });

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return AiProvisionResult.Success(
                workspace.Id,
                project.Id,
                board.Id,
                createdTasksCount,
                addedMembersCount,
                invitationsCount);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            return AiProvisionResult.Failure($"Failed to build workspace: {ex.Message}");
        }
    }

    private async Task<AiProvisionResult> ProvisionExistingProjectAsync(
        WorkspaceBlueprint blueprint,
        string creatorUserId,
        Guid projectId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var project = await _dbContext.Projects
                .Include(item => item.Members)
                .Include(item => item.Team)
                    .ThenInclude(team => team.Members)
                .Include(item => item.Team)
                    .ThenInclude(team => team.Workspace)
                        .ThenInclude(workspace => workspace.Members)
                .Include(item => item.Boards)
                    .ThenInclude(board => board.Columns)
                .FirstOrDefaultAsync(item => item.Id == projectId && !item.IsArchived, cancellationToken);

            if (project is null || project.Team.IsArchived || project.Team.Workspace.IsArchived)
                return AiProvisionResult.Failure("The selected project is unavailable.");

            var workspaceRole = project.Team.Workspace.Members
                .FirstOrDefault(member => member.UserId == creatorUserId && member.IsActive)?.Role;
            var projectRole = project.Members
                .FirstOrDefault(member => member.UserId == creatorUserId && member.IsActive)?.Role;
            var isWorkspaceAdmin = workspaceRole is WorkspaceRole.Owner or WorkspaceRole.Admin;
            var canWrite = isWorkspaceAdmin || projectRole is ProjectRole.Manager or ProjectRole.Member;
            var canManage = isWorkspaceAdmin || projectRole == ProjectRole.Manager;
            if (!canWrite)
                return AiProvisionResult.Failure("You do not have permission to change this project.");

            var board = blueprint.ExistingBoardId.HasValue
                ? project.Boards.FirstOrDefault(item => item.Id == blueprint.ExistingBoardId.Value && !item.IsArchived)
                : project.Boards
                    .Where(item => !item.IsArchived)
                    .OrderByDescending(item => item.IsDefault)
                    .ThenBy(item => item.CreatedAt)
                    .FirstOrDefault();
            if (board is null)
                return AiProvisionResult.Failure("The selected project does not have an available board to update.");

            var now = DateTime.UtcNow;
            var columnMap = board.Columns.ToDictionary(column => column.Name, StringComparer.OrdinalIgnoreCase);
            var nextColumnPosition = board.Columns.Count == 0 ? 0 : board.Columns.Max(column => column.Position) + 1;
            var createdColumnsCount = 0;
            foreach (var columnInput in blueprint.Columns)
            {
                var name = columnInput.Name?.Trim();
                if (string.IsNullOrWhiteSpace(name) || columnMap.ContainsKey(name))
                    continue;

                var column = new BoardColumn
                {
                    Id = Guid.NewGuid(),
                    BoardId = board.Id,
                    Name = TrimMax(name, 100),
                    Position = nextColumnPosition++,
                    WipLimit = columnInput.WipLimit is > 0 ? columnInput.WipLimit : null,
                    IsDefault = board.Columns.Count == 0 && nextColumnPosition == 1,
                    IsCompleted = columnInput.IsCompleted,
                    CreatedAt = now
                };
                board.Columns.Add(column);
                _dbContext.BoardColumns.Add(column);
                columnMap.Add(column.Name, column);
                createdColumnsCount++;
            }

            if (columnMap.Count == 0)
                return AiProvisionResult.Failure("The selected board has no columns; add a column before adding tasks.");

            var membershipEmails = blueprint.Members
                .Select(member => member.Email?.Trim().ToLowerInvariant())
                .Concat(blueprint.Tasks.SelectMany(task => task.AssigneeEmails ?? new List<string>())
                    .Select(email => email?.Trim().ToLowerInvariant()))
                .Where(email => !string.IsNullOrWhiteSpace(email) && email.Contains('@'))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Cast<string>()
                .ToList();
            var allEmails = membershipEmails
                .Concat(blueprint.TaskUpdates.SelectMany(update => update.AssigneeEmails ?? new List<string>())
                    .Select(email => email?.Trim().ToLowerInvariant()))
                .Where(email => !string.IsNullOrWhiteSpace(email) && email.Contains('@'))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Cast<string>()
                .ToList();

            var existingUsers = await _dbContext.Users
                .Where(user => user.Email != null && allEmails.Contains(user.Email.ToLower()))
                .ToListAsync(cancellationToken);
            var userByEmail = existingUsers
                .Where(user => !string.IsNullOrWhiteSpace(user.Email))
                .ToDictionary(user => user.Email!.Trim().ToLowerInvariant(), StringComparer.OrdinalIgnoreCase);
            var pendingInvitations = await _dbContext.WorkspaceInvitations
                .Where(invitation => invitation.WorkspaceId == project.Team.WorkspaceId &&
                    invitation.Status == InvitationStatus.Pending && allEmails.Contains(invitation.InvitedEmail.ToLower()))
                .Select(invitation => invitation.InvitedEmail.ToLower())
                .ToListAsync(cancellationToken);
            var pendingInvitationEmails = pendingInvitations.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var requestedMembershipChanges = membershipEmails.Any(email =>
            {
                if (!userByEmail.TryGetValue(email, out var user))
                    return !pendingInvitationEmails.Contains(email);
                if (user.Id == creatorUserId)
                    return false;
                return !project.Members.Any(member => member.UserId == user.Id && member.IsActive) ||
                    !project.Team.Members.Any(member => member.UserId == user.Id && member.IsActive) ||
                    !project.Team.Workspace.Members.Any(member => member.UserId == user.Id && member.IsActive);
            });
            if (!canManage && (blueprint.Members.Count > 0 || createdColumnsCount > 0 || requestedMembershipChanges))
                return AiProvisionResult.Failure("You need project manager or workspace admin access to change columns or members.");

            var addedMembersCount = 0;
            var invitationsCount = 0;
            foreach (var email in membershipEmails)
            {
                if (!userByEmail.TryGetValue(email, out var user))
                {
                    if (pendingInvitationEmails.Contains(email))
                        continue;

                    var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
                    _dbContext.WorkspaceInvitations.Add(new WorkspaceInvitation
                    {
                        Id = Guid.NewGuid(),
                        WorkspaceId = project.Team.WorkspaceId,
                        InvitedEmail = email,
                        InvitedRole = WorkspaceRole.Member,
                        TokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))),
                        ExpiresAt = now.AddDays(7),
                        Status = InvitationStatus.Pending,
                        InvitedByUserId = creatorUserId,
                        CreatedAt = now
                    });
                    invitationsCount++;
                    continue;
                }

                if (user.Id == creatorUserId)
                    continue;

                var isManager = blueprint.Members.Any(member =>
                    string.Equals(member.Email?.Trim(), email, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(member.Role?.Trim(), "Manager", StringComparison.OrdinalIgnoreCase));
                var addedMembership = EnsureWorkspaceMembership(
                    project.Team.Workspace.Members, project.Team.WorkspaceId, user.Id,
                    isManager ? WorkspaceRole.Admin : WorkspaceRole.Member, now);
                addedMembership |= EnsureTeamMembership(
                    project.Team.Members, project.TeamId, user.Id,
                    isManager ? TeamRole.Lead : TeamRole.Member, now);
                addedMembership |= EnsureProjectMembership(
                    project.Members, project.Id, user.Id,
                    isManager ? ProjectRole.Manager : ProjectRole.Member, now);
                if (addedMembership)
                    addedMembersCount++;
            }

            var boardColumnIds = board.Columns.Select(column => column.Id).ToList();
            var positionByColumn = await _dbContext.Tasks
                .Where(task => boardColumnIds.Contains(task.BoardColumnId))
                .GroupBy(task => task.BoardColumnId)
                .Select(group => new { ColumnId = group.Key, NextPosition = group.Max(task => task.Position) + 1 })
                .ToDictionaryAsync(item => item.ColumnId, item => item.NextPosition, cancellationToken);
            var activeTaskCountByColumn = await _dbContext.Tasks
                .Where(task => boardColumnIds.Contains(task.BoardColumnId) && !task.IsArchived)
                .GroupBy(task => task.BoardColumnId)
                .Select(group => new { ColumnId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(item => item.ColumnId, item => item.Count, cancellationToken);

            var createdTasksCount = 0;
            foreach (var taskInput in blueprint.Tasks)
            {
                if (string.IsNullOrWhiteSpace(taskInput.Title))
                    continue;

                var targetColumn = !string.IsNullOrWhiteSpace(taskInput.ColumnName) &&
                    columnMap.TryGetValue(taskInput.ColumnName.Trim(), out var matchedColumn)
                    ? matchedColumn
                    : board.Columns.OrderBy(column => column.Position).First();
                positionByColumn.TryGetValue(targetColumn.Id, out var position);
                positionByColumn[targetColumn.Id] = position + 1;
                activeTaskCountByColumn.TryGetValue(targetColumn.Id, out var activeTaskCount);
                activeTaskCountByColumn[targetColumn.Id] = activeTaskCount + 1;

                var task = new TaskEntity
                {
                    Id = Guid.NewGuid(),
                    BoardColumnId = targetColumn.Id,
                    CreatedByUserId = creatorUserId,
                    Title = TrimMax(taskInput.Title.Trim(), 200),
                    Description = taskInput.Description,
                    Priority = taskInput.Priority,
                    Position = position,
                    StartDate = taskInput.StartDate,
                    DueDate = taskInput.DueDate,
                    EstimatedMinutes = taskInput.EstimatedMinutes is > 0 ? taskInput.EstimatedMinutes : null,
                    CreatedAt = now
                };
                _dbContext.Tasks.Add(task);
                createdTasksCount++;

                var assignedUserIds = new HashSet<string>();
                foreach (var rawEmail in taskInput.AssigneeEmails ?? new List<string>())
                {
                    var normalizedEmail = rawEmail?.Trim().ToLowerInvariant();
                    if (!string.IsNullOrWhiteSpace(normalizedEmail) &&
                        userByEmail.TryGetValue(normalizedEmail, out var assignee) &&
                        assignedUserIds.Add(assignee.Id))
                    {
                        _dbContext.TaskAssignees.Add(new TaskAssignee
                        {
                            Id = Guid.NewGuid(),
                            TaskId = task.Id,
                            UserId = assignee.Id,
                            AssignedAt = now,
                            AssignedByUserId = creatorUserId
                        });
                    }
                }
            }

            var updatedTasksCount = 0;
            if (blueprint.TaskUpdates.Count > 0)
            {
                var tasksOnBoard = await _dbContext.Tasks
                    .Include(task => task.Assignees)
                    .Where(task => boardColumnIds.Contains(task.BoardColumnId) && !task.IsArchived)
                    .ToListAsync(cancellationToken);
                var taskById = tasksOnBoard.ToDictionary(task => task.Id);
                var resolvedUpdates = new List<(BlueprintTaskUpdate Update, TaskEntity Task)>();
                var defaultColumn = board.Columns
                    .OrderByDescending(column => column.IsDefault)
                    .ThenBy(column => column.Position)
                    .First();
                foreach (var update in blueprint.TaskUpdates)
                {
                    var hasTaskId = Guid.TryParse(update.TaskId, out var parsedTaskId);
                    TaskEntity? task = null;
                    if (hasTaskId)
                        taskById.TryGetValue(parsedTaskId, out task);

                    var taskTitle = !string.IsNullOrWhiteSpace(update.TaskTitle)
                        ? update.TaskTitle.Trim()
                        : hasTaskId ? null : update.TaskId?.Trim();
                    var isAmbiguousMatch = false;
                    var normalizedTarget = string.IsNullOrWhiteSpace(taskTitle) ? string.Empty : NormalizeTitle(taskTitle);
                    if (task is null && normalizedTarget.Length > 0)
                    {
                        var exactMatches = tasksOnBoard.Where(existing =>
                            NormalizeTitle(existing.Title) == normalizedTarget).ToList();
                        if (exactMatches.Count == 1)
                        {
                            task = exactMatches[0];
                        }
                        else if (exactMatches.Count == 0)
                        {
                            var partialMatches = tasksOnBoard.Where(existing =>
                            {
                                var normalizedExisting = NormalizeTitle(existing.Title);
                                return normalizedExisting.Contains(normalizedTarget, StringComparison.Ordinal) ||
                                    normalizedTarget.Contains(normalizedExisting, StringComparison.Ordinal);
                            }).ToList();
                            if (partialMatches.Count == 1)
                                task = partialMatches[0];
                            else
                                isAmbiguousMatch = partialMatches.Count > 1;
                        }
                        else
                        {
                            isAmbiguousMatch = true;
                        }
                    }

                    if (task is null && !isAmbiguousMatch &&
                        (update.ChecklistItems is null || update.ChecklistItems.Count == 0) &&
                        !string.IsNullOrWhiteSpace(update.TaskTitle) && normalizedTarget.Length > 0)
                    {
                        positionByColumn.TryGetValue(defaultColumn.Id, out var position);
                        positionByColumn[defaultColumn.Id] = position + 1;
                        activeTaskCountByColumn.TryGetValue(defaultColumn.Id, out var activeTaskCount);
                        activeTaskCountByColumn[defaultColumn.Id] = activeTaskCount + 1;

                        task = new TaskEntity
                        {
                            Id = Guid.NewGuid(),
                            BoardColumnId = defaultColumn.Id,
                            CreatedByUserId = creatorUserId,
                            Title = TrimMax(update.TaskTitle.Trim(), 200),
                            Description = update.Description,
                            Priority = update.Priority ?? TaskPriority.Medium,
                            DueDate = update.DueDate,
                            Position = position,
                            CreatedAt = now
                        };
                        _dbContext.Tasks.Add(task);
                        createdTasksCount++;
                        taskById.Add(task.Id, task);
                        tasksOnBoard.Add(task);

                        foreach (var email in update.AssigneeEmails.Distinct(StringComparer.OrdinalIgnoreCase))
                        {
                            if (!userByEmail.TryGetValue(email.Trim(), out var assignee))
                                continue;

                            var taskAssignee = new TaskAssignee
                            {
                                Id = Guid.NewGuid(),
                                TaskId = task.Id,
                                UserId = assignee.Id,
                                AssignedAt = now,
                                AssignedByUserId = creatorUserId
                            };
                            task.Assignees.Add(taskAssignee);
                            _dbContext.TaskAssignees.Add(taskAssignee);
                        }

                        continue;
                    }

                    if (task is null || resolvedUpdates.Any(item => item.Task.Id == task.Id))
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return AiProvisionResult.Failure(NoMatchingTasksError);
                    }

                    resolvedUpdates.Add((update, task));
                }

                foreach (var (update, task) in resolvedUpdates)
                {
                    if (!string.IsNullOrWhiteSpace(update.ColumnName) &&
                        columnMap.TryGetValue(update.ColumnName.Trim(), out var targetColumn) &&
                        task.BoardColumnId != targetColumn.Id)
                    {
                        activeTaskCountByColumn.TryGetValue(task.BoardColumnId, out var sourceCount);
                        activeTaskCountByColumn[task.BoardColumnId] = sourceCount - 1;
                        activeTaskCountByColumn.TryGetValue(targetColumn.Id, out var targetCount);
                        activeTaskCountByColumn[targetColumn.Id] = targetCount + 1;
                    }
                }

                if (board.Columns.Any(column => column.WipLimit.HasValue &&
                    activeTaskCountByColumn.GetValueOrDefault(column.Id) > column.WipLimit.Value))
                    return AiProvisionResult.Failure("The requested task changes would exceed a board column WIP limit.");

                var checklistTaskIds = resolvedUpdates
                    .Where(item => item.Update.ChecklistItems?.Any(title => !string.IsNullOrWhiteSpace(title)) == true)
                    .Select(item => item.Task.Id)
                    .ToList();
                var checklistPositionByTask = checklistTaskIds.Count == 0
                    ? new Dictionary<Guid, int>()
                    : await _dbContext.ChecklistItems
                        .Where(item => checklistTaskIds.Contains(item.TaskId))
                        .GroupBy(item => item.TaskId)
                        .Select(group => new { TaskId = group.Key, NextPosition = group.Max(item => item.Position) + 1 })
                        .ToDictionaryAsync(item => item.TaskId, item => item.NextPosition, cancellationToken);

                foreach (var (update, task) in resolvedUpdates)
                {
                    var taskChanged = false;
                    if (update.Priority.HasValue && task.Priority != update.Priority.Value)
                    {
                        task.Priority = update.Priority.Value;
                        taskChanged = true;
                    }
                    if (update.DueDate.HasValue && task.DueDate != update.DueDate.Value)
                    {
                        task.DueDate = update.DueDate.Value;
                        taskChanged = true;
                    }
                    if (!string.IsNullOrWhiteSpace(update.ColumnName))
                    {
                        if (!columnMap.TryGetValue(update.ColumnName.Trim(), out var targetColumn))
                            return AiProvisionResult.Failure("The requested task destination column is unavailable.");
                        if (task.BoardColumnId != targetColumn.Id)
                        {
                            positionByColumn.TryGetValue(targetColumn.Id, out var nextPosition);
                            task.BoardColumnId = targetColumn.Id;
                            task.Position = nextPosition;
                            task.CompletedAt = targetColumn.IsCompleted
                                ? task.CompletedAt ?? now
                                : null;
                            positionByColumn[targetColumn.Id] = nextPosition + 1;
                            taskChanged = true;
                        }
                    }

                    foreach (var email in update.AssigneeEmails.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (!userByEmail.TryGetValue(email.Trim(), out var assignee) ||
                            task.Assignees.Any(existing => existing.UserId == assignee.Id))
                            continue;

                        _dbContext.TaskAssignees.Add(new TaskAssignee
                        {
                            Id = Guid.NewGuid(),
                            TaskId = task.Id,
                            UserId = assignee.Id,
                            AssignedAt = now,
                            AssignedByUserId = creatorUserId
                        });
                        taskChanged = true;
                    }

                    foreach (var checklistTitle in update.ChecklistItems ?? new List<string>())
                    {
                        var trimmedTitle = checklistTitle?.Trim();
                        if (string.IsNullOrWhiteSpace(trimmedTitle))
                            continue;

                        checklistPositionByTask.TryGetValue(task.Id, out var position);
                        _dbContext.ChecklistItems.Add(new ChecklistItem
                        {
                            Id = Guid.NewGuid(),
                            TaskId = task.Id,
                            Title = TrimMax(trimmedTitle, 300),
                            IsCompleted = false,
                            Position = position,
                            CreatedAt = now
                        });
                        checklistPositionByTask[task.Id] = position + 1;
                        taskChanged = true;
                    }

                    if (taskChanged)
                    {
                        task.UpdatedAt = now;
                        updatedTasksCount++;
                    }
                }
            }

            if ((blueprint.Tasks.Count > 0 || blueprint.TaskUpdates.Count > 0) &&
                createdTasksCount + updatedTasksCount == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return AiProvisionResult.Failure(NoMatchingTasksError);
            }

            if (createdTasksCount + updatedTasksCount + addedMembersCount + invitationsCount + createdColumnsCount == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return AiProvisionResult.Failure("لم يتم تنفيذ أي تغييرات على المشروع.");
            }

            _dbContext.ActivityLogs.Add(new ActivityLog
            {
                Id = Guid.NewGuid(),
                WorkspaceId = project.Team.WorkspaceId,
                ProjectId = project.Id,
                UserId = creatorUserId,
                EntityType = ActivityEntityTypes.Project,
                EntityId = project.Id,
                ActionType = ActivityActionType.Updated,
                Description = $"Added {createdTasksCount} task(s), updated {updatedTasksCount} task(s), and updated members through AI Workspace Assistant.", 
                CreatedAt = now
            });

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return AiProvisionResult.Success(
                project.Team.WorkspaceId,
                project.Id,
                board.Id,
                createdTasksCount,
                addedMembersCount,
                invitationsCount,
                updatedTasksCount,
                createdColumnsCount);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            return AiProvisionResult.Failure($"Failed to update project: {ex.Message}");
        }
    }

    private bool EnsureWorkspaceMembership(
        ICollection<WorkspaceMember> memberships,
        Guid workspaceId,
        string userId,
        WorkspaceRole role,
        DateTime joinedAt)
    {
        var membership = memberships.FirstOrDefault(item => item.UserId == userId);
        if (membership is not null)
        {
            if (!membership.IsActive)
            {
                membership.IsActive = true;
                membership.Role = role;
                membership.JoinedAt = joinedAt;
                return true;
            }
            return false;
        }

        var newMembership = new WorkspaceMember
        {
            WorkspaceId = workspaceId,
            UserId = userId,
            Role = role,
            JoinedAt = joinedAt
        };
        memberships.Add(newMembership);
        _dbContext.WorkspaceMembers.Add(newMembership);
        return true;
    }

    private bool EnsureTeamMembership(
        ICollection<TeamMember> memberships,
        Guid teamId,
        string userId,
        TeamRole role,
        DateTime joinedAt)
    {
        var membership = memberships.FirstOrDefault(item => item.UserId == userId);
        if (membership is not null)
        {
            if (!membership.IsActive)
            {
                membership.IsActive = true;
                membership.Role = role;
                membership.JoinedAt = joinedAt;
                return true;
            }
            return false;
        }

        var newMembership = new TeamMember
        {
            TeamId = teamId,
            UserId = userId,
            Role = role,
            JoinedAt = joinedAt
        };
        memberships.Add(newMembership);
        _dbContext.TeamMembers.Add(newMembership);
        return true;
    }

    private bool EnsureProjectMembership(
        ICollection<ProjectMember> memberships,
        Guid projectId,
        string userId,
        ProjectRole role,
        DateTime joinedAt)
    {
        var membership = memberships.FirstOrDefault(item => item.UserId == userId);
        if (membership is not null)
        {
            if (!membership.IsActive)
            {
                membership.IsActive = true;
                membership.Role = role;
                membership.JoinedAt = joinedAt;
                return true;
            }
            return false;
        }

        var newMembership = new ProjectMember
        {
            ProjectId = projectId,
            UserId = userId,
            Role = role,
            JoinedAt = joinedAt
        };
        memberships.Add(newMembership);
        _dbContext.ProjectMembers.Add(newMembership);
        return true;
    }

    private static string NormalizeTitle(string value)
    {
        var normalized = value.Trim().ToLowerInvariant()
            .Replace('أ', 'ا')
            .Replace('إ', 'ا')
            .Replace('آ', 'ا')
            .Replace('ة', 'ه')
            .Replace('ى', 'ي');
        return normalized.StartsWith("يوم ", StringComparison.Ordinal)
            ? normalized[4..].TrimStart()
            : normalized;
    }

    private static string TrimMax(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}