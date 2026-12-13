using TaskFlow.Data.Enums;
using TaskFlow.Services.Projects.Models;

namespace TaskFlow.Services.Projects;

public interface IProjectService
{
    Task<IReadOnlyList<ProjectListItem>> GetProjectsAsync(
        Guid teamId,
        Guid? expectedWorkspaceId,
        string userId);

    // Every project the user can open. When workspaceId is supplied the
    // result is limited to that workspace.
    Task<IReadOnlyList<MyProjectItem>> GetMyProjectsAsync(
        string userId,
        Guid? workspaceId = null);

    Task<ProjectDetails?> GetProjectAsync(
        Guid projectId,
        Guid? expectedTeamId,
        string userId);

    Task<ProjectCreationResult> CreateProjectAsync(
        Guid teamId,
        Guid? expectedWorkspaceId,
        string userId,
        string name,
        string? description,
        bool isPrivate = false);

    Task<IReadOnlyList<ProjectMemberItem>> GetProjectMembersAsync(
        Guid projectId,
        string userId);

    Task<ProjectMemberOperationResult> AddProjectMemberAsync(
        Guid projectId,
        string actorUserId,
        string email,
        ProjectRole role);

    Task<ProjectMemberOperationResult> UpdateProjectMemberRoleAsync(
        Guid projectId,
        Guid membershipId,
        string actorUserId,
        ProjectRole role);

    Task<ProjectMemberOperationResult> DeactivateProjectMemberAsync(
        Guid projectId,
        Guid membershipId,
        string actorUserId);
    Task<bool> CanManageProjectMembersAsync(
    Guid projectId,
    string userId);


    // True for a Workspace Owner/Admin or an active Project Manager of an
    // unarchived project (ProjectAccess.ManageableBy).
    Task<bool> CanManageProjectAsync(
        Guid projectId,
        string userId);

    // Name, description and dates. Dates are optional; when both are given
    // the end date cannot be before the start date.
    Task<ProjectMemberOperationResult> UpdateProjectAsync(
        Guid projectId,
        string actorUserId,
        string name,
        string? description,
        DateTime? startDate,
        DateTime? endDate,
        bool isPrivate = false);

    Task<ProjectMemberOperationResult> UpdateProjectStatusAsync(
        Guid projectId,
        string actorUserId,
        ProjectStatus status);

    // Archiving never deletes anything: boards, tasks and members stay as
    // they are and simply stop appearing in normal lists.
    Task<ProjectMemberOperationResult> ArchiveProjectAsync(
        Guid projectId,
        string actorUserId);

    Task<ProjectMemberOperationResult> UnarchiveProjectAsync(
        Guid projectId,
        string actorUserId);

    // Archived projects of one team that the user may restore.
    Task<IReadOnlyList<ArchivedProjectItem>> GetArchivedProjectsAsync(
        Guid teamId,
        string userId);

    // Archived projects across every team that the user may restore.
    // Used by the "Archived projects" page linked from My Projects.
    Task<IReadOnlyList<MyArchivedProjectItem>> GetMyArchivedProjectsAsync(
        string userId,
        Guid? workspaceId = null);
}

