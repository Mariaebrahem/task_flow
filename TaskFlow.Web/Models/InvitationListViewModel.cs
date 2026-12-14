using TaskFlow.Services.Invitations.Models;

namespace TaskFlow.Web.Models;

public sealed class InvitationListViewModel
{
    public IReadOnlyList<InvitationListItem> Invitations { get; init; }
        = Array.Empty<InvitationListItem>();

    public IReadOnlyList<InvitationListItem> Pending { get; init; }
        = Array.Empty<InvitationListItem>();

    public IReadOnlyList<InvitationListItem> History { get; init; }
        = Array.Empty<InvitationListItem>();
}
