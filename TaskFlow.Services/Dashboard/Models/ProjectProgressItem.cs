using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Dashboard.Models;

// One row of "Project progress" on the dashboard.
public sealed class ProjectProgressItem
{
    public Guid ProjectId { get; init; }

    public string ProjectName { get; init; } = string.Empty;

    public string TeamName { get; init; } = string.Empty;

    public ProjectStatus Status { get; init; }

    public int TotalTasks { get; init; }

    public int CompletedTasks { get; init; }

    public int OverdueTasks { get; init; }

    public int CompletionPercent =>
        TotalTasks <= 0
            ? 0
            : (int)Math.Round(CompletedTasks * 100d / TotalTasks);
}