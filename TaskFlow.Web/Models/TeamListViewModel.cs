using TaskFlow.Services.Teams.Models;

namespace TaskFlow.Web.Models;

public sealed class TeamListViewModel
{
    public Guid WorkspaceId { get; init; }

    public string WorkspaceName { get; init; } = string.Empty;

    // Only Workspace Owners and Admins see archived teams.
    public bool CanViewArchived { get; init; }

    public IReadOnlyList<TeamListItem> Teams { get; init; }
        = Array.Empty<TeamListItem>();
}
