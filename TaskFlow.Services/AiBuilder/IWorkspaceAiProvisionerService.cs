using TaskFlow.Services.AiBuilder.Models;

namespace TaskFlow.Services.AiBuilder;

public interface IWorkspaceAiProvisionerService
{
    Task<AiProvisionResult> ProvisionAsync(
        WorkspaceBlueprint blueprint,
        string creatorUserId,
        CancellationToken cancellationToken = default);
}

public sealed class AiProvisionResult
{
    public bool Succeeded { get; init; }
    public Guid? WorkspaceId { get; init; }
    public Guid? ProjectId { get; init; }
    public Guid? BoardId { get; init; }
    public int CreatedTasksCount { get; init; }
    public int UpdatedTasksCount { get; init; }
    public int CreatedColumnsCount { get; init; }
    public int AssignedMembersCount { get; init; }
    public int SentInvitationsCount { get; init; }
    public string? ErrorMessage { get; init; }

    public static AiProvisionResult Success(
        Guid workspaceId,
        Guid projectId,
        Guid boardId,
        int createdTasks,
        int assignedMembers,
        int sentInvitations,
        int updatedTasks = 0,
        int createdColumns = 0) => new()
        {
            Succeeded = true,
            WorkspaceId = workspaceId,
            ProjectId = projectId,
            BoardId = boardId,
            CreatedTasksCount = createdTasks,
            UpdatedTasksCount = updatedTasks,
            CreatedColumnsCount = createdColumns,
            AssignedMembersCount = assignedMembers,
            SentInvitationsCount = sentInvitations
        };

    public static AiProvisionResult Failure(string error) =>
        new() { Succeeded = false, ErrorMessage = error };
}