using TaskFlow.Services.Teams.Models;
using TaskFlow.Services.Workspaces.Models;

namespace TaskFlow.Web.Models;

public sealed class WorkspaceListViewModel
{
    public IReadOnlyList<WorkspaceListItem> Workspaces { get; init; }
        = Array.Empty<WorkspaceListItem>();

    // Active teams per workspace, loaded when browsing teams by workspace.
    public IReadOnlyDictionary<Guid, IReadOnlyList<TeamListItem>> TeamsByWorkspace { get; init; }
        = new Dictionary<Guid, IReadOnlyList<TeamListItem>>();
}
