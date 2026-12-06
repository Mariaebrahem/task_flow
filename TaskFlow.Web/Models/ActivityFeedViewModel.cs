using TaskFlow.Services.Activity.Models;

namespace TaskFlow.Web.Models;

public sealed class ActivityFeedViewModel
{
    public string Title { get; init; } = string.Empty;

    public Guid? WorkspaceId { get; init; }

    public Guid? ProjectId { get; init; }

    public IReadOnlyList<ActivityLogItem> Items { get; init; }
        = Array.Empty<ActivityLogItem>();
}