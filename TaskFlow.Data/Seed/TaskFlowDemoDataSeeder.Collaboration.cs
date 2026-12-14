using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Data.Seed;

public sealed partial class TaskFlowDemoDataSeeder
{
    // ------------------------------------------------------------------
    // Labels, assignments, subtasks and checklists
    // ------------------------------------------------------------------

    private void SeedCollaboration(SeedContext context)
    {
        var frontend = AddLabel(context, context.Atlas, "atlas.frontend", "Frontend", "#2563EB");
        var backend = AddLabel(context, context.Atlas, "atlas.backend", "Backend", "#7C3AED");
        var design = AddLabel(context, context.Atlas, "atlas.design", "Design", "#DB2777");
        var security = AddLabel(context, context.Atlas, "atlas.security", "Security", "#DC2626");
        var performance = AddLabel(context, context.Atlas, "atlas.performance", "Performance", "#EA580C");
        var customer = AddLabel(context, context.Atlas, "atlas.customer", "Customer-facing", "#0891B2");

        var logistics = AddLabel(context, context.Orbit, "orbit.logistics", "Logistics", "#0F766E");
        var research = AddLabel(context, context.Orbit, "orbit.research", "Research", "#4338CA");
        var hiring = AddLabel(context, context.Orbit, "orbit.hiring", "Hiring", "#B45309");
        var prototype = AddLabel(context, context.Orbit, "orbit.prototype", "Prototype", "#BE123C");

        var client = AddLabel(context, context.Nova, "nova.client", "Client", "#166534");
        var onboarding = AddLabel(context, context.Nova, "nova.onboarding", "Onboarding", "#1D4ED8");

        // Assignments ---------------------------------------------------
        Assign(context, context.Tasks["website.discovery"], context.Member, context.Owner, 34);
        Assign(context, context.Tasks["website.navigation"], context.Admin, context.Owner, 27);
        Assign(context, context.Tasks["website.navigation"], context.Member, context.Owner, 27);
        Assign(context, context.Tasks["website.pricing"], context.Member, context.Owner, 23);
        Assign(context, context.Tasks["website.accessibility"], context.Member, context.Admin, 19);
        Assign(context, context.Tasks["website.designreview"], context.Owner, context.Owner, 17);
        Assign(context, context.Tasks["website.launch"], context.Owner, context.Owner, 58);
        Assign(context, context.Tasks["website.loadtest"], context.Admin, context.Owner, 11);
        Assign(context, context.Tasks["website.announcement"], context.Member, context.Owner, 7);

        Assign(context, context.Tasks["mobile.mvp"], context.Owner, context.Owner, 58);
        Assign(context, context.Tasks["mobile.sync"], context.Admin, context.Owner, 29);
        Assign(context, context.Tasks["mobile.push"], context.Admin, context.Owner, 21);
        Assign(context, context.Tasks["mobile.threat"], context.Owner, context.Owner, 14);
        Assign(context, context.Tasks["mobile.store"], context.Admin, context.Owner, 9);

        Assign(context, context.Tasks["campaign.message"], context.Owner, context.Owner, 44);
        Assign(context, context.Tasks["campaign.social"], context.Admin, context.Owner, 29);
        Assign(context, context.Tasks["campaign.social"], context.Member, context.Owner, 29);
        Assign(context, context.Tasks["campaign.video"], context.Member, context.Owner, 25);
        Assign(context, context.Tasks["campaign.utm"], context.Admin, context.Owner, 19);
        Assign(context, context.Tasks["campaign.retro"], context.Owner, context.Owner, 4);

        Assign(context, context.Tasks["access.inventory"], context.Owner, context.Owner, 29);
        Assign(context, context.Tasks["access.contractors"], context.Admin, context.Owner, 19);
        Assign(context, context.Tasks["access.service"], context.Owner, context.Owner, 17);
        Assign(context, context.Tasks["access.exceptions"], context.Admin, context.Owner, 11);

        Assign(context, context.Tasks["vendor.shortlist"], context.Member, context.Owner, 49);
        Assign(context, context.Tasks["vendor.contract"], context.Owner, context.Owner, 34);
        Assign(context, context.Tasks["vendor.pilot"], context.Admin, context.Owner, 19);
        Assign(context, context.Tasks["vendor.sla"], context.Admin, context.Owner, 17);
        Assign(context, context.Tasks["vendor.sign"], context.Owner, context.Owner, 7);

        Assign(context, context.Tasks["hiring.scorecards"], context.Owner, context.Owner, 24);
        Assign(context, context.Tasks["hiring.requisition"], context.Owner, context.Owner, 17);
        Assign(context, context.Tasks["hiring.panel"], context.Member, context.Owner, 9);

        Assign(context, context.Tasks["prototype.sensors"], context.Owner, context.Owner, 39);
        Assign(context, context.Tasks["prototype.capture"], context.Admin, context.Owner, 27);
        Assign(context, context.Tasks["prototype.field"], context.Owner, context.Owner, 14);
        Assign(context, context.Tasks["prototype.findings"], context.Admin, context.Owner, 5);

        Assign(context, context.Tasks["client.assets"], context.Admin, context.Owner, 29);
        Assign(context, context.Tasks["client.staging"], context.Owner, context.Owner, 19);
        Assign(context, context.Tasks["client.runbook"], context.Admin, context.Owner, 14);
        Assign(context, context.Tasks["client.kickoff"], context.Owner, context.Owner, 9);

        Assign(context, context.Tasks["legacy.freeze"], context.Owner, context.Owner, 319);
        Assign(context, context.Tasks["legacy.export"], context.Admin, context.Owner, 299);
        Assign(context, context.Tasks["legacy.redirect"], context.Owner, context.Owner, 279);

        // Task labels ---------------------------------------------------
        Tag(context.Tasks["website.navigation"], frontend, 26);
        Tag(context.Tasks["website.navigation"], design, 26);
        Tag(context.Tasks["website.pricing"], frontend, 22);
        Tag(context.Tasks["website.accessibility"], frontend, 18);
        Tag(context.Tasks["website.accessibility"], customer, 18);
        Tag(context.Tasks["website.loadtest"], performance, 10);
        Tag(context.Tasks["mobile.sync"], backend, 28);
        Tag(context.Tasks["mobile.threat"], security, 13);
        Tag(context.Tasks["campaign.social"], customer, 28);
        Tag(context.Tasks["campaign.video"], customer, 24);
        Tag(context.Tasks["access.inventory"], security, 28);
        Tag(context.Tasks["access.service"], security, 16);
        Tag(context.Tasks["vendor.contract"], logistics, 33);
        Tag(context.Tasks["prototype.capture"], research, 26);
        Tag(context.Tasks["prototype.capture"], prototype, 26);
        Tag(context.Tasks["client.staging"], client, 18);
        Tag(context.Tasks["client.staging"], onboarding, 18);
        Tag(context.Tasks["client.runbook"], client, 13);
        Tag(context.Tasks["legacy.export"], backend, 298);

        // Subtasks ------------------------------------------------------
        AddSubtask(context.Tasks["website.navigation"], 0, "Inventory current menu links", null, true, 25);
        AddSubtask(context.Tasks["website.navigation"], 1, "Build desktop navigation", null, true, 15);
        AddSubtask(context.Tasks["website.navigation"], 2, "Verify keyboard navigation", "Test with a screen reader and keyboard-only input.", false, 8);

        AddSubtask(context.Tasks["website.pricing"], 0, "Draft responsive breakpoints", null, true, 20);
        AddSubtask(context.Tasks["website.pricing"], 1, "Implement plan toggle", null, false, 12);
        AddSubtask(context.Tasks["website.pricing"], 2, "Validate with design", null, false, 12);

        AddSubtask(context.Tasks["mobile.sync"], 0, "Define conflict policy", null, true, 25);
        AddSubtask(context.Tasks["mobile.sync"], 1, "Implement retry queue", null, false, 14);
        AddSubtask(context.Tasks["mobile.sync"], 2, "Test airplane mode", null, false, 14);

        AddSubtask(context.Tasks["campaign.social"], 0, "Confirm budgets", null, true, 28);
        AddSubtask(context.Tasks["campaign.social"], 1, "Upload creative variants", null, false, 4);

        AddSubtask(context.Tasks["access.service"], 0, "Identify unused accounts", null, true, 16);
        AddSubtask(context.Tasks["access.service"], 1, "Rotate credentials", null, false, 10);
        AddSubtask(context.Tasks["access.service"], 2, "Record owner sign-off", null, false, 10);

        AddSubtask(context.Tasks["vendor.contract"], 0, "Align pricing schedule", null, true, 25);
        AddSubtask(context.Tasks["vendor.contract"], 1, "Review data-processing terms", null, false, 9);

        AddSubtask(context.Tasks["prototype.capture"], 0, "Select storage format", null, true, 24);
        AddSubtask(context.Tasks["prototype.capture"], 1, "Implement buffering", null, false, 12);

        AddSubtask(context.Tasks["client.staging"], 0, "Provision tenant", null, true, 18);
        AddSubtask(context.Tasks["client.staging"], 1, "Configure SSO", null, false, 3);
        AddSubtask(context.Tasks["client.staging"], 2, "Verify backups", null, false, 3);

        // Checklists ----------------------------------------------------
        AddChecklistItem(context.Tasks["website.launch"], 0, "Analytics verified", true, 3);
        AddChecklistItem(context.Tasks["website.launch"], 1, "Redirect map applied", true, 2);
        AddChecklistItem(context.Tasks["website.launch"], 2, "Rollback plan reviewed", false, null);

        AddChecklistItem(context.Tasks["mobile.mvp"], 0, "Feature list signed off", true, 12);
        AddChecklistItem(context.Tasks["mobile.mvp"], 1, "Estimate reviewed", true, 11);

        AddChecklistItem(context.Tasks["access.inventory"], 0, "Production systems covered", true, 10);
        AddChecklistItem(context.Tasks["access.inventory"], 1, "Account owners identified", true, 9);
        AddChecklistItem(context.Tasks["access.inventory"], 2, "Evidence archived", false, null);

        AddChecklistItem(context.Tasks["client.staging"], 0, "DNS configured", true, 15);
        AddChecklistItem(context.Tasks["client.staging"], 1, "SSO tested", false, null);
        AddChecklistItem(context.Tasks["client.staging"], 2, "Support access confirmed", false, null);

        // Comments, replies and mentions --------------------------------
        var navigationComment = AddComment(
            context.Tasks["website.navigation"],
            context.Member,
            "Desktop navigation is in place. The mobile drawer still needs a keyboard review.",
            18);
        AddMention(navigationComment, context.Admin, 18);

        AddComment(
            context.Tasks["website.navigation"],
            context.Admin,
            "I will take the mobile drawer today and post a build for review.",
            17,
            navigationComment);

        var accessibilityComment = AddComment(
            context.Tasks["website.accessibility"],
            context.Admin,
            "Still blocked on the audit vendor's final report. Everything else is ready.",
            12);
        AddMention(accessibilityComment, context.Owner, 12);

        AddComment(
            context.Tasks["website.launch"],
            context.Owner,
            "Launch completed. Analytics and synthetic checks are both green.",
            2);

        var syncComment = AddComment(
            context.Tasks["mobile.sync"],
            context.Admin,
            "Conflict policy is documented; the retry queue is the remaining piece.",
            14);
        AddMention(syncComment, context.Owner, 14);

        AddComment(
            context.Tasks["campaign.video"],
            context.Member,
            "Legal review is the only remaining blocker; the edit itself is finished.",
            9);

        var contractorComment = AddComment(
            context.Tasks["access.contractors"],
            context.Admin,
            "Three contractor accounts are waiting on owner confirmation.",
            8);
        AddMention(contractorComment, context.Owner, 8);

        AddComment(
            context.Tasks["vendor.contract"],
            context.Owner,
            "Pricing is agreed. Legal is reviewing the data-processing addendum.",
            6);

        AddComment(
            context.Tasks["prototype.capture"],
            context.Admin,
            "Buffering works in the lab. Next step is the field session.",
            4);

        var stagingComment = AddComment(
            context.Tasks["client.staging"],
            context.Owner,
            "Tenant is provisioned and DNS resolves. SSO test is booked for tomorrow.",
            3);
        AddMention(stagingComment, context.Admin, 3);

        AddComment(
            context.Tasks["legacy.export"],
            context.Admin,
            "Archive verified with compliance. Retention period is now active.",
            200);

        // Attachments ---------------------------------------------------
        AddAttachment(
            context,
            context.Tasks["website.navigation"],
            context.Admin,
            "navigation-spec.pdf",
            "application/pdf",
            1_284_096,
            19,
            navigationComment);

        AddAttachment(
            context,
            context.Tasks["website.designreview"],
            context.Owner,
            "homepage-final.fig",
            "application/octet-stream",
            8_808_448,
            16,
            null);

        AddAttachment(
            context,
            context.Tasks["mobile.sync"],
            context.Admin,
            "sync-conflict-notes.md",
            "text/markdown",
            12_288,
            13,
            syncComment);

        AddAttachment(
            context,
            context.Tasks["access.inventory"],
            context.Owner,
            "privileged-accounts.csv",
            "text/csv",
            225_280,
            9,
            null);

        AddAttachment(
            context,
            context.Tasks["vendor.contract"],
            context.Owner,
            "vendor-dpa-redline.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            348_160,
            5,
            null);

        AddAttachment(
            context,
            context.Tasks["prototype.capture"],
            context.Admin,
            "capture-prototype.zip",
            "application/zip",
            5_872_640,
            3,
            null);

        // History -------------------------------------------------------
        AddHistory(context.Tasks["website.discovery"], context.Owner, TaskHistoryActionType.Created,
            null, null, null, "Task created from the homepage audit brief.", 35);
        AddHistory(context.Tasks["website.discovery"], context.Owner, TaskHistoryActionType.AssigneeAdded,
            "Assignee", null, "Morgan Reyes", "Assigned to Morgan.", 34);
        AddHistory(context.Tasks["website.navigation"], context.Owner, TaskHistoryActionType.Created,
            null, null, null, "Task created.", 28);
        AddHistory(context.Tasks["website.navigation"], context.Owner, TaskHistoryActionType.PriorityChanged,
            "Priority", "High", "Critical", "Escalated after the navigation review.", 26);
        AddHistory(context.Tasks["website.navigation"], context.Admin, TaskHistoryActionType.ColumnChanged,
            "Status", "Backlog", "In Progress", "Implementation started.", 20);
        AddHistory(context.Tasks["website.launch"], context.Owner, TaskHistoryActionType.Completed,
            "Status", "In Review", "Done", "Homepage launched.", 2);
        AddHistory(context.Tasks["website.redirects"], context.Admin, TaskHistoryActionType.Archived,
            "Archived", "false", "true", "Archived after the redirect cleanup.", 4);
        AddHistory(context.Tasks["mobile.sync"], context.Owner, TaskHistoryActionType.Created,
            null, null, null, "Prototype task created for the mobile sync spike.", 30);
        AddHistory(context.Tasks["mobile.sync"], context.Admin, TaskHistoryActionType.PriorityChanged,
            "Priority", "High", "Critical", "Raised because offline edits can lose data.", 20);
        AddHistory(context.Tasks["access.inventory"], context.Owner, TaskHistoryActionType.Completed,
            "Status", "In Review", "Done", "Privileged account inventory completed.", 8);
        AddHistory(context.Tasks["access.service"], context.Owner, TaskHistoryActionType.ColumnChanged,
            "Status", "Backlog", "In Progress", "Remediation started.", 14);
        AddHistory(context.Tasks["vendor.contract"], context.Owner, TaskHistoryActionType.Created,
            null, null, null, "Contract negotiation opened.", 35);
        AddHistory(context.Tasks["prototype.capture"], context.Admin, TaskHistoryActionType.Updated,
            "Description", null, "Added local buffering scope.", "Scope clarified after the lab test.", 12);
        AddHistory(context.Tasks["client.staging"], context.Owner, TaskHistoryActionType.ColumnChanged,
            "Status", "Backlog", "In Progress", "Environment provisioning started.", 15);
        AddHistory(context.Tasks["legacy.freeze"], context.Owner, TaskHistoryActionType.Archived,
            "Archived", "false", "true", "Project retired.", 200);

        // Time tracking -------------------------------------------------
        AddTimeEntry(context.Tasks["website.navigation"], context.Admin, 12, 120, "Desktop navigation implementation.");
        AddTimeEntry(context.Tasks["website.navigation"], context.Admin, 9, 90, "Keyboard navigation review.");
        AddTimeEntry(context.Tasks["website.navigation"], context.Member, 8, 45, "Mobile drawer pairing session.");
        AddTimeEntry(context.Tasks["website.pricing"], context.Member, 7, 150, "Responsive pricing layout.");
        AddTimeEntry(context.Tasks["website.pricing"], context.Member, 3, 75, "Plan toggle implementation.");
        AddTimeEntry(context.Tasks["mobile.sync"], context.Admin, 6, 180, "Conflict policy prototype.");
        AddTimeEntry(context.Tasks["mobile.sync"], context.Admin, 2, 120, "Retry queue spike.");
        AddTimeEntry(context.Tasks["access.service"], context.Owner, 9, 90, "Unused account review.");
        AddTimeEntry(context.Tasks["access.service"], context.Owner, 4, 60, "Credential rotation planning.");
        AddTimeEntry(context.Tasks["vendor.contract"], context.Owner, 3, 75, "Contract negotiation session.");
        AddTimeEntry(context.Tasks["client.staging"], context.Owner, 2, 135, "Tenant provisioning and DNS.");
        AddTimeEntry(context.Tasks["prototype.capture"], context.Admin, 1, 210, "Buffering implementation.");

        AddTimer(context.Tasks["website.pricing"], context.Member, running: true, startedMinutesAgo: 35, pausedSeconds: 300, active: true);
        AddTimer(context.Tasks["mobile.sync"], context.Admin, running: false, startedMinutesAgo: 180, pausedSeconds: 900, active: false);
        AddTimer(context.Tasks["website.navigation"], context.Owner, running: false, startedMinutesAgo: 240, pausedSeconds: 1200, active: false);

        // Dependencies --------------------------------------------------
        AddDependency(context.Tasks["website.discovery"], context.Tasks["website.navigation"], DependencyType.FinishToStart, 0, 25);
        AddDependency(context.Tasks["website.navigation"], context.Tasks["website.launch"], DependencyType.FinishToStart, 0, 20);
        AddDependency(context.Tasks["website.pricing"], context.Tasks["website.loadtest"], DependencyType.FinishToStart, 0, 10);
        AddDependency(context.Tasks["campaign.message"], context.Tasks["campaign.social"], DependencyType.FinishToStart, 0, 25);
        AddDependency(context.Tasks["campaign.social"], context.Tasks["campaign.retro"], DependencyType.FinishToStart, 0, 5);
        AddDependency(context.Tasks["access.inventory"], context.Tasks["access.contractors"], DependencyType.FinishToStart, 0, 20);
        AddDependency(context.Tasks["vendor.shortlist"], context.Tasks["vendor.contract"], DependencyType.StartToStart, 0, 30);
        AddDependency(context.Tasks["vendor.contract"], context.Tasks["vendor.sign"], DependencyType.FinishToStart, 0, 10);
        AddDependency(context.Tasks["prototype.sensors"], context.Tasks["prototype.capture"], DependencyType.FinishToStart, 0, 25);
        AddDependency(context.Tasks["prototype.capture"], context.Tasks["prototype.findings"], DependencyType.FinishToStart, 0, 5);
        AddDependency(context.Tasks["client.assets"], context.Tasks["client.staging"], DependencyType.FinishToStart, 0, 18);
        AddDependency(context.Tasks["hiring.requisition"], context.Tasks["hiring.panel"], DependencyType.FinishToStart, 0, 8);
        AddDependency(context.Tasks["legacy.export"], context.Tasks["legacy.redirect"], DependencyType.FinishToStart, 0, 200);
    }

    // ------------------------------------------------------------------
    // Collaboration helpers
    // ------------------------------------------------------------------

    private Label AddLabel(
        SeedContext context,
        Workspace workspace,
        string key,
        string name,
        string color)
    {
        var label = new Label
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspace.Id,
            Name = name,
            Description = $"{name} work tracked in this workspace.",
            Color = color,
            CreatedAt = _now.AddDays(-150)
        };

        _db.Labels.Add(label);
        context.Labels[key] = label;
        _result.Add("Label");
        return label;
    }

    private void Assign(
        SeedContext context,
        TaskEntity task,
        ApplicationUser user,
        ApplicationUser assignedBy,
        int assignedDaysAgo)
    {
        _db.TaskAssignees.Add(new TaskAssignee
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            UserId = user.Id,
            AssignedAt = _now.AddDays(-assignedDaysAgo),
            AssignedByUserId = assignedBy.Id
        });

        _result.Add("TaskAssignee");
    }

    private void Tag(TaskEntity task, Label label, int assignedDaysAgo)
    {
        _db.TaskLabels.Add(new TaskLabel
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            LabelId = label.Id,
            AssignedAt = _now.AddDays(-assignedDaysAgo)
        });

        _result.Add("TaskLabel");
    }

    private void AddSubtask(
        TaskEntity task,
        int position,
        string title,
        string? description,
        bool completed,
        int? dueInDays)
    {
        _db.Subtasks.Add(new Subtask
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            Title = title,
            Description = description,
            IsCompleted = completed,
            Position = position,
            DueDate = dueInDays.HasValue ? _now.Date.AddDays(dueInDays.Value) : null,
            CreatedAt = _now.AddDays(-20 + position),
            UpdatedAt = completed ? _now.AddDays(-2) : null
        });

        _result.Add("Subtask");
    }

    private void AddChecklistItem(
        TaskEntity task,
        int position,
        string title,
        bool completed,
        int? completedDaysAgo)
    {
        _db.ChecklistItems.Add(new ChecklistItem
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            Title = title,
            IsCompleted = completed,
            Position = position,
            CreatedAt = _now.AddDays(-20 + position),
            UpdatedAt = completed ? _now.AddDays(-(completedDaysAgo ?? 1)) : null,
            CompletedAt = completed ? _now.AddDays(-(completedDaysAgo ?? 1)) : null
        });

        _result.Add("ChecklistItem");
    }

    private TaskComment AddComment(
        TaskEntity task,
        ApplicationUser user,
        string content,
        int createdDaysAgo,
        TaskComment? parent = null)
    {
        var comment = new TaskComment
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            UserId = user.Id,
            Content = content,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            UpdatedAt = _now.AddDays(-createdDaysAgo),
            IsDeleted = false,
            ParentCommentId = parent?.Id,
            ParentComment = parent
        };

        _db.TaskComments.Add(comment);
        _result.Add("TaskComment");
        return comment;
    }

    private void AddMention(TaskComment comment, ApplicationUser user, int mentionedDaysAgo)
    {
        _db.TaskCommentMentions.Add(new TaskCommentMention
        {
            Id = Guid.NewGuid(),
            TaskCommentId = comment.Id,
            MentionedUserId = user.Id,
            MentionedAt = _now.AddDays(-mentionedDaysAgo)
        });

        _result.Add("TaskCommentMention");
    }

    private void AddAttachment(
        SeedContext context,
        TaskEntity task,
        ApplicationUser uploader,
        string fileName,
        string contentType,
        long sizeBytes,
        int uploadedDaysAgo,
        TaskComment? comment)
    {
        _db.Attachments.Add(new Attachment
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            TaskCommentId = comment?.Id,
            UploadedByUserId = uploader.Id,
            OriginalFileName = fileName,
            StoredFileName = $"{Guid.NewGuid():N}-{fileName}",
            StoragePath = $"/uploads/demo/{task.Id:N}/{fileName}",
            ContentType = contentType,
            FileSizeBytes = sizeBytes,
            UploadedAt = _now.AddDays(-uploadedDaysAgo)
        });

        _result.Add("Attachment");
    }

    private void AddHistory(
        TaskEntity task,
        ApplicationUser? user,
        TaskHistoryActionType actionType,
        string? fieldName,
        string? oldValue,
        string? newValue,
        string? description,
        int createdDaysAgo)
    {
        _db.TaskHistories.Add(new TaskHistory
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            UserId = user?.Id,
            ActionType = actionType,
            FieldName = fieldName,
            OldValue = oldValue,
            NewValue = newValue,
            Description = description,
            CreatedAt = _now.AddDays(-createdDaysAgo)
        });

        _result.Add("TaskHistory");
    }

    private void AddTimeEntry(
        TaskEntity task,
        ApplicationUser user,
        int daysAgo,
        int durationMinutes,
        string description)
    {
        var end = _now.AddDays(-daysAgo).Date.AddHours(16);
        var start = end.AddMinutes(-durationMinutes);

        _db.TimeEntries.Add(new TimeEntry
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            UserId = user.Id,
            Description = description,
            StartTime = start,
            EndTime = end,
            DurationMinutes = durationMinutes,
            CreatedAt = start
        });

        _result.Add("TimeEntry");
    }

    private void AddTimer(
        TaskEntity task,
        ApplicationUser user,
        bool running,
        int startedMinutesAgo,
        int pausedSeconds,
        bool active)
    {
        _db.TaskTimers.Add(new TaskTimer
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            UserId = user.Id,
            StartedAt = _now.AddMinutes(-startedMinutesAgo),
            PausedAt = running ? null : _now.AddMinutes(-30),
            TotalPausedSeconds = pausedSeconds,
            IsRunning = running,
            IsActive = active,
            CreatedAt = _now.AddMinutes(-startedMinutesAgo),
            UpdatedAt = running ? null : _now.AddMinutes(-30)
        });

        _result.Add("TaskTimer");
    }

    private void AddDependency(
        TaskEntity predecessor,
        TaskEntity successor,
        DependencyType type,
        int lagMinutes,
        int createdDaysAgo)
    {
        _db.TaskDependencies.Add(new TaskDependency
        {
            Id = Guid.NewGuid(),
            PredecessorTaskId = predecessor.Id,
            SuccessorTaskId = successor.Id,
            DependencyType = type,
            LagMinutes = lagMinutes,
            CreatedAt = _now.AddDays(-createdDaysAgo)
        });

        _result.Add("TaskDependency");
    }
}
