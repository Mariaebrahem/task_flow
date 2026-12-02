namespace TaskFlow.Services.Teams.Models;

// One row of the "Archived teams" page. ArchivedAt is the team's UpdatedAt:
// an archived team cannot be edited, so the last update is the archive time.
public sealed record ArchivedTeamItem(
    Guid Id,
    Guid WorkspaceId,
    string Name,
    string? Description,
    DateTime? ArchivedAt);