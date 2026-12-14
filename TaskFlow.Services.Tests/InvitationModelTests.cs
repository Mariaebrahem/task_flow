using TaskFlow.Data.Enums;
using TaskFlow.Services.Invitations.Models;

namespace TaskFlow.Services.Tests;

public sealed class InvitationModelTests
{
    [Fact]
    public void PendingInvitationPastExpiryIsReportedExpired()
    {
        var item = ListItem(
            InvitationStatus.Pending,
            DateTime.UtcNow.AddMinutes(-1));

        Assert.True(item.IsPending);
        Assert.True(item.IsExpired);
    }

    [Fact]
    public void AcceptedInvitationIsNeverReportedExpired()
    {
        var item = ListItem(
            InvitationStatus.Accepted,
            DateTime.UtcNow.AddMinutes(-1));

        Assert.False(item.IsPending);
        Assert.False(item.IsExpired);
    }

    [Fact]
    public void OnlyPendingUnexpiredInvitationCanBeAnswered()
    {
        var future = Details(
            InvitationStatus.Pending,
            DateTime.UtcNow.AddDays(1));
        var past = Details(
            InvitationStatus.Pending,
            DateTime.UtcNow.AddMinutes(-1));
        var accepted = Details(
            InvitationStatus.Accepted,
            DateTime.UtcNow.AddDays(1));

        Assert.True(future.CanRespond);
        Assert.False(past.CanRespond);
        Assert.False(accepted.CanRespond);
    }

    [Fact]
    public void ResourceInvitationExpiredStatusIsNotResendableAsPending()
    {
        var item = new ResourceInvitationItem(
            Guid.NewGuid(),
            "candidate@example.test",
            "Member",
            "Owner",
            InvitationStatus.Expired,
            DateTime.UtcNow.AddDays(-3),
            DateTime.UtcNow.AddDays(-1));

        Assert.True(item.IsExpired);
        Assert.False(item.IsPending);
    }

    [Fact]
    public void StorageValuesForExistingStatusesStayStable()
    {
        // Values 1-4 predate this workflow; appending must never renumber
        // already persisted rows.
        Assert.Equal(1, (int)InvitationStatus.Pending);
        Assert.Equal(2, (int)InvitationStatus.Accepted);
        Assert.Equal(3, (int)InvitationStatus.Revoked);
        Assert.Equal(4, (int)InvitationStatus.Expired);
        Assert.Equal(5, (int)InvitationStatus.Declined);
        Assert.Equal(6, (int)InvitationStatus.Cancelled);
    }

    private static InvitationListItem ListItem(
        InvitationStatus status,
        DateTime expiresAt)
    {
        return new InvitationListItem(
            Guid.NewGuid(),
            InvitationResourceType.Workspace,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Atlas",
            "Atlas",
            "Member",
            "Owner",
            status,
            DateTime.UtcNow.AddDays(-1),
            expiresAt,
            false);
    }

    private static InvitationDetails Details(
        InvitationStatus status,
        DateTime expiresAt)
    {
        return new InvitationDetails(
            Guid.NewGuid(),
            InvitationResourceType.Team,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Platform",
            "Atlas",
            "Member",
            "Owner",
            status,
            DateTime.UtcNow.AddDays(-1),
            expiresAt);
    }
}
