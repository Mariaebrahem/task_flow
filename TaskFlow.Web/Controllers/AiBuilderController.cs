using System.IO.Compression;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Entities;
using TaskFlow.Services.AiBuilder;
using TaskFlow.Data.Context;
using TaskFlow.Services.AiBuilder.Models;

namespace TaskFlow.Web.Controllers;

[Authorize]
public sealed class AiBuilderController : Controller
{
    private static readonly Regex RawGuidRegex = new(
        @"\b[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private const string MissingGeminiApiKeyError = "مفتاح Gemini:ApiKey غير مضاف في appsettings.json أو User Secrets على هذا الجهاز.";

    private readonly IWorkspaceAiPlannerService _plannerService;
    private readonly IWorkspaceAiProvisionerService _provisionerService;
    private readonly ApplicationDbContext _dbContext;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AiBuilderController> _logger;

    public AiBuilderController(
        IWorkspaceAiPlannerService plannerService,
        IWorkspaceAiProvisionerService provisionerService,
        ApplicationDbContext dbContext,
        IConfiguration configuration,
        ILogger<AiBuilderController> logger)
    {
        _plannerService = plannerService;
        _provisionerService = provisionerService;
        _dbContext = dbContext;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(Guid? sessionId, CancellationToken cancellationToken)
    {
        if (sessionId.HasValue)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId) || !await _dbContext.AiChatSessions
                .AnyAsync(session => session.Id == sessionId.Value && session.UserId == userId, cancellationToken))
                return NotFound();
        }

        return View();
    }

    [HttpGet]
    public async Task<IActionResult> GetSessions(CancellationToken cancellationToken)
    {
        try
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var sessions = await _dbContext.AiChatSessions.AsNoTracking()
                .Where(session => session.UserId == userId)
                .OrderByDescending(session => session.UpdatedAt)
                .Take(50)
                .Select(session => new { session.Id, session.Title, session.UpdatedAt })
                .ToListAsync(cancellationToken);
            return Ok(sessions);
        }
        catch (Exception ex)
        {
            return CreateInternalErrorResponse(ex, "Failed to load AI chat sessions.");
        }
    }

    [HttpGet]
    public async Task<IActionResult> GetSessionMessages(Guid sessionId, CancellationToken cancellationToken)
    {
        try
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var session = await _dbContext.AiChatSessions.AsNoTracking()
                .Where(item => item.Id == sessionId && item.UserId == userId)
                .Select(item => new
                {
                    item.Id,
                    item.Title,
                    Messages = item.Messages.OrderBy(message => message.CreatedAt).ThenBy(message => message.Id)
                        .Select(message => new
                        {
                            message.Role,
                            message.Content,
                            message.ExecutedActionsJson,
                            message.AttachmentsJson,
                            message.CreatedAt
                        }).ToList()
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (session is null)
                return NotFound();

            return Ok(new
            {
                session.Id,
                session.Title,
                Messages = session.Messages.Select(message => new
                {
                    message.Role,
                    message.Content,
                    ExecutedActions = DeserializeStringArray(message.ExecutedActionsJson),
                    Attachments = DeserializeStringArray(message.AttachmentsJson),
                    message.CreatedAt
                })
            });
        }
        catch (Exception ex)
        {
            return CreateInternalErrorResponse(ex, "Failed to load AI chat messages.");
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSession(Guid sessionId, CancellationToken cancellationToken)
    {
        try
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var session = await _dbContext.AiChatSessions
                .FirstOrDefaultAsync(item => item.Id == sessionId && item.UserId == userId, cancellationToken);
            if (session is null)
                return NotFound();

            var messages = await _dbContext.AiChatMessages
                .Where(message => message.SessionId == sessionId)
                .ToListAsync(cancellationToken);
            _dbContext.AiChatMessages.RemoveRange(messages);
            _dbContext.AiChatSessions.Remove(session);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            return CreateInternalErrorResponse(ex, "Failed to delete the AI chat session.");
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(100 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 100 * 1024 * 1024)]
    public async Task<IActionResult> SendMessage(
        [FromForm] Guid? sessionId,
        [FromForm] string? message,
        [FromForm] List<IFormFile>? attachments,
        CancellationToken cancellationToken)
    {
        try
        {
            attachments ??= new List<IFormFile>();
            if (string.IsNullOrWhiteSpace(_configuration["Gemini:ApiKey"]))
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = MissingGeminiApiKeyError });

            if (attachments.Count > 6)
                return BadRequest(new { error = "Attach no more than 6 files per message." });
            if (string.IsNullOrWhiteSpace(message) && attachments.Count == 0)
                return BadRequest(new { error = "Enter a message or attach a file." });
            if (attachments.Any(file => file.Length > 15 * 1024 * 1024))
                return BadRequest(new { error = "Each attachment must be 15 MB or smaller." });
            if (attachments.Any(file => file.Length == 0 || !IsAllowedAttachment(file)))
                return BadRequest(new { error = "Supported attachments are images, PDF, CSV, TXT, MD, JSON, or DOCX." });

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            AiChatSession session;
            if (sessionId.HasValue)
            {
                var existingSession = await _dbContext.AiChatSessions
                    .FirstOrDefaultAsync(item => item.Id == sessionId.Value && item.UserId == userId, cancellationToken);
                if (existingSession is null)
                    return NotFound();
                session = existingSession;
            }
            else
            {
                var title = string.IsNullOrWhiteSpace(message)
                    ? Path.GetFileName(attachments[0].FileName)
                    : message.Trim();
                session = new AiChatSession
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    Title = TrimTitle(title),
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _dbContext.AiChatSessions.Add(session);
            }

            var previousMessages = await _dbContext.AiChatMessages.AsNoTracking()
                .Where(item => item.SessionId == session.Id)
                .OrderBy(item => item.CreatedAt)
                .ThenBy(item => item.Id)
                .Select(item => new ChatMessageDto { Role = item.Role, Content = item.Content })
                .ToListAsync(cancellationToken);

            var uploadedFiles = new List<AiFileAttachmentDto>(attachments.Count);
            try
            {
                foreach (var file in attachments)
                    uploadedFiles.Add(await ReadAttachmentAsync(file, cancellationToken));
            }
            catch (Exception ex) when (ex is InvalidDataException or XmlException)
            {
                return BadRequest(new { error = $"The DOCX attachment could not be read: {ex.Message}" });
            }

            var fileNames = uploadedFiles.Select(file => file.FileName).ToList();
            _dbContext.AiChatMessages.Add(new AiChatMessage
            {
                Id = Guid.NewGuid(),
                SessionId = session.Id,
                Role = "user",
                Content = message?.Trim() ?? string.Empty,
                AttachmentsJson = JsonSerializer.Serialize(fileNames),
                CreatedAt = DateTime.UtcNow
            });
            session.UpdatedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            var workspaceContext = await LoadWorkspaceContextAsync(userId, cancellationToken);
            var result = await _plannerService.ContinueChatAsync(
                previousMessages,
                workspaceContext,
                message,
                uploadedFiles,
                cancellationToken);

            var executedActions = new List<string>();
            string? boardUrl = null;
            string? actionError = null;
            var assistantReply = RemoveRawIdentifiers(result.AssistantReply, workspaceContext);
            if (result.Succeeded && result.Blueprint is not null)
            {
                var provision = await _provisionerService.ProvisionAsync(result.Blueprint, userId, cancellationToken);
                var mutationCount = provision.CreatedTasksCount + provision.UpdatedTasksCount +
                    provision.AssignedMembersCount + provision.SentInvitationsCount + provision.CreatedColumnsCount;
                if (provision.Succeeded && mutationCount > 0 && provision.BoardId.HasValue && provision.ProjectId.HasValue)
                {
                    if (result.ActionType == WorkspaceAiActionType.CreateWorkspaceAndProject && provision.WorkspaceId.HasValue)
                        executedActions.Add($"Created workspace '{result.Blueprint.WorkspaceName}' and project '{result.Blueprint.ProjectName}'");
                    if (provision.CreatedColumnsCount > 0)
                        executedActions.Add($"Added {provision.CreatedColumnsCount} column(s)");
                    if (provision.CreatedTasksCount > 0)
                        executedActions.Add($"Added {provision.CreatedTasksCount} task(s) to '{result.Blueprint.ProjectName}'");
                    if (provision.UpdatedTasksCount > 0)
                        executedActions.Add($"Updated {provision.UpdatedTasksCount} task(s)");
                    if (provision.AssignedMembersCount > 0)
                        executedActions.Add($"Added {provision.AssignedMembersCount} member(s)");
                    if (provision.SentInvitationsCount > 0)
                        executedActions.Add($"Invited {provision.SentInvitationsCount} user(s)");
                    assistantReply = BuildVerifiedExecutionReply(result.Blueprint, provision);
                    boardUrl = Url.Action(
                        nameof(BoardController.Details),
                        "Board",
                        new { id = provision.BoardId.Value, projectId = provision.ProjectId.Value });
                    if (!string.IsNullOrWhiteSpace(boardUrl))
                        assistantReply = $"{assistantReply}\n\n[افتح اللوحة]({boardUrl})";
                }
                else
                {
                    actionError = provision.ErrorMessage ?? "لم يتم تنفيذ أي تغييرات على المشروع.";
                    assistantReply = actionError;
                }
            }
            else if (!result.Succeeded)
            {
                actionError = result.ErrorMessage ?? "The assistant could not process this request.";
                assistantReply = actionError;
            }

            if (result.Succeeded && result.Blueprint is null &&
                (assistantReply.Contains("جاري التنفيذ", StringComparison.OrdinalIgnoreCase) ||
                 assistantReply.Contains("Executing now", StringComparison.OrdinalIgnoreCase)))
            {
                assistantReply = "لم يبدأ تنفيذ أي تغيير بعد. أخبرني بالتعديلات التي تريد تطبيقها وسأنفذها مباشرة.";
            }

            _dbContext.AiChatMessages.Add(new AiChatMessage
            {
                Id = Guid.NewGuid(),
                SessionId = session.Id,
                Role = "assistant",
                Content = assistantReply,
                ExecutedActionsJson = JsonSerializer.Serialize(executedActions),
                CreatedAt = DateTime.UtcNow
            });
            session.UpdatedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            if (actionError is not null)
                return BadRequest(new { error = actionError, sessionId = session.Id, sessionTitle = session.Title, reply = assistantReply });

            return Ok(new
            {
                sessionId = session.Id,
                sessionTitle = session.Title,
                reply = assistantReply,
                executedActions,
                boardUrl
            });
        }
        catch (Exception ex)
        {
            return CreateInternalErrorResponse(ex, "Failed to process the AI Builder message.");
        }
    }

    private ObjectResult CreateInternalErrorResponse(Exception ex, string operation)
    {
        _logger.LogError(ex, "{Operation}", operation);
        return StatusCode(StatusCodes.Status500InternalServerError, new
        {
            error = ex.InnerException?.Message ?? ex.Message
        });
    }

    private static string RemoveRawIdentifiers(string reply, WorkspaceAiContextDto workspaceContext)
    {
        var taskTitlesById = workspaceContext.Workspaces
            .SelectMany(workspace => workspace.Teams)
            .SelectMany(team => team.Projects)
            .SelectMany(project => project.Boards)
            .SelectMany(board => board.Columns)
            .SelectMany(column => column.Tasks)
            .GroupBy(task => task.Id.ToString(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Title, StringComparer.OrdinalIgnoreCase);

        return RawGuidRegex.Replace(reply, match =>
            taskTitlesById.TryGetValue(match.Value, out var taskTitle) ? taskTitle : string.Empty);
    }

    private static string BuildVerifiedExecutionReply(
        WorkspaceBlueprint blueprint,
        AiProvisionResult provision)
    {
        var changes = new List<string>();
        if (provision.CreatedTasksCount > 0)
            changes.Add($"إضافة {provision.CreatedTasksCount} مهمة");
        if (provision.UpdatedTasksCount > 0)
            changes.Add($"تحديث {provision.UpdatedTasksCount} مهمة");
        if (provision.CreatedColumnsCount > 0)
            changes.Add($"إضافة {provision.CreatedColumnsCount} عمود");
        if (provision.AssignedMembersCount > 0)
            changes.Add($"إضافة {provision.AssignedMembersCount} عضو");
        if (provision.SentInvitationsCount > 0)
            changes.Add($"إرسال {provision.SentInvitationsCount} دعوة");

        var projectName = blueprint.ProjectName;
        var summary = blueprint.ExistingProjectId.HasValue
            ? $"تم تنفيذ التغييرات على مشروع «{projectName}»: {string.Join("، ", changes)}."
            : $"تم إنشاء مساحة العمل والمشروع «{projectName}» بنجاح: {string.Join("، ", changes)}.";
        return $"{summary} هل تريد إجراء أي تعديلات أخرى؟";
    }

    private async Task<WorkspaceAiContextDto> LoadWorkspaceContextAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var context = new WorkspaceAiContextDto();
        var userWorkspaces = await _dbContext.Workspaces.AsNoTracking()
            .Where(workspace => !workspace.IsArchived &&
                workspace.Members.Any(member => member.UserId == userId && member.IsActive))
            .Select(workspace => new
            {
                workspace.Id,
                workspace.Name,
                workspace.Description,
                Teams = workspace.Teams.Where(team => !team.IsArchived)
                    .Select(team => new { team.Id, team.Name, team.Description }).ToList()
            })
            .ToListAsync(cancellationToken);
        foreach (var workspace in userWorkspaces)
        {
            var item = new ExistingWorkspaceSummaryDto
            {
                WorkspaceId = workspace.Id,
                WorkspaceName = workspace.Name,
                Description = workspace.Description,
                Teams = workspace.Teams.Select(team => new ExistingTeamSummaryDto
                {
                    TeamId = team.Id,
                    TeamName = team.Name,
                    Description = team.Description
                }).ToList()
            };
            context.Workspaces.Add(item);
        }

        var projects = await _dbContext.Projects.AsNoTracking()
            .Where(project => !project.IsArchived && !project.Team.IsArchived && !project.Team.Workspace.IsArchived &&
                (project.Members.Any(member => member.UserId == userId && member.IsActive) ||
                 project.Team.Workspace.Members.Any(member => member.UserId == userId && member.IsActive)))
            .Include(project => project.Team).ThenInclude(team => team.Workspace)
                .ThenInclude(workspace => workspace.Members).ThenInclude(member => member.User)
            .Include(project => project.Team).ThenInclude(team => team.Members).ThenInclude(member => member.User)
            .Include(project => project.Members).ThenInclude(member => member.User)
            .Include(project => project.Boards.Where(board => !board.IsArchived))
                .ThenInclude(board => board.Columns)
                .ThenInclude(column => column.Tasks.Where(task => !task.IsArchived))
                .ThenInclude(task => task.Assignees).ThenInclude(assignee => assignee.User)
            .ToListAsync(cancellationToken);

        foreach (var project in projects)
        {
            var workspace = context.Workspaces.FirstOrDefault(item => item.WorkspaceId == project.Team.WorkspaceId);
            if (workspace is null)
            {
                workspace = new ExistingWorkspaceSummaryDto
                {
                    WorkspaceId = project.Team.WorkspaceId,
                    WorkspaceName = project.Team.Workspace.Name,
                    Description = project.Team.Workspace.Description
                };
                context.Workspaces.Add(workspace);
            }

            var team = workspace.Teams.FirstOrDefault(item => item.TeamId == project.TeamId);
            if (team is null)
            {
                team = new ExistingTeamSummaryDto
                {
                    TeamId = project.TeamId,
                    TeamName = project.Team.Name,
                    Description = project.Team.Description
                };
                workspace.Teams.Add(team);
            }

            var activeMembers = project.Members.Where(member => member.IsActive).Select(member => member.User)
                .Concat(project.Team.Members.Where(member => member.IsActive).Select(member => member.User))
                .Concat(project.Team.Workspace.Members.Where(member => member.IsActive).Select(member => member.User))
                .Where(user => !string.IsNullOrWhiteSpace(user.Email))
                .DistinctBy(user => user.Id)
                .Select(user => new ExistingMemberSummaryDto
                {
                    Name = $"{user.FirstName} {user.LastName}".Trim(),
                    Email = user.Email!
                })
                .ToList();

            var boards = project.Boards.Select(board => new ExistingBoardSummaryDto
            {
                BoardId = board.Id,
                BoardName = board.Name,
                Description = board.Description,
                Columns = board.Columns.OrderBy(column => column.Position).Select(column => new ExistingColumnSummaryDto
                {
                    ColumnId = column.Id,
                    ColumnName = column.Name,
                    Position = column.Position,
                    WipLimit = column.WipLimit,
                    IsCompleted = column.IsCompleted,
                    Tasks = column.Tasks.Select(task => new ExistingTaskSummaryDto
                    {
                        Id = task.Id,
                        Title = task.Title,
                        ColumnName = column.Name,
                        Description = task.Description,
                        Priority = task.Priority.ToString(),
                        StartDate = task.StartDate,
                        DueDate = task.DueDate,
                        EstimatedMinutes = task.EstimatedMinutes,
                        AssigneeEmails = task.Assignees.Select(assignee => assignee.User.Email)
                            .Where(email => email != null).Select(email => email!).ToList()
                    }).ToList()
                }).ToList()
            }).ToList();
            var defaultBoard = project.Boards.OrderByDescending(board => board.IsDefault)
                .ThenBy(board => board.CreatedAt).FirstOrDefault();
            team.Projects.Add(new ExistingProjectSummaryDto
            {
                ProjectId = project.Id,
                ProjectName = project.Name,
                Description = project.Description,
                WorkspaceName = project.Team.Workspace.Name,
                BoardId = defaultBoard?.Id,
                ColumnNames = defaultBoard?.Columns.OrderBy(column => column.Position)
                    .Select(column => column.Name).ToList() ?? new List<string>(),
                Boards = boards,
                Members = activeMembers
            });
        }

        return context;
    }

    private static async Task<AiFileAttachmentDto> ReadAttachmentAsync(
        IFormFile attachment,
        CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream();
        await attachment.CopyToAsync(stream, cancellationToken);
        var bytes = stream.ToArray();
        var fileName = Path.GetFileName(attachment.FileName);
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var mimeType = GetAllowedMimeType(attachment)!;
        string? extractedText = null;

        if (extension == ".docx")
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            var documentEntry = archive.GetEntry("word/document.xml")
                ?? throw new InvalidDataException("The DOCX attachment is missing its document content.");
            await using var documentStream = documentEntry.Open();
            using var xmlReader = XmlReader.Create(documentStream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 10_000_000
            });
            var document = await XDocument.LoadAsync(xmlReader, LoadOptions.None, cancellationToken);
            XNamespace word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            extractedText = string.Join(Environment.NewLine, document.Descendants(word + "p")
                .Select(paragraph => string.Concat(paragraph.Descendants(word + "t").Select(text => text.Value))));
        }
        else if (mimeType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) ||
                 mimeType.Equals("application/json", StringComparison.OrdinalIgnoreCase))
        {
            extractedText = System.Text.Encoding.UTF8.GetString(bytes);
        }

        if (extractedText is { Length: > 1_000_000 })
            extractedText = extractedText[..1_000_000] + "\n[Attachment text truncated.]";

        return new AiFileAttachmentDto
        {
            FileName = fileName,
            MimeType = mimeType,
            Bytes = bytes,
            ExtractedText = extractedText
        };
    }

    private static List<string> DeserializeStringArray(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? new List<string>()
            : JsonSerializer.Deserialize<List<string>>(value)
                ?? throw new InvalidOperationException("Stored AI chat metadata is not a JSON string array.");

    private static string TrimTitle(string title)
    {
        var normalized = string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= 200 ? normalized : normalized[..200];
    }

    private static string? GetAllowedMimeType(IFormFile attachment) =>
        Path.GetExtension(attachment.FileName).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".bmp" => "image/bmp",
            ".pdf" => "application/pdf",
            ".csv" => "text/csv",
            ".txt" => "text/plain",
            ".md" => "text/markdown",
            ".json" => "application/json",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => null
        };

    private static bool IsAllowedAttachment(IFormFile attachment) =>
        GetAllowedMimeType(attachment) is not null;
}
