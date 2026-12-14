using System.Security.Cryptography;
using System.Text;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Data.Seed;

public sealed partial class TaskFlowDemoDataSeeder
{
    // ------------------------------------------------------------------
    // Invitations, notifications, activity, webhooks and personal data
    // ------------------------------------------------------------------

    private void SeedEngagement(SeedContext context)
    {
        // Invitations ---------------------------------------------------
        var novaInvitation = AddInvitation(
            context.Nova,
            InvitationResourceType.Workspace,
            context.Nova.Id,
            context.Viewer,
            context.Owner,
            WorkspaceRole.Member,
            teamRole: null,
            projectRole: null,
            InvitationStatus.Pending,
            createdDaysAgo: 2,
            expiresInDays: 14,
            acceptedDaysAgo: null,
            declinedDaysAgo: null,
            cancelledDaysAgo: null,
            key: "nova.viewer.pending");

        AddInvitation(
            context.Nova,
            InvitationResourceType.Workspace,
            context.Nova.Id,
            context.Admin,
            context.Owner,
            WorkspaceRole.Admin,
            teamRole: null,
            projectRole: null,
            InvitationStatus.Accepted,
            createdDaysAgo: 41,
            expiresInDays: 19,
            acceptedDaysAgo: 40,
            declinedDaysAgo: null,
            cancelledDaysAgo: null,
            key: "nova.admin.accepted");

        AddInvitation(
            context.Atlas,
            InvitationResourceType.Team,
            context.Security.Id,
            context.Viewer,
            context.Owner,
            WorkspaceRole.Member,
            teamRole: TeamRole.Viewer,
            projectRole: null,
            InvitationStatus.Pending,
            createdDaysAgo: 3,
            expiresInDays: 7,
            acceptedDaysAgo: null,
            declinedDaysAgo: null,
            cancelledDaysAgo: null,
            key: "security.viewer.pending");

        AddInvitation(
            context.Atlas,
            InvitationResourceType.Project,
            context.Mobile.Id,
            context.Member,
            context.Admin,
            WorkspaceRole.Member,
            teamRole: null,
            projectRole: ProjectRole.Viewer,
            InvitationStatus.Pending,
            createdDaysAgo: 4,
            expiresInDays: 10,
            acceptedDaysAgo: null,
            declinedDaysAgo: null,
            cancelledDaysAgo: null,
            key: "mobile.member.pending");

        AddInvitation(
            context.Atlas,
            InvitationResourceType.Project,
            context.AccessReview.Id,
            context.Viewer,
            context.Owner,
            WorkspaceRole.Member,
            teamRole: null,
            projectRole: ProjectRole.Viewer,
            InvitationStatus.Declined,
            createdDaysAgo: 12,
            expiresInDays: 5,
            acceptedDaysAgo: null,
            declinedDaysAgo: 10,
            cancelledDaysAgo: null,
            key: "access.viewer.declined");

        AddInvitation(
            context.Atlas,
            InvitationResourceType.Team,
            context.Security.Id,
            context.Member,
            context.Owner,
            WorkspaceRole.Member,
            teamRole: TeamRole.Member,
            projectRole: null,
            InvitationStatus.Cancelled,
            createdDaysAgo: 8,
            expiresInDays: 6,
            acceptedDaysAgo: null,
            declinedDaysAgo: null,
            cancelledDaysAgo: 6,
            key: "security.member.cancelled");

        AddInvitation(
            context.Atlas,
            InvitationResourceType.Project,
            context.Mobile.Id,
            context.Viewer,
            context.Owner,
            WorkspaceRole.Member,
            teamRole: null,
            projectRole: ProjectRole.Viewer,
            InvitationStatus.Expired,
            createdDaysAgo: 21,
            expiresInDays: -1,
            acceptedDaysAgo: null,
            declinedDaysAgo: null,
            cancelledDaysAgo: null,
            key: "mobile.viewer.expired");

        // Notifications -------------------------------------------------
        AddNotification(
            context.Owner, NotificationType.Assignment,
            "Critical task assigned",
            "Website Revamp: Rebuild navigation and mega menu is assigned to you.",
            "Task", context.Tasks["website.navigation"].Id,
            $"/Task/Details/{context.Tasks["website.navigation"].Id}",
            isRead: false, createdDaysAgo: 2);

        AddNotification(
            context.Owner, NotificationType.TaskDueSoon,
            "Homepage launch is due soon",
            "Launch new homepage is due in two days.",
            "Task", context.Tasks["website.launch"].Id,
            $"/Task/Details/{context.Tasks["website.launch"].Id}",
            isRead: true, createdDaysAgo: 3);

        AddNotification(
            context.Owner, NotificationType.InvitationAccepted,
            "Avery Chen accepted your workspace invitation",
            "Avery Chen joined Nova Partners as Admin.",
            "Workspace", context.Nova.Id,
            $"/Workspace/Details/{context.Nova.Id}",
            isRead: true, createdDaysAgo: 40);

        AddNotification(
            context.Owner, NotificationType.TaskOverdue,
            "Vendor contract needs attention",
            "Negotiate service agreement is approaching its due date.",
            "Task", context.Tasks["vendor.contract"].Id,
            $"/Task/Details/{context.Tasks["vendor.contract"].Id}",
            isRead: false, createdDaysAgo: 1);

        AddNotification(
            context.Admin, NotificationType.Mention,
            "Morgan Reyes mentioned you",
            "You were mentioned in a comment on Rebuild navigation and mega menu.",
            "Task", context.Tasks["website.navigation"].Id,
            $"/Task/Details/{context.Tasks["website.navigation"].Id}",
            isRead: false, createdDaysAgo: 2);

        AddNotification(
            context.Admin, NotificationType.CommentReply,
            "New reply on a task you commented on",
            "There is a new reply in the mobile sync thread.",
            "Task", context.Tasks["mobile.sync"].Id,
            $"/Task/Details/{context.Tasks["mobile.sync"].Id}",
            isRead: true, createdDaysAgo: 4);

        AddNotification(
            context.Admin, NotificationType.ProjectInvitation,
            "Invitation sent for Mobile App",
            "Morgan Reyes was invited to Mobile App as Viewer.",
            "Project", context.Mobile.Id,
            $"/Project/Details/{context.Mobile.Id}",
            isRead: true, createdDaysAgo: 4);

        AddNotification(
            context.Member, NotificationType.Assignment,
            "You were assigned to a task",
            "Implement responsive pricing table is now assigned to you.",
            "Task", context.Tasks["website.pricing"].Id,
            $"/Task/Details/{context.Tasks["website.pricing"].Id}",
            isRead: false, createdDaysAgo: 1);

        AddNotification(
            context.Member, NotificationType.Mention,
            "Avery Chen mentioned you",
            "You were mentioned in a comment on Rebuild navigation and mega menu.",
            "Task", context.Tasks["website.navigation"].Id,
            $"/Task/Details/{context.Tasks["website.navigation"].Id}",
            isRead: false, createdDaysAgo: 1);

        AddNotification(
            context.Member, NotificationType.ProjectInvitation,
            "You are invited to Mobile App",
            "Dana Whitfield invited you to Mobile App as Viewer.",
            "Project", context.Mobile.Id,
            $"/Invitation",
            isRead: false, createdDaysAgo: 4);

        AddNotification(
            context.Viewer, NotificationType.WorkspaceInvitation,
            "You are invited to Nova Partners",
            "Dana Whitfield invited you to Nova Partners as Member.",
            "Invitation", novaInvitation.Id,
            "/Invitation",
            isRead: false, createdDaysAgo: 2);

        AddNotification(
            context.Viewer, NotificationType.TaskDueSoon,
            "A task you follow is due soon",
            "Launch new homepage is due in two days.",
            "Task", context.Tasks["website.launch"].Id,
            $"/Task/Details/{context.Tasks["website.launch"].Id}",
            isRead: true, createdDaysAgo: 2);

        AddNotification(
            context.Viewer, NotificationType.WorkspaceMembership,
            "Your Orbit Labs role changed",
            "Your role in Orbit Labs is now Member.",
            "Workspace", context.Orbit.Id,
            $"/Workspace/Details/{context.Orbit.Id}",
            isRead: true, createdDaysAgo: 30);

        AddNotification(
            context.Invitee, NotificationType.WorkspaceInvitation,
            "Welcome to TaskFlow",
            "Your demo account is ready. Ask an owner to invite you to a workspace.",
            null, null, "/Invitation",
            isRead: false, createdDaysAgo: 10);

        AddNotification(
            context.Viewer, NotificationType.TeamInvitation,
            "You are invited to the Security team",
            "Dana Whitfield invited you to Security as Viewer.",
            "Team", context.Security.Id,
            "/Invitation",
            isRead: false, createdDaysAgo: 3);

        // Activity log --------------------------------------------------
        AddActivity(context.Atlas, null, context.Owner, "Workspace", context.Atlas.Id,
            ActivityActionType.Created, "Workspace Atlas Studio created.", 180);
        AddActivity(context.Atlas, null, context.Owner, "Team", context.Platform.Id,
            ActivityActionType.Created, "Team Platform created in Atlas Studio.", 175);
        AddActivity(context.Atlas, context.Website, context.Owner, "Project", context.Website.Id,
            ActivityActionType.Created, "Project Website Revamp created.", 170);
        AddActivity(context.Atlas, context.Website, context.Admin, "Board", context.Website.Id,
            ActivityActionType.Created, "Board Delivery Board created for Website Revamp.", 169);
        AddActivity(context.Atlas, context.Website, context.Admin, "Task",
            context.Tasks["website.navigation"].Id, ActivityActionType.Updated,
            "Navigation task moved to In Progress.", 20);
        AddActivity(context.Atlas, context.Website, context.Owner, "Task",
            context.Tasks["website.launch"].Id, ActivityActionType.Completed,
            "Homepage launch completed.", 2);
        AddActivity(context.Atlas, context.AccessReview, context.Owner, "Task",
            context.Tasks["access.service"].Id, ActivityActionType.Assigned,
            "Remediation task assigned during the access review.", 17);
        AddActivity(context.Atlas, context.Website, context.Member, "TaskComment",
            context.Tasks["website.navigation"].Id, ActivityActionType.Commented,
            "Comment added to navigation task.", 18);
        AddActivity(context.Orbit, null, context.Admin, "Team", context.Operations.Id,
            ActivityActionType.Created, "Team Operations created in Orbit Labs.", 118);
        AddActivity(context.Orbit, context.VendorRollout, context.Owner, "Project",
            context.VendorRollout.Id, ActivityActionType.Updated,
            "Vendor Rollout status updated to Active.", 105);
        AddActivity(context.Orbit, context.VendorRollout, context.Owner, "Task",
            context.Tasks["vendor.contract"].Id, ActivityActionType.Updated,
            "Contract negotiation progressed.", 6);
        AddActivity(context.Orbit, context.Prototype, context.Admin, "Task",
            context.Tasks["prototype.capture"].Id, ActivityActionType.Moved,
            "Capture prototype moved into implementation.", 12);
        AddActivity(context.Nova, null, context.Owner, "Workspace", context.Nova.Id,
            ActivityActionType.Created, "Workspace Nova Partners created.", 45);
        AddActivity(context.Nova, context.ClientOnboarding, context.Owner, "Project",
            context.ClientOnboarding.Id, ActivityActionType.Created,
            "Client Onboarding project created.", 40);
        AddActivity(context.Nova, context.ClientOnboarding, context.Owner, "Task",
            context.Tasks["client.staging"].Id, ActivityActionType.Updated,
            "Staging environment provisioning started.", 15);
        AddActivity(context.Atlas, context.Website, context.Admin, "Task",
            context.Tasks["website.redirects"].Id, ActivityActionType.Archived,
            "Legacy redirect task archived after cleanup.", 4);

        // Webhook subscriptions ----------------------------------------
        var atlasWebhook = AddWebhook(
            context.Atlas, context.Owner,
            "https://hooks.example.com/taskflow/atlas",
            """["task.created","task.completed","comment.created"]""",
            WebhookSubscriptionStatus.Active,
            createdDaysAgo: 100,
            lastDeliveryDaysAgo: 2);

        AddWebhookDelivery(atlasWebhook, "task.completed", 12, 200, true,
            """{"accepted":true}""", null, 12);
        AddWebhookDelivery(atlasWebhook, "task.created", 5, 202, true,
            """{"queued":true}""", null, 5);
        AddWebhookDelivery(atlasWebhook, "comment.created", 2, null, false,
            null, "The request timed out after 10 seconds.", 2);

        var orbitWebhook = AddWebhook(
            context.Orbit, context.Admin,
            "https://hooks.example.com/taskflow/orbit",
            """["project.updated","vendor.*"]""",
            WebhookSubscriptionStatus.Disabled,
            createdDaysAgo: 70,
            lastDeliveryDaysAgo: 20);

        AddWebhookDelivery(orbitWebhook, "project.updated", 20, 200, true,
            """{"ok":true}""", null, 20);

        var novaWebhook = AddWebhook(
            context.Nova, context.Admin,
            "https://hooks.example.com/taskflow/nova",
            """["project.created","task.created"]""",
            WebhookSubscriptionStatus.Failed,
            createdDaysAgo: 30,
            lastDeliveryDaysAgo: 1);

        AddWebhookDelivery(novaWebhook, "task.created", 1, 500, false,
            """{"error":"internal"}""", "Remote endpoint returned HTTP 500.", 1);

        // AI chat -------------------------------------------------------
        var memberChat = new AiChatSession
        {
            Id = Guid.NewGuid(),
            UserId = context.Member.Id,
            Title = "Plan the homepage launch",
            CreatedAt = _now.AddDays(-2).AddHours(-3),
            UpdatedAt = _now.AddDays(-2).AddHours(-2)
        };
        _db.AiChatSessions.Add(memberChat);
        _result.Add("AiChatSession");

        AddChatMessage(memberChat, "user",
            "What should I focus on this week for the homepage launch?",
            createdDaysAgo: 2, executedActionsJson: null, attachmentsJson: null);
        AddChatMessage(memberChat, "assistant",
            "Finish the responsive pricing table, clear the accessibility blocker and confirm the load test window.",
            createdDaysAgo: 2, executedActionsJson: null, attachmentsJson: null);
        AddChatMessage(memberChat, "user",
            "Draft a short update for the workspace.",
            createdDaysAgo: 2, executedActionsJson: """[{"type":"draft","target":"workspace-update"}]""", attachmentsJson: null);
        AddChatMessage(memberChat, "assistant",
            "Draft ready: \"Pricing is in progress, accessibility is waiting on the audit report, and load testing is booked for Friday.\"",
            createdDaysAgo: 2, executedActionsJson: null, attachmentsJson: null);

        var ownerChat = new AiChatSession
        {
            Id = Guid.NewGuid(),
            UserId = context.Owner.Id,
            Title = "Summarise Atlas risks",
            CreatedAt = _now.AddDays(-4).AddHours(-1),
            UpdatedAt = _now.AddDays(-4)
        };
        _db.AiChatSessions.Add(ownerChat);
        _result.Add("AiChatSession");

        AddChatMessage(ownerChat, "user",
            "Summarise the open risks in Atlas Studio.",
            createdDaysAgo: 4, executedActionsJson: null, attachmentsJson: null);
        AddChatMessage(ownerChat, "assistant",
            "The main risks are the accessibility blocker, offline sync data loss and the unresolved vendor SLA dashboard.",
            createdDaysAgo: 4, executedActionsJson: null, attachmentsJson: null);

        // Personal notes ------------------------------------------------
        AddPersonalNote(
            context.Owner, "Launch week checklist",
            "Confirm analytics, review rollback plan, brief support, schedule the post-launch review.",
            isPinned: true, isArchived: false, color: "#FEF3C7", category: "Planning",
            createdDaysAgo: 6, updatedDaysAgo: 1);
        AddPersonalNote(
            context.Owner, "1:1 talking points",
            "Career growth, launch workload and the next hiring round.",
            isPinned: false, isArchived: false, color: null, category: "People",
            createdDaysAgo: 15, updatedDaysAgo: 3);
        AddPersonalNote(
            context.Admin, "Vendor questions",
            "Ask about API access, SLA reporting and data residency.",
            isPinned: false, isArchived: true, color: "#DBEAFE", category: "Operations",
            createdDaysAgo: 40, updatedDaysAgo: 20);
        AddPersonalNote(
            context.Member, "Offline sync ideas",
            "Queue retries with exponential backoff; surface conflicts in a dedicated inbox.",
            isPinned: true, isArchived: false, color: "#DCFCE7", category: "Engineering",
            createdDaysAgo: 12, updatedDaysAgo: 2);
        AddPersonalNote(
            context.Viewer, "Onboarding questions",
            "Who approves staging access? Which client contacts join the kickoff?",
            isPinned: false, isArchived: false, color: null, category: "Client",
            createdDaysAgo: 8, updatedDaysAgo: 4);
    }

    // ------------------------------------------------------------------
    // Engagement helpers
    // ------------------------------------------------------------------

    private WorkspaceInvitation AddInvitation(
        Workspace workspace,
        InvitationResourceType resourceType,
        Guid resourceId,
        ApplicationUser invitee,
        ApplicationUser invitedBy,
        WorkspaceRole role,
        TeamRole? teamRole,
        ProjectRole? projectRole,
        InvitationStatus status,
        int createdDaysAgo,
        int expiresInDays,
        int? acceptedDaysAgo,
        int? declinedDaysAgo,
        int? cancelledDaysAgo,
        string key)
    {
        var invitation = new WorkspaceInvitation
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspace.Id,
            ResourceType = resourceType,
            ResourceId = resourceId,
            InvitedEmail = invitee.Email ?? string.Empty,
            InvitedUserId = invitee.Id,
            InvitedRole = role,
            InvitedTeamRole = teamRole,
            InvitedProjectRole = projectRole,
            TokenHash = CreateTokenHash(key),
            ExpiresAt = _now.AddDays(expiresInDays),
            AcceptedAt = acceptedDaysAgo.HasValue ? _now.AddDays(-acceptedDaysAgo.Value) : null,
            DeclinedAt = declinedDaysAgo.HasValue ? _now.AddDays(-declinedDaysAgo.Value) : null,
            CancelledAt = cancelledDaysAgo.HasValue ? _now.AddDays(-cancelledDaysAgo.Value) : null,
            RevokedAt = null,
            Status = status,
            InvitedByUserId = invitedBy.Id,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            UpdatedAt = _now.AddDays(-createdDaysAgo)
        };

        _db.WorkspaceInvitations.Add(invitation);
        _result.Add("WorkspaceInvitation");
        return invitation;
    }

    private void AddNotification(
        ApplicationUser user,
        NotificationType type,
        string title,
        string message,
        string? relatedEntityType,
        Guid? relatedEntityId,
        string? actionUrl,
        bool isRead,
        int createdDaysAgo)
    {
        var createdAt = _now.AddDays(-createdDaysAgo);

        _db.Notifications.Add(new Notification
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Type = type,
            Title = title,
            Message = message,
            RelatedEntityType = relatedEntityType,
            RelatedEntityId = relatedEntityId,
            ActionUrl = actionUrl,
            IsRead = isRead,
            ReadAt = isRead ? createdAt.AddHours(2) : null,
            CreatedAt = createdAt,
            ExpiresAt = createdAt.AddDays(45)
        });

        _result.Add("Notification");
    }

    private void AddActivity(
        Workspace? workspace,
        Project? project,
        ApplicationUser? user,
        string entityType,
        Guid entityId,
        ActivityActionType actionType,
        string description,
        int createdDaysAgo)
    {
        _db.ActivityLogs.Add(new ActivityLog
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspace?.Id,
            ProjectId = project?.Id,
            UserId = user?.Id,
            EntityType = entityType,
            EntityId = entityId,
            ActionType = actionType,
            Description = description,
            IpAddress = "203.0.113.10",
            UserAgent = "TaskFlow demo seeder",
            CreatedAt = _now.AddDays(-createdDaysAgo)
        });

        _result.Add("ActivityLog");
    }

    private WebhookSubscription AddWebhook(
        Workspace workspace,
        ApplicationUser creator,
        string endpointUrl,
        string eventTypesJson,
        WebhookSubscriptionStatus status,
        int createdDaysAgo,
        int? lastDeliveryDaysAgo)
    {
        var subscription = new WebhookSubscription
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspace.Id,
            CreatedByUserId = creator.Id,
            EndpointUrl = endpointUrl,
            ProtectedSecret = "demo-protected-secret",
            EventTypesJson = eventTypesJson,
            Status = status,
            LastDeliveryAt = lastDeliveryDaysAgo.HasValue
                ? _now.AddDays(-lastDeliveryDaysAgo.Value)
                : null,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            UpdatedAt = _now.AddDays(-Math.Max(1, createdDaysAgo - 3))
        };

        _db.WebhookSubscriptions.Add(subscription);
        _result.Add("WebhookSubscription");
        return subscription;
    }

    private void AddWebhookDelivery(
        WebhookSubscription subscription,
        string eventType,
        int attemptedDaysAgo,
        int? responseStatusCode,
        bool succeeded,
        string? responseBody,
        string? errorMessage,
        int completedSecondsAfter)
    {
        var attemptedAt = _now.AddDays(-attemptedDaysAgo);

        _db.WebhookDeliveries.Add(new WebhookDelivery
        {
            Id = Guid.NewGuid(),
            WebhookSubscriptionId = subscription.Id,
            EventType = eventType,
            AttemptedAt = attemptedAt,
            ResponseStatusCode = responseStatusCode,
            ResponseBody = responseBody,
            Succeeded = succeeded,
            ErrorMessage = errorMessage,
            CompletedAt = attemptedAt.AddSeconds(completedSecondsAfter)
        });

        _result.Add("WebhookDelivery");
    }

    private void AddChatMessage(
        AiChatSession session,
        string role,
        string content,
        int createdDaysAgo,
        string? executedActionsJson,
        string? attachmentsJson)
    {
        _db.AiChatMessages.Add(new AiChatMessage
        {
            Id = Guid.NewGuid(),
            SessionId = session.Id,
            Role = role,
            Content = content,
            ExecutedActionsJson = executedActionsJson,
            AttachmentsJson = attachmentsJson,
            CreatedAt = _now.AddDays(-createdDaysAgo)
        });

        _result.Add("AiChatMessage");
    }

    private void AddPersonalNote(
        ApplicationUser user,
        string title,
        string content,
        bool isPinned,
        bool isArchived,
        string? color,
        string? category,
        int createdDaysAgo,
        int updatedDaysAgo)
    {
        _db.PersonalNotes.Add(new PersonalNote
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Title = title,
            Content = content,
            IsPinned = isPinned,
            IsArchived = isArchived,
            Color = color,
            Category = category,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            UpdatedAt = _now.AddDays(-updatedDaysAgo)
        });

        _result.Add("PersonalNote");
    }

    private static string CreateTokenHash(string key)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{key}:{Guid.NewGuid():N}"));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
