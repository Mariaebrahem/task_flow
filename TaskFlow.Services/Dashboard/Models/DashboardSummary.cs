namespace TaskFlow.Services.Dashboard.Models;

// The number cards at the top of the dashboard.
public sealed record DashboardSummary(
    int ActiveProjects,
    int OpenTasks,
    int OverdueTasks,
    int DueTodayTasks,
    int DueThisWeekTasks,
    int CompletedTasks,
    int UnreadNotifications);