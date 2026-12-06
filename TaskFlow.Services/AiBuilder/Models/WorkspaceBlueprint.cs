using System.Text.Json.Serialization;
using TaskFlow.Data.Enums;

namespace TaskFlow.Services.AiBuilder.Models;

public enum WorkspaceAiActionType
{
    None,
    CreateWorkspaceAndProject,
    AddToExistingProject,
    UpdateOrMoveTasks
}

public sealed class WorkspaceBlueprint
{
    public Guid? ExistingProjectId { get; set; }
    public Guid? ExistingBoardId { get; set; }
    public string WorkspaceName { get; set; } = string.Empty;
    public string? WorkspaceDescription { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string? ProjectDescription { get; set; }
    public string BoardName { get; set; } = "Main Board";

    public List<BlueprintMember> Members { get; set; } = new();
    public List<BlueprintColumn> Columns { get; set; } = new();
    public List<BlueprintTask> Tasks { get; set; } = new();
    public List<BlueprintTaskUpdate> TaskUpdates { get; set; } = new();
}

public sealed class WorkspaceAiContextDto
{
    public List<ExistingWorkspaceSummaryDto> Workspaces { get; set; } = new();
}

public sealed class ExistingWorkspaceSummaryDto
{
    public Guid WorkspaceId { get; set; }
    public string WorkspaceName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<ExistingTeamSummaryDto> Teams { get; set; } = new();
}

public sealed class ExistingTeamSummaryDto
{
    public Guid TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<ExistingProjectSummaryDto> Projects { get; set; } = new();
}

public sealed class ExistingProjectSummaryDto
{
    public Guid ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string WorkspaceName { get; set; } = string.Empty;
    public Guid? BoardId { get; set; }
    public List<string> ColumnNames { get; set; } = new();
    public List<ExistingBoardSummaryDto> Boards { get; set; } = new();
    public List<ExistingMemberSummaryDto> Members { get; set; } = new();
}

public sealed class ExistingBoardSummaryDto
{
    public Guid BoardId { get; set; }
    public string BoardName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<ExistingColumnSummaryDto> Columns { get; set; } = new();
}

public sealed class ExistingColumnSummaryDto
{
    public Guid ColumnId { get; set; }
    public string ColumnName { get; set; } = string.Empty;
    public int Position { get; set; }
    public int? WipLimit { get; set; }
    public bool IsCompleted { get; set; }
    public List<ExistingTaskSummaryDto> Tasks { get; set; } = new();
}

public sealed class ExistingTaskSummaryDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ColumnName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Priority { get; set; } = string.Empty;
    public DateTime? StartDate { get; set; }
    public DateTime? DueDate { get; set; }
    public int? EstimatedMinutes { get; set; }
    public List<string> AssigneeEmails { get; set; } = new();
}

public sealed class ExistingMemberSummaryDto
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}

public sealed class BlueprintMember
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = "Member";
}

public sealed class BlueprintColumn
{
    public string Name { get; set; } = string.Empty;
    public int Position { get; set; }
    public int? WipLimit { get; set; }
    public bool IsCompleted { get; set; }
}

public sealed class BlueprintTask
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string ColumnName { get; set; } = "To Do";
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public DateTime? StartDate { get; set; }
    public DateTime? DueDate { get; set; }
    public int? EstimatedMinutes { get; set; }
    public List<string> AssigneeEmails { get; set; } = new();
}

public sealed class BlueprintTaskUpdate
{
    [JsonPropertyName("taskId")]
    public string? TaskId { get; set; }
    [JsonPropertyName("taskTitle")]
    public string? TaskTitle { get; set; }
    public string? Description { get; set; }
    public List<string>? ChecklistItems { get; set; }
    public TaskPriority? Priority { get; set; }
    public DateTime? DueDate { get; set; }
    public string? ColumnName { get; set; }
    public List<string> AssigneeEmails { get; set; } = new();
}

public sealed class ChatMessageDto
{
    public string Role { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
}

public sealed class AiFileAttachmentDto
{
    public string FileName { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public byte[] Bytes { get; set; } = Array.Empty<byte>();
    public string? ExtractedText { get; set; }
}

public sealed class AiChatTurnResponse
{
    public string AssistantReply { get; set; } = string.Empty;
    public bool IsReadyToBuild { get; set; }
    public WorkspaceAiActionType ActionType { get; set; }
    public WorkspaceBlueprint? Blueprint { get; set; }
}

public sealed class AiPlanGenerationResult
{
    public string AssistantReply { get; init; } = string.Empty;
    public bool IsReadyToBuild { get; init; }
    public WorkspaceAiActionType ActionType { get; init; }
    public WorkspaceBlueprint? Blueprint { get; init; }
    public bool Succeeded { get; init; }
    public string? ErrorMessage { get; init; }

    public static AiPlanGenerationResult Success(AiChatTurnResponse response) => new()
    {
        Succeeded = true,
        AssistantReply = response.AssistantReply,
        IsReadyToBuild = response.IsReadyToBuild,
        ActionType = response.ActionType,
        Blueprint = response.Blueprint
    };

    public static AiPlanGenerationResult Failure(string error) =>
        new() { Succeeded = false, AssistantReply = error, ErrorMessage = error };
}
