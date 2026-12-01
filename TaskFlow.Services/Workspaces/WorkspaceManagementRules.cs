using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Workspaces;

/// <summary>
/// Who may edit, archive and restore a workspace itself (as opposed to its
/// members, which WorkspaceMemberRules covers).
///
///   Edit name / description    Owner, Admin
///   Archive                    Owner
///   Unarchive (restore)        Owner
/// </summary>
public static class WorkspaceManagementRules
{
    public static bool CanEdit(WorkspaceRole role)
        => role is WorkspaceRole.Owner or WorkspaceRole.Admin;

    public static bool CanArchive(WorkspaceRole role)
        => role == WorkspaceRole.Owner;

    public static bool CanUnarchive(WorkspaceRole role)
        => role == WorkspaceRole.Owner;
}