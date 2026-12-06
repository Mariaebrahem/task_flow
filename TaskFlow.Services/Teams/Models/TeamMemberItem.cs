using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Teams.Models;

// One person on a team, as shown on the team details page.
public sealed record TeamMemberItem(
    Guid Id,
    string UserId,
    string DisplayName,
    string Email,
    TeamRole Role,
    bool IsActive,
    DateTime JoinedAt,
    bool IsCurrentUser,
    bool CanManage);
