namespace TaskFlow.Services.Tasks.Assignments.Models;

// Everything the board page needs to render and save inline assignment:
// the eligible members, whether the current user may change assignments,
// and the assigned user ids per task.
public sealed class BoardAssignmentOptions
{
    public Guid BoardId { get; init; }

    public Guid ProjectId { get; init; }

    public bool CanManageAssignments { get; init; }

    public IReadOnlyList<TaskAssignmentMember> Members { get; init; }
        = Array.Empty<TaskAssignmentMember>();

    public IReadOnlyDictionary<Guid, IReadOnlyList<string>> AssigneeIdsByTask { get; init; }
        = new Dictionary<Guid, IReadOnlyList<string>>();
}
