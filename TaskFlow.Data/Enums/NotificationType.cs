namespace TaskFlow.Data.Enums;

public enum NotificationType
{
    // Values 1-5 are already stored in existing databases. Never renumber
    // them; new events append at the end.
    Assignment = 1,
    Mention = 2,
    Comment = 3,
    DueDate = 4,
    WorkspaceInvitation = 5,

    // Task lifecycle
    TaskUpdate = 6,
    TaskStatus = 7,
    TaskCompleted = 8,
    TaskReopened = 9,
    TaskArchived = 10,
    TaskRestored = 11,
    TaskDueSoon = 12,
    TaskOverdue = 13,

    // Project lifecycle
    ProjectMembership = 14,
    ProjectUpdate = 15,
    ProjectStatus = 16,
    ProjectArchived = 17,
    ProjectRestored = 18,
    ProjectDueSoon = 19,
    ProjectOverdue = 20,

    // Workspace lifecycle
    WorkspaceMembership = 21,
    WorkspaceUpdate = 22,
    WorkspaceArchived = 23,
    WorkspaceRestored = 24,

    // Team lifecycle
    TeamMembership = 25,
    TeamUpdate = 26,
    TeamArchived = 27,
    TeamRestored = 28,

    // Collaboration
    RoleChange = 29,
    CommentReply = 30,

    // Assignment lifecycle
    TaskUnassigned = 31,

    // Unified invitation workflow. Appended so existing stored values stay
    // stable.
    TeamInvitation = 32,
    ProjectInvitation = 33,
    InvitationAccepted = 34,
    InvitationDeclined = 35
}
