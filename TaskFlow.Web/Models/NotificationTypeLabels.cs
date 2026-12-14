using TaskFlow.Data.Enums;

namespace TaskFlow.Web.Models;

// Friendly labels for the notification badge. Keeps enum names such as
// "TaskDueSoon" out of the UI.
public static class NotificationTypeLabels
{
    public static string For(NotificationType type)
    {
        return type switch
        {
            NotificationType.Assignment => "Assignment",
            NotificationType.Mention => "Mention",
            NotificationType.Comment => "Comment",
            NotificationType.DueDate => "Due date",
            NotificationType.WorkspaceInvitation => "Workspace invitation",
            NotificationType.TaskUpdate => "Task update",
            NotificationType.TaskStatus => "Status",
            NotificationType.TaskCompleted => "Completed",
            NotificationType.TaskReopened => "Reopened",
            NotificationType.TaskArchived => "Task archived",
            NotificationType.TaskRestored => "Task restored",
            NotificationType.TaskDueSoon => "Due soon",
            NotificationType.TaskOverdue => "Overdue",
            NotificationType.ProjectMembership => "Project membership",
            NotificationType.ProjectUpdate => "Project update",
            NotificationType.ProjectStatus => "Project status",
            NotificationType.ProjectArchived => "Project archived",
            NotificationType.ProjectRestored => "Project restored",
            NotificationType.ProjectDueSoon => "Deadline soon",
            NotificationType.ProjectOverdue => "Overdue",
            NotificationType.WorkspaceMembership => "Workspace membership",
            NotificationType.WorkspaceUpdate => "Workspace update",
            NotificationType.WorkspaceArchived => "Workspace archived",
            NotificationType.WorkspaceRestored => "Workspace restored",
            NotificationType.TeamMembership => "Team membership",
            NotificationType.TeamUpdate => "Team update",
            NotificationType.TeamArchived => "Team archived",
            NotificationType.TeamRestored => "Team restored",
            NotificationType.RoleChange => "Role changed",
            NotificationType.CommentReply => "Reply",
            NotificationType.TaskUnassigned => "Unassigned",
            NotificationType.TeamInvitation => "Team invitation",
            NotificationType.ProjectInvitation => "Project invitation",
            NotificationType.InvitationAccepted => "Invitation accepted",
            NotificationType.InvitationDeclined => "Invitation declined",
            _ => "Notification"
        };
    }
}
