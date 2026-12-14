namespace TaskFlow.Services.Invitations;

// RelatedEntityType used by invitation notifications. It lets the
// notification feed scope an invitation row to the invited account without
// exposing a private Team or Project to anyone else.
public static class InvitationEntityTypes
{
    public const string Invitation = "Invitation";
}

public static class InvitationDefaults
{
    public const int ExpiryDays = 7;
}
