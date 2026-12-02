using TaskFlow.Services.Workspaces.Models;

namespace TaskFlow.Web.Models;

public sealed class ArchivedWorkspaceListViewModel
{
    public IReadOnlyList<ArchivedWorkspaceItem> Workspaces { get; init; }
        = Array.Empty<ArchivedWorkspaceItem>();
}