using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Projects.Models;

// One row of the cross-team "Archived projects" page reached from
// My Projects. ArchivedAt is the project's UpdatedAt, for the same reason
// as ArchivedProjectItem: an archived project cannot be edited, so its last
// update is the moment it was archived.
public sealed record MyArchivedProjectItem(
    Guid Id,
    Guid TeamId,
    Guid WorkspaceId,
    string Name,
    string? Description,
    ProjectStatus Status,
    DateTime? ArchivedAt,
    string TeamName,
    string WorkspaceName);
