using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Dashboard.Models;

// The per-project report page. All counts exclude archived tasks and
// archived boards.
public sealed class ProjectReport
{
    public Guid ProjectId { get; init; }

    public string ProjectName { get; init; } = string.Empty;

    public string TeamName { get; init; } = string.Empty;

    public string WorkspaceName { get; init; } = string.Empty;

    public ProjectStatus Status { get; init; }

    public int TotalTasks { get; init; }

    public int CompletedTasks { get; init; }

    public int OverdueTasks { get; init; }

    public int OpenTasks => TotalTasks - CompletedTasks;

    public int CompletionPercent =>
        TotalTasks <= 0
            ? 0
            : (int)Math.Round(CompletedTasks * 100d / TotalTasks);

    public IReadOnlyList<ProjectColumnBreakdown> Columns { get; init; }
        = Array.Empty<ProjectColumnBreakdown>();

    public IReadOnlyList<ProjectPriorityBreakdown> Priorities { get; init; }
        = Array.Empty<ProjectPriorityBreakdown>();

    public IReadOnlyList<ProjectMemberWorkload> Members { get; init; }
        = Array.Empty<ProjectMemberWorkload>();
}

public sealed record ProjectColumnBreakdown(
    string BoardName,
    string ColumnName,
    bool IsCompleted,
    int TaskCount);

public sealed record ProjectPriorityBreakdown(
    TaskPriority Priority,
    int TaskCount);

public sealed record ProjectMemberWorkload(
    string DisplayName,
    int OpenTasks,
    int CompletedTasks);