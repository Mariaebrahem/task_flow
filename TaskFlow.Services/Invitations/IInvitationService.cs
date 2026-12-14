using TaskFlow.Data.Enums;
using TaskFlow.Services.Invitations.Models;

namespace TaskFlow.Services.Invitations;

// One invitation pipeline for Workspace, Team and Project membership.
// Sending an invitation never creates an active membership; acceptance is
// always performed for the signed-in invited user and creates/reactivates
// the matching membership entity at that point.
public interface IInvitationService
{
    Task<InvitationOperationResult> InviteToWorkspaceAsync(
        Guid workspaceId,
        string actorUserId,
        string email,
        WorkspaceRole role);

    Task<InvitationOperationResult> InviteToTeamAsync(
        Guid teamId,
        string actorUserId,
        string email,
        TeamRole role);

    Task<InvitationOperationResult> InviteToProjectAsync(
        Guid projectId,
        string actorUserId,
        string email,
        ProjectRole role);

    // Only invitations addressed to the signed-in user (matched by the
    // stored InvitedUserId, or the legacy normalized email) are returned.
    Task<IReadOnlyList<InvitationListItem>> GetInvitationsAsync(
        string userId,
        bool pendingOnly = false);

    Task<InvitationDetails?> GetInvitationAsync(Guid invitationId, string userId);

    // Manager-facing pending/expired invitations for one resource. Returns
    // an empty list when the actor cannot manage that resource, so callers
    // never reveal invitations to unauthorized users.
    Task<IReadOnlyList<ResourceInvitationItem>> GetResourceInvitationsAsync(
        InvitationResourceType resourceType,
        Guid resourceId,
        string actorUserId);

    Task<InvitationActionResult> AcceptAsync(Guid invitationId, string userId);

    Task<InvitationActionResult> DeclineAsync(Guid invitationId, string userId);

    // Resource managers may cancel or resend a pending invitation.
    Task<InvitationOperationResult> CancelAsync(Guid invitationId, string actorUserId);

    Task<InvitationOperationResult> ResendAsync(Guid invitationId, string actorUserId);

    // Marks overdue pending invitations as Expired. Safe to call before
    // listing or accepting; it never touches accepted/declined rows.
    Task<int> ExpireOverdueAsync(string? userId = null);
}
