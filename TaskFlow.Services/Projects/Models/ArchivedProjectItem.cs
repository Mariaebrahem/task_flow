using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Projects.Models;

// One row of the "Archived projects" page. ArchivedAt is the project's
// UpdatedAt: an archived project cannot be edited, so the last update is
// the moment it was archived.
public sealed record ArchivedProjectItem(
    Guid Id,
    Guid TeamId,
    Guid WorkspaceId,
    string Name,
    string? Description,
    ProjectStatus Status,
    DateTime? ArchivedAt);