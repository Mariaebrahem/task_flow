using TaskFlow.Services.Dashboard.Models;

namespace TaskFlow.Web.Models;

public sealed class DashboardViewModel
{
    public DashboardSummary Summary { get; init; }
        = new(0, 0, 0, 0, 0, 0, 0);

    public IReadOnlyList<MyTaskItem> MyTasks { get; init; }
        = Array.Empty<MyTaskItem>();

    public IReadOnlyList<ProjectProgressItem> Projects { get; init; }
        = Array.Empty<ProjectProgressItem>();
}