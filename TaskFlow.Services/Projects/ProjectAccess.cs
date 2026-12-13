using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Projects;

/// <summary>
/// The single definition of who may read, contribute to and manage a project.
/// Every rule also requires the project, its team and its workspace to be
/// unarchived.
///
///   ReadableBy    any active workspace member for standard content,
///                 Workspace Owner/Admin for everything, or an active member
///                 of the project (or of its team when the team is private)
///   WritableBy    Workspace Owner/Admin, or an active project Manager/Member.
///                 A Workspace Viewer is always read-only.
///   ManageableBy  Workspace Owner/Admin, or an active project Manager.
///                 A Workspace Viewer is always read-only.
///
/// Private projects are never visible to ordinary workspace members; private
/// teams hide their projects unless the user is explicitly on the team or the
/// project. Each level includes the one below it, so a Viewer can read but
/// not write.
///
/// The rules are written out inline because EF Core has to translate them to
/// SQL; helper method calls inside a query would not translate.
/// </summary>
internal static class ProjectAccess
{
    public static IQueryable<Project> ReadableBy(
        this IQueryable<Project> projects,
        string userId)
    {
        return Active(projects).Where(project =>
            project.Team.Workspace.Members.Any(member =>
                member.UserId == userId &&
                member.IsActive &&
                (member.Role == WorkspaceRole.Owner ||
                 member.Role == WorkspaceRole.Admin)) ||
            (project.Team.Workspace.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive) &&
             project.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive)) ||
            (!project.IsPrivate &&
             project.Team.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive) &&
             project.Team.Workspace.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive)) ||
            (!project.IsPrivate &&
             !project.Team.IsPrivate &&
             project.Team.Workspace.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive)));
    }

    public static IQueryable<Project> WritableBy(
        this IQueryable<Project> projects,
        string userId)
    {
        return Active(projects).Where(project =>
            project.Team.Workspace.Members.Any(member =>
                member.UserId == userId &&
                member.IsActive &&
                (member.Role == WorkspaceRole.Owner ||
                 member.Role == WorkspaceRole.Admin)) ||
            (!project.Team.Workspace.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive &&
                 member.Role == WorkspaceRole.Viewer) &&
             project.Team.Workspace.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive) &&
             project.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive &&
                 (member.Role == ProjectRole.Manager ||
                  member.Role == ProjectRole.Member))));
    }

    public static IQueryable<Project> ManageableBy(
        this IQueryable<Project> projects,
        string userId)
    {
        return Active(projects).Where(project =>
            project.Team.Workspace.Members.Any(member =>
                member.UserId == userId &&
                member.IsActive &&
                (member.Role == WorkspaceRole.Owner ||
                 member.Role == WorkspaceRole.Admin)) ||
            (!project.Team.Workspace.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive &&
                 member.Role == WorkspaceRole.Viewer) &&
             project.Team.Workspace.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive) &&
             project.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive &&
                 member.Role == ProjectRole.Manager)));
    }

    private static IQueryable<Project> Active(IQueryable<Project> projects)
    {
        return projects.Where(project =>
            !project.IsArchived &&
            !project.Team.IsArchived &&
            !project.Team.Workspace.IsArchived);
    }
}
