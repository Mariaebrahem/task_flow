using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Notifications;
using TaskFlow.Services.Projects;

namespace TaskFlow.Services.Tasks.Comments;

public sealed class TaskCommentService : ITaskCommentService
{
    private const int PageSize = 50;
    private const int MaxContentLength = 5000;
    private const int MaxMentions = 20;

    private static readonly Regex MentionPattern = new(
        @"@([A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,})",
        RegexOptions.Compiled);

    private readonly ApplicationDbContext _dbContext;

    public TaskCommentService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    private readonly record struct ProjectPermissions(
        bool CanRead, bool CanWrite, bool CanManage);

    private async Task<ProjectPermissions> GetPermissionsAsync(
        Guid projectId, string userId)
    {
        if (await _dbContext.Projects.ManageableBy(userId)
                .AnyAsync(p => p.Id == projectId))
            return new(true, true, true);

        if (await _dbContext.Projects.WritableBy(userId)
                .AnyAsync(p => p.Id == projectId))
            return new(true, true, false);

        var canRead = await _dbContext.Projects.ReadableBy(userId)
            .AnyAsync(p => p.Id == projectId);

        return new(canRead, false, false);
    }

    private sealed record TaskInfo(
        Guid WorkspaceId,
        Guid ProjectId,
        string Title,
        bool IsArchived);

    private async Task<TaskInfo?> GetTaskInfoAsync(Guid taskId)
    {
        return await _dbContext.Tasks
            .AsNoTracking()
            .Where(t => t.Id == taskId && !t.BoardColumn.Board.IsArchived)
            .Select(t => new TaskInfo(
                t.BoardColumn.Board.Project.Team.WorkspaceId,
                t.BoardColumn.Board.ProjectId,
                t.Title,
                t.IsArchived))
            .SingleOrDefaultAsync();
    }

    public async Task<TaskCommentList?> GetCommentsAsync(
        Guid taskId, string userId, int page = 1)
    {
        if (taskId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
            return null;

        var info = await GetTaskInfoAsync(taskId);
        if (info is null) return null;

        var permissions = await GetPermissionsAsync(info.ProjectId, userId);
        if (!permissions.CanRead) return null;

        if (page < 1) page = 1;

        var query = _dbContext.TaskComments
            .AsNoTracking()
            .Where(c => c.TaskId == taskId);

        var total = await query.CountAsync();

        var items = await query
            .OrderByDescending(c => c.CreatedAt)
            .Take(PageSize * page)
            .Select(c => new TaskCommentItem
            {
                Id = c.Id,
                TaskId = c.TaskId,
                ParentCommentId = c.ParentCommentId,
                UserId = c.UserId,
                AuthorName = c.User.FirstName + " " + c.User.LastName,
                Content = c.IsDeleted ? string.Empty : c.Content,
                CreatedAt = c.CreatedAt,
                UpdatedAt = c.UpdatedAt,
                IsDeleted = c.IsDeleted,
                IsEdited = !c.IsDeleted && c.UpdatedAt != null
            })
            .ToListAsync();

        items.Reverse();

        var canWrite = permissions.CanWrite && !info.IsArchived;

        foreach (var item in items)
        {
            var isAuthor = item.UserId == userId;

            item.CanEdit = !item.IsDeleted && isAuthor && canWrite;
            item.CanDelete = !item.IsDeleted && !info.IsArchived &&
                ((isAuthor && permissions.CanWrite) || permissions.CanManage);
        }

        // Only people who can post a comment need the mention list.
        var mentionCandidates = canWrite
            ? await GetMentionCandidatesAsync(info, userId)
            : Array.Empty<TaskMentionCandidate>();

        return new TaskCommentList
        {
            Items = items,
            Page = page,
            TotalCount = total,
            HasOlder = total > PageSize * page,
            CanComment = canWrite,
            MentionCandidates = mentionCandidates
        };
    }

    private async Task<IReadOnlyList<TaskMentionCandidate>> GetMentionCandidatesAsync(
        TaskInfo info, string userId)
    {
        var users = await MentionableUsers(info.ProjectId, info.WorkspaceId)
            .Where(user =>
                user.Id != userId &&
                user.Email != null &&
                user.Email != "")
            .Select(user => new
            {
                user.Id,
                user.FirstName,
                user.LastName,
                user.UserName,
                user.Email
            })
            .ToListAsync();

        return users
            .Select(user => new TaskMentionCandidate
            {
                UserId = user.Id,
                DisplayName = NotificationRecipients.FormatDisplayName(
                    user.Id,
                    user.FirstName,
                    user.LastName,
                    user.UserName,
                    user.Email),
                Email = user.Email!
            })
            .OrderBy(
                candidate => candidate.DisplayName,
                StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // The one definition of who can be mentioned on a task: active users
    // who can read its project. Both the suggestion list and the parser
    // use it, so every suggestion resolves to a real recipient.
    private IQueryable<ApplicationUser> MentionableUsers(
        Guid projectId, Guid workspaceId)
    {
        return _dbContext.Users
            .AsNoTracking()
            .Where(user =>
                user.IsActive &&
                (user.ProjectMemberships.Any(member =>
                     member.ProjectId == projectId &&
                     member.IsActive) ||
                 user.WorkspaceMemberships.Any(member =>
                     member.WorkspaceId == workspaceId &&
                     member.IsActive &&
                     (member.Role == WorkspaceRole.Owner ||
                      member.Role == WorkspaceRole.Admin))));
    }

    public async Task<TaskCommentResult> AddCommentAsync(
        Guid taskId, string userId, string content, Guid? parentCommentId)
    {
        if (taskId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
            return TaskCommentResult.NotFound();

        var info = await GetTaskInfoAsync(taskId);
        if (info is null) return TaskCommentResult.NotFound();

        var permissions = await GetPermissionsAsync(info.ProjectId, userId);
        if (!permissions.CanRead) return TaskCommentResult.NotFound();

        if (!permissions.CanWrite)
            return TaskCommentResult.Forbidden(
                "You have view-only access to this project, so you cannot comment.");

        if (info.IsArchived)
            return TaskCommentResult.Forbidden(
                "This task is archived, so it is read only.");

        var error = ValidateContent(content, out var trimmed);
        if (error is not null) return TaskCommentResult.Invalid(error);

        string? parentAuthorId = null;

        if (parentCommentId.HasValue)
        {
            var parent = await _dbContext.TaskComments
                .AsNoTracking()
                .Where(c => c.Id == parentCommentId.Value)
                .Select(c => new
                {
                    c.TaskId,
                    c.ParentCommentId,
                    c.IsDeleted,
                    c.UserId
                })
                .SingleOrDefaultAsync();

            if (parent is null || parent.TaskId != taskId)
                return TaskCommentResult.Invalid(
                    "The comment you are replying to could not be found.");

            if (parent.ParentCommentId is not null)
                return TaskCommentResult.Invalid(
                    "You can only reply to a top-level comment.");

            if (parent.IsDeleted)
                return TaskCommentResult.Invalid(
                    "You cannot reply to a deleted comment.");

            parentAuthorId = parent.UserId;
        }

        var comment = new TaskComment
        {
            Id = Guid.NewGuid(),
            TaskId = taskId,
            UserId = userId,
            ParentCommentId = parentCommentId,
            Content = trimmed,
            CreatedAt = DateTime.UtcNow
        };

        var mentionedUserIds = await ResolveMentionsAsync(
            trimmed, info.ProjectId, info.WorkspaceId);

        foreach (var mentionedId in mentionedUserIds)
        {
            comment.Mentions.Add(new TaskCommentMention
            {
                MentionedUserId = mentionedId
            });
        }

        _dbContext.TaskComments.Add(comment);

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: info.WorkspaceId,
            projectId: info.ProjectId,
            entityType: ActivityEntityTypes.Task,
            entityId: taskId,
            actionType: ActivityActionType.Commented,
            description: $"Comment added on task \"{info.Title}\".");

        await NotifyCommentAddedAsync(
            info,
            taskId,
            userId,
            mentionedUserIds,
            parentAuthorId);

        try
        {
            await _dbContext.SaveChangesAsync();
            return TaskCommentResult.Success(comment.Id);
        }
        catch (DbUpdateException)
        {
            return TaskCommentResult.Failed(
                "The comment could not be saved. Please try again.");
        }
    }

    public async Task<TaskCommentResult> UpdateCommentAsync(
        Guid taskId, Guid commentId, string userId, string content)
    {
        if (taskId == Guid.Empty || commentId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
            return TaskCommentResult.NotFound();

        var info = await GetTaskInfoAsync(taskId);
        if (info is null) return TaskCommentResult.NotFound();

        var permissions = await GetPermissionsAsync(info.ProjectId, userId);
        if (!permissions.CanRead) return TaskCommentResult.NotFound();

        var comment = await _dbContext.TaskComments
            .Include(c => c.Mentions)
            .SingleOrDefaultAsync(c =>
                c.Id == commentId && c.TaskId == taskId);

        if (comment is null || comment.IsDeleted)
            return TaskCommentResult.NotFound();

        if (comment.UserId != userId)
            return TaskCommentResult.Forbidden(
                "You can only edit your own comments.");

        if (!permissions.CanWrite)
            return TaskCommentResult.Forbidden(
                "You have view-only access to this project, so you cannot edit comments.");

        if (info.IsArchived)
            return TaskCommentResult.Forbidden(
                "This task is archived, so it is read only.");

        var error = ValidateContent(content, out var trimmed);
        if (error is not null) return TaskCommentResult.Invalid(error);

        var previousMentionIds = new HashSet<string>(
            comment.Mentions.Select(mention => mention.MentionedUserId),
            StringComparer.Ordinal);

        comment.Content = trimmed;
        comment.UpdatedAt = DateTime.UtcNow;

        _dbContext.TaskCommentMentions.RemoveRange(comment.Mentions);

        var mentionedUserIds = await ResolveMentionsAsync(
            trimmed, info.ProjectId, info.WorkspaceId);

        foreach (var mentionedId in mentionedUserIds)
        {
            _dbContext.TaskCommentMentions.Add(new TaskCommentMention
            {
                TaskCommentId = comment.Id,
                MentionedUserId = mentionedId
            });
        }

        // Only people added by the edit are notified; re-saving a comment
        // never repeats a mention notification.
        await NotifyMentionedUsersAsync(
            info,
            taskId,
            userId,
            mentionedUserIds
                .Where(id => !previousMentionIds.Contains(id))
                .ToList());

        try
        {
            await _dbContext.SaveChangesAsync();
            return TaskCommentResult.Success(comment.Id);
        }
        catch (DbUpdateException)
        {
            return TaskCommentResult.Failed(
                "The comment could not be saved. Please try again.");
        }
    }

    public async Task<TaskCommentResult> DeleteCommentAsync(
        Guid taskId, Guid commentId, string userId)
    {
        if (taskId == Guid.Empty || commentId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
            return TaskCommentResult.NotFound();

        var info = await GetTaskInfoAsync(taskId);
        if (info is null) return TaskCommentResult.NotFound();

        var permissions = await GetPermissionsAsync(info.ProjectId, userId);
        if (!permissions.CanRead) return TaskCommentResult.NotFound();

        var comment = await _dbContext.TaskComments
            .SingleOrDefaultAsync(c =>
                c.Id == commentId && c.TaskId == taskId);

        if (comment is null || comment.IsDeleted)
            return TaskCommentResult.NotFound();

        var isAuthor = comment.UserId == userId;

        if (!permissions.CanManage && !(isAuthor && permissions.CanWrite))
            return TaskCommentResult.Forbidden(
                "You do not have permission to delete this comment.");

        if (info.IsArchived)
            return TaskCommentResult.Forbidden(
                "This task is archived, so it is read only.");

        comment.IsDeleted = true;
        comment.DeletedAt = DateTime.UtcNow;
        comment.DeletedByUserId = userId;

        try
        {
            await _dbContext.SaveChangesAsync();
            return TaskCommentResult.Success(comment.Id);
        }
        catch (DbUpdateException)
        {
            return TaskCommentResult.Failed(
                "The comment could not be deleted. Please try again.");
        }
    }

    private static string? ValidateContent(string? content, out string trimmed)
    {
        trimmed = content?.Trim() ?? string.Empty;

        if (trimmed.Length == 0 || trimmed.Length > MaxContentLength)
            return "A comment must be between 1 and 5000 characters.";

        return null;
    }

    // One notification per person per comment, with this priority:
    // mention, then reply, then generic comment. The actor never receives
    // one. Call it before SaveChangesAsync so the comment, its mentions
    // and its notifications are written together.
    private async System.Threading.Tasks.Task NotifyCommentAddedAsync(
        TaskInfo info,
        Guid taskId,
        string actorUserId,
        IReadOnlyCollection<string> mentionedUserIds,
        string? parentAuthorId)
    {
        var mentionRecipients = NotificationRecipients.Excluding(
            mentionedUserIds, actorUserId);

        var handled = new HashSet<string>(
            mentionRecipients, StringComparer.Ordinal);

        var replyRecipients = parentAuthorId is null
            ? (IReadOnlyList<string>)Array.Empty<string>()
            : NotificationRecipients
                .Excluding(new[] { parentAuthorId }, actorUserId)
                .Where(id => !handled.Contains(id))
                .ToList();

        foreach (var recipientId in replyRecipients)
        {
            handled.Add(recipientId);
        }

        var audience = await NotificationRecipients.TaskAudienceAsync(
            _dbContext, taskId);

        var commentRecipients = NotificationRecipients
            .Excluding(audience, actorUserId)
            .Where(id => !handled.Contains(id))
            .ToList();

        if (mentionRecipients.Count == 0 &&
            replyRecipients.Count == 0 &&
            commentRecipients.Count == 0)
        {
            return;
        }

        var actorName = await NotificationRecipients.DisplayNameAsync(
            _dbContext, actorUserId);

        var actionUrl = $"/Task/Details/{taskId}";

        foreach (var recipientId in mentionRecipients)
        {
            AddMentionNotification(
                recipientId, actorName, info.Title, taskId, actionUrl);
        }

        foreach (var recipientId in replyRecipients)
        {
            _dbContext.AddNotification(
                userId: recipientId,
                type: NotificationType.CommentReply,
                title: "New reply",
                message: $"{actorName} replied to your comment on " +
                    $"\"{info.Title}\".",
                relatedEntityType: ActivityEntityTypes.Task,
                relatedEntityId: taskId,
                actionUrl: actionUrl);
        }

        foreach (var recipientId in commentRecipients)
        {
            _dbContext.AddNotification(
                userId: recipientId,
                type: NotificationType.Comment,
                title: "New comment",
                message: $"{actorName} commented on \"{info.Title}\".",
                relatedEntityType: ActivityEntityTypes.Task,
                relatedEntityId: taskId,
                actionUrl: actionUrl);
        }
    }

    // Used when an edit adds mentions. The caller passes only the newly
    // added ids, so saving the same text twice notifies nobody twice.
    private async System.Threading.Tasks.Task NotifyMentionedUsersAsync(
        TaskInfo info,
        Guid taskId,
        string actorUserId,
        IReadOnlyCollection<string> mentionedUserIds)
    {
        var recipients = NotificationRecipients.Excluding(
            mentionedUserIds, actorUserId);

        if (recipients.Count == 0)
        {
            return;
        }

        var actorName = await NotificationRecipients.DisplayNameAsync(
            _dbContext, actorUserId);

        var actionUrl = $"/Task/Details/{taskId}";

        foreach (var recipientId in recipients)
        {
            AddMentionNotification(
                recipientId, actorName, info.Title, taskId, actionUrl);
        }
    }

    private void AddMentionNotification(
        string recipientId,
        string actorName,
        string taskTitle,
        Guid taskId,
        string actionUrl)
    {
        _dbContext.AddNotification(
            userId: recipientId,
            type: NotificationType.Mention,
            title: "You were mentioned",
            message: $"{actorName} mentioned you in a comment on " +
                $"\"{taskTitle}\".",
            relatedEntityType: ActivityEntityTypes.Task,
            relatedEntityId: taskId,
            actionUrl: actionUrl);
    }

    // Resolves "@email" tokens to real users who can read the project.
    // One query, no per-mention loop.
    private async Task<List<string>> ResolveMentionsAsync(
        string content, Guid projectId, Guid workspaceId)
    {
        var emails = MentionPattern.Matches(content)
            .Select(m => m.Groups[1].Value.ToUpperInvariant())
            .Distinct()
            .Take(MaxMentions)
            .ToList();

        if (emails.Count == 0) return new List<string>();

        return await MentionableUsers(projectId, workspaceId)
            .Where(user =>
                user.NormalizedEmail != null &&
                emails.Contains(user.NormalizedEmail))
            .Select(user => user.Id)
            .ToListAsync();
    }
}