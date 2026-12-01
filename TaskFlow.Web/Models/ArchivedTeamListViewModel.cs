using TaskFlow.Services.Teams.Models;

namespace TaskFlow.Web.Models;

public sealed class ArchivedTeamListViewModel
{
    public Guid WorkspaceId { get; init; }

    public string WorkspaceName { get; init; } = string.Empty;

    public IReadOnlyList<ArchivedTeamItem> Teams { get; init; }
        = Array.Empty<ArchivedTeamItem>();
}