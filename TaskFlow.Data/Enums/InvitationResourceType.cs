namespace TaskFlow.Data.Enums;

// A single invitation entity serves Workspace, Team and Project invitations
// so there is only one pending/accept/decline pipeline in the application.
public enum InvitationResourceType
{
    Workspace = 1,
    Team = 2,
    Project = 3
}
