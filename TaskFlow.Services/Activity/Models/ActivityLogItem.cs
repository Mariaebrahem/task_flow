using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Activity.Models;

// One line of an activity feed. ActorName is "System" when the user that
// did it no longer exists.
public sealed record ActivityLogItem(
    Guid Id,
    string ActorName,
    ActivityActionType ActionType,
    string EntityType,
    Guid EntityId,
    string? Description,
    DateTime CreatedAt);