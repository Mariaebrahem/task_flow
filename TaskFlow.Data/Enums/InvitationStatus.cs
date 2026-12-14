namespace TaskFlow.Data.Enums;

public enum InvitationStatus
{
    // Values 1-4 already exist in databases created before the unified
    // invitation workflow. Never renumber them; terminal states append.
    Pending = 1,
    Accepted = 2,
    Revoked = 3,
    Expired = 4,
    Declined = 5,
    Cancelled = 6
}
