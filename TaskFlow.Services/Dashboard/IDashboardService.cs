using TaskFlow.Services.Dashboard.Models;

namespace TaskFlow.Services.Dashboard;

public interface IDashboardService
{
    // Counts for the signed-in user. Unknown or empty users get all zeros.
    Task<DashboardSummary> GetSummaryAsync(string userId);

    // Open tasks assigned to the user, ordered by due date then priority.
    Task<IReadOnlyList<MyTaskItem>> GetMyTasksAsync(
        string userId,
        int take = 20);

    // Progress for every project the user can read, ordered by name.
    Task<IReadOnlyList<ProjectProgressItem>> GetProjectProgressAsync(
        string userId,
        int take = 12);

    // Null when the project is missing, archived, or not readable by the
    // user, so the controller can answer 404 without leaking existence.
    Task<ProjectReport?> GetProjectReportAsync(
        Guid projectId,
        string userId);
}