using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Invitations.Models;

public sealed record InvitationListItem(
    Guid Id,
    InvitationResourceType ResourceType,
    Guid ResourceId,
    Guid WorkspaceId,
    string ResourceName,
    string WorkspaceName,
    string RoleName,
    string InviterName,
    InvitationStatus Status,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    bool IsPrivate = false)
{
    public bool IsPending => Status == InvitationStatus.Pending;

    public bool IsExpired =>
        Status == InvitationStatus.Pending && ExpiresAt <= DateTime.UtcNow;
}

public sealed record InvitationDetails(
    Guid Id,
    InvitationResourceType ResourceType,
    Guid ResourceId,
    Guid WorkspaceId,
    string ResourceName,
    string WorkspaceName,
    string RoleName,
    string InviterName,
    InvitationStatus Status,
    DateTime CreatedAt,
    DateTime ExpiresAt)
{
    public bool CanRespond =>
        Status == InvitationStatus.Pending && ExpiresAt > DateTime.UtcNow;
}

// Manager-facing row on a Workspace/Team/Project details page. It carries
// the invited email because managers need to cancel or resend invitations.
public sealed record ResourceInvitationItem(
    Guid Id,
    string InvitedEmail,
    string RoleName,
    string InviterName,
    InvitationStatus Status,
    DateTime CreatedAt,
    DateTime ExpiresAt)
{
    public bool IsExpired =>
        Status == InvitationStatus.Expired ||
        (Status == InvitationStatus.Pending && ExpiresAt <= DateTime.UtcNow);

    public bool IsPending => Status == InvitationStatus.Pending;
}

public sealed record InvitationOperationResult(
    bool Succeeded,
    string? Error = null,
    Guid? InvitationId = null,
    bool AlreadyPending = false)
{
    public static InvitationOperationResult Success(
        Guid? invitationId = null,
        bool alreadyPending = false)
        => new(true, null, invitationId, alreadyPending);

    public static InvitationOperationResult Failure(string error)
        => new(false, error);
}

public sealed record InvitationActionResult(
    bool Succeeded,
    string? Error = null,
    Guid? ResourceId = null,
    InvitationResourceType? ResourceType = null)
{
    public static InvitationActionResult Success(
        Guid resourceId,
        InvitationResourceType resourceType)
        => new(true, null, resourceId, resourceType);

    public static InvitationActionResult Failure(string error)
        => new(false, error);
}
