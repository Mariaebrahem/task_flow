using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Teams.Models;

// What the current user may do to one team. Computed by the service from
// TeamManagementRules and TeamMemberRules so the UI never has to know the
// rules itself.
public sealed record TeamManagementAccess(
    bool CanEdit,
    bool CanArchive,
    bool CanManageMembers,
    IReadOnlyList<TeamRole> AssignableRoles);
