using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Workspaces.Models;

// One row of the "Archived workspaces" page. ArchivedAt is the workspace's
// UpdatedAt: an archived workspace cannot be edited, so the last update is
// the moment it was archived. CanRestore is decided by the service.
public sealed record ArchivedWorkspaceItem(
    Guid Id,        
    string Name,
    string? Description,
    WorkspaceRole Role,
    DateTime? ArchivedAt,
    bool CanRestore);