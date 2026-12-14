using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Data.Seed;

public sealed partial class TaskFlowDemoDataSeeder
{
    // ------------------------------------------------------------------
    // Milestones, custom fields, automation, saved views and AI
    // ------------------------------------------------------------------

    private void SeedPlanning(SeedContext context)
    {
        AddMilestone(context.Website, "Design system approved", "The refreshed design system is signed off by product and brand.", -30, MilestoneStatus.Completed, 28);
        AddMilestone(context.Website, "Homepage beta", "Internal beta of the new homepage is available to every workspace.", -10, MilestoneStatus.Completed, 9);
        AddMilestone(context.Website, "Public launch", "Public launch of the redesigned homepage.", 5, MilestoneStatus.InProgress, null);
        AddMilestone(context.Website, "Post-launch review", "Review analytics, support tickets and accessibility feedback.", 25, MilestoneStatus.Planned, null);

        AddMilestone(context.Mobile, "MVP scope locked", "Product and support agree on the first mobile release.", -10, MilestoneStatus.Completed, 10);
        AddMilestone(context.Mobile, "Sync spike complete", "Offline sync prototype is validated on two devices.", 14, MilestoneStatus.InProgress, null);
        AddMilestone(context.Mobile, "Private beta", "Invite-only beta for the first mobile build.", 60, MilestoneStatus.Planned, null);

        AddMilestone(context.Campaign, "Creative approval", "All campaign creative is approved by brand and legal.", -14, MilestoneStatus.Completed, 12);
        AddMilestone(context.Campaign, "Campaign live", "Paid and owned channels go live together.", 4, MilestoneStatus.InProgress, null);
        AddMilestone(context.Campaign, "International launch", "Second-wave launch in the two international markets.", 60, MilestoneStatus.Cancelled, null);
        AddMilestone(context.Campaign, "Retrospective", "Review channel performance and creative learnings.", 30, MilestoneStatus.Planned, null);

        AddMilestone(context.AccessReview, "Inventory complete", "Every privileged account has an identified owner.", -8, MilestoneStatus.Completed, 8);
        AddMilestone(context.AccessReview, "Remediation complete", "Stale accounts are disabled or rotated and exceptions documented.", 10, MilestoneStatus.InProgress, null);

        AddMilestone(context.VendorRollout, "Vendor shortlist", "Two logistics vendors are approved for the pilot.", -12, MilestoneStatus.Completed, 12);
        AddMilestone(context.VendorRollout, "Contract signed", "Master services agreement is fully executed.", 18, MilestoneStatus.Planned, null);
        AddMilestone(context.VendorRollout, "Pilot complete", "Pilot results are reviewed against the current baseline.", 40, MilestoneStatus.Planned, null);

        AddMilestone(context.Hiring, "Requisition open", "The senior engineer requisition is approved and published.", 4, MilestoneStatus.InProgress, null);
        AddMilestone(context.Hiring, "First offer", "First offer is extended after panel calibration.", 60, MilestoneStatus.Planned, null);

        AddMilestone(context.Prototype, "Sensor selection", "The sensor kit for the field prototype is selected.", -14, MilestoneStatus.Completed, 14);
        AddMilestone(context.Prototype, "Field test", "Two field teams complete a supervised usability session.", 28, MilestoneStatus.Planned, null);

        AddMilestone(context.ClientOnboarding, "Environment ready", "Client staging tenant, DNS and SSO are verified.", 3, MilestoneStatus.InProgress, null);
        AddMilestone(context.ClientOnboarding, "Kickoff complete", "Joint kickoff workshop is complete and actions are assigned.", 8, MilestoneStatus.Planned, null);

        AddMilestone(context.Legacy, "Data archive", "Customer data is archived for the retention period.", -200, MilestoneStatus.Completed, 200);
        AddMilestone(context.Legacy, "Portal shutdown", "The legacy portal is fully retired and redirects are monitored.", -200, MilestoneStatus.Completed, 200);

        // Custom fields -------------------------------------------------
        var environment = AddCustomField(
            context.Atlas, null, "Environment", CustomFieldType.Select,
            """["Production","Staging","Development"]""");
        var storyPoints = AddCustomField(
            context.Atlas, context.Website, "Story Points", CustomFieldType.Number, null);
        var legalReview = AddCustomField(
            context.Atlas, null, "Needs Legal Review", CustomFieldType.Boolean, null);
        var researchPhase = AddCustomField(
            context.Orbit, context.Prototype, "Research Phase", CustomFieldType.Select,
            """["Discovery","Prototype","Validation"]""");
        var contractType = AddCustomField(
            context.Nova, context.ClientOnboarding, "Contract Type", CustomFieldType.Select,
            """["Fixed price","Time and materials"]""");

        AddCustomFieldValue(environment, context.Tasks["website.navigation"], selected: "Production");
        AddCustomFieldValue(environment, context.Tasks["website.pricing"], selected: "Staging");
        AddCustomFieldValue(environment, context.Tasks["website.launch"], selected: "Production");
        AddCustomFieldValue(environment, context.Tasks["mobile.sync"], selected: "Development");
        AddCustomFieldValue(environment, context.Tasks["access.service"], selected: "Production");

        AddCustomFieldValue(storyPoints, context.Tasks["website.navigation"], number: 8);
        AddCustomFieldValue(storyPoints, context.Tasks["website.pricing"], number: 5);
        AddCustomFieldValue(storyPoints, context.Tasks["website.launch"], number: 13);

        AddCustomFieldValue(legalReview, context.Tasks["campaign.video"], boolean: true);
        AddCustomFieldValue(legalReview, context.Tasks["mobile.sync"], boolean: true);
        AddCustomFieldValue(legalReview, context.Tasks["website.navigation"], boolean: false);

        AddCustomFieldValue(researchPhase, context.Tasks["prototype.capture"], selected: "Prototype");
        AddCustomFieldValue(contractType, context.Tasks["client.staging"], selected: "Fixed price");

        // Automation rules ----------------------------------------------
        AddAutomationRule(
            context.Atlas, context.Owner, "Auto-assign critical tasks",
            "TaskCreated",
            """{"priority":"Critical","workspace":"Atlas Studio"}""",
            """{"assignTo":"demo.owner@taskflow.local","notify":true}""",
            enabled: true, executionCount: 14, lastExecutedDaysAgo: 2, createdDaysAgo: 140);

        AddAutomationRule(
            context.Atlas, context.Admin, "Notify admins when work is blocked",
            "TaskStatusChanged",
            """{"status":"Blocked"}""",
            """{"notifyWorkspaceRole":"Admin","message":"A task is blocked"}""",
            enabled: true, executionCount: 5, lastExecutedDaysAgo: 1, createdDaysAgo: 80);

        AddAutomationRule(
            context.Orbit, context.Owner, "Weekly stale-task digest",
            "Schedule",
            """{"cron":"0 8 * * 1","staleDays":7}""",
            """{"digest":"stale-tasks","channel":"email"}""",
            enabled: false, executionCount: 0, lastExecutedDaysAgo: null, createdDaysAgo: 60);

        AddAutomationRule(
            context.Nova, context.Admin, "Client onboarding reminder",
            "ProjectCreated",
            """{"projectPrefix":"Client"}""",
            """{"notifyRole":"Admin","createChecklist":"onboarding"}""",
            enabled: true, executionCount: 2, lastExecutedDaysAgo: 6, createdDaysAgo: 35);

        // Saved filters -------------------------------------------------
        AddSavedFilter(
            context.Member, context.Atlas, null,
            "My high-priority work",
            "Tasks assigned to me with High or Critical priority.",
            """{"assignee":"me","priority":["High","Critical"],"archived":false}""",
            isDefault: true, isShared: false, createdDaysAgo: 75);

        AddSavedFilter(
            context.Admin, context.Atlas, context.Website,
            "Website blockers",
            "Blocked website work that needs an owner decision.",
            """{"project":"Website Revamp","status":"Blocked"}""",
            isDefault: false, isShared: true, createdDaysAgo: 40);

        AddSavedFilter(
            context.Owner, context.Orbit, context.VendorRollout,
            "Vendor work due this week",
            "Active vendor tasks due in the next seven days.",
            """{"project":"Vendor Rollout","dueWithinDays":7}""",
            isDefault: true, isShared: true, createdDaysAgo: 30);

        AddSavedFilter(
            context.Viewer, context.Nova, context.ClientOnboarding,
            "Nova onboarding",
            "Every onboarding task in the Nova client workspace.",
            """{"project":"Client Onboarding","includeArchived":false}""",
            isDefault: false, isShared: false, createdDaysAgo: 12);

        // Saved views ---------------------------------------------------
        AddSavedView(
            context.Owner, context.Atlas, context.Website,
            "Website delivery board", SavedViewType.Board,
            """{"groupBy":"column","showAssignees":true,"showPriority":true}""",
            isDefault: true, isShared: true, createdDaysAgo: 120);

        AddSavedView(
            context.Member, context.Atlas, null,
            "My project list", SavedViewType.List,
            """{"groupBy":"project","filter":"assigned-to-me"}""",
            isDefault: true, isShared: false, createdDaysAgo: 70);

        AddSavedView(
            context.Admin, context.Orbit, null,
            "Orbit roadmap", SavedViewType.Gantt,
            """{"range":"quarter","showDependencies":true}""",
            isDefault: false, isShared: true, createdDaysAgo: 55);

        AddSavedView(
            context.Viewer, context.Nova, context.ClientOnboarding,
            "Onboarding calendar", SavedViewType.Calendar,
            """{"range":"month","showDueDates":true}""",
            isDefault: true, isShared: false, createdDaysAgo: 20);

        // AI analysis ---------------------------------------------------
        var completedSession = new AIAnalysisSession
        {
            Id = Guid.NewGuid(),
            WorkspaceId = context.Atlas.Id,
            RequestedByUserId = context.Owner.Id,
            Status = AIAnalysisStatus.Completed,
            ModelProvider = "OpenAI",
            ModelName = "gpt-4.1",
            InputSummary = "Prioritise active Atlas work for the next two weeks.",
            ResultSummary = "Three tasks should move ahead of the current plan.",
            StartedAt = _now.AddDays(-3).AddMinutes(-4),
            CompletedAt = _now.AddDays(-3),
            CreatedAt = _now.AddDays(-3).AddMinutes(-5)
        };
        _db.AIAnalysisSessions.Add(completedSession);
        _result.Add("AIAnalysisSession");

        AddAnalysisItem(completedSession, context.Tasks["website.navigation"], TaskPriority.Critical, 92, "Customer-facing launch blocker with a hard deadline.", 1, "High");
        AddAnalysisItem(completedSession, context.Tasks["website.accessibility"], TaskPriority.High, 78, "Accessibility gaps create launch and compliance risk.", 2, "Medium");
        AddAnalysisItem(completedSession, context.Tasks["mobile.sync"], TaskPriority.High, 74, "Offline edits can lose data if the queue is not finished.", 3, "Medium");

        var processingSession = new AIAnalysisSession
        {
            Id = Guid.NewGuid(),
            WorkspaceId = context.Orbit.Id,
            RequestedByUserId = context.Admin.Id,
            Status = AIAnalysisStatus.Processing,
            ModelProvider = "Azure OpenAI",
            ModelName = "gpt-4.1-mini",
            InputSummary = "Review vendor rollout sequencing.",
            StartedAt = _now.AddHours(-2),
            CreatedAt = _now.AddHours(-2)
        };
        _db.AIAnalysisSessions.Add(processingSession);
        _result.Add("AIAnalysisSession");

        var failedSession = new AIAnalysisSession
        {
            Id = Guid.NewGuid(),
            WorkspaceId = context.Atlas.Id,
            RequestedByUserId = context.Member.Id,
            Status = AIAnalysisStatus.Failed,
            ModelProvider = "OpenAI",
            ModelName = "gpt-4.1",
            InputSummary = "Summarise campaign blockers.",
            ErrorMessage = "The model provider timed out after 30 seconds.",
            StartedAt = _now.AddDays(-1).AddMinutes(-2),
            CompletedAt = _now.AddDays(-1),
            CreatedAt = _now.AddDays(-1).AddMinutes(-2)
        };
        _db.AIAnalysisSessions.Add(failedSession);
        _result.Add("AIAnalysisSession");

        AddRecommendation(
            context.Tasks["website.navigation"], context.Member, TaskPriority.Critical, 92,
            "Navigation is on the critical path for launch and is currently understaffed.",
            1, "OpenAI", "gpt-4.1", approvedBy: context.Owner, approvedDaysAgo: 1);
        AddRecommendation(
            context.Tasks["mobile.sync"], context.Admin, TaskPriority.Critical, 88,
            "Offline sync carries the highest technical risk in the mobile plan.",
            1, "OpenAI", "gpt-4.1", approvedBy: null, approvedDaysAgo: null);
        AddRecommendation(
            context.Tasks["access.service"], context.Owner, TaskPriority.Critical, 90,
            "Stale service credentials are the largest open security exposure.",
            1, "Azure OpenAI", "gpt-4.1-mini", approvedBy: context.Owner, approvedDaysAgo: null);
        AddRecommendation(
            context.Tasks["prototype.capture"], context.Admin, TaskPriority.High, 70,
            "Finishing the capture prototype unlocks the planned field session.",
            2, "Azure OpenAI", "gpt-4.1-mini", approvedBy: null, approvedDaysAgo: null);
    }

    // ------------------------------------------------------------------
    // Planning helpers
    // ------------------------------------------------------------------

    private void AddMilestone(
        Project project,
        string title,
        string description,
        int? dueInDays,
        MilestoneStatus status,
        int? completedDaysAgo)
    {
        _db.ProjectMilestones.Add(new ProjectMilestone
        {
            Id = Guid.NewGuid(),
            ProjectId = project.Id,
            Title = title,
            Description = description,
            DueDate = dueInDays.HasValue ? _now.Date.AddDays(dueInDays.Value) : null,
            Status = status,
            CompletedAt = completedDaysAgo.HasValue
                ? _now.AddDays(-completedDaysAgo.Value)
                : null,
            CreatedAt = _now.AddDays(-90),
            UpdatedAt = completedDaysAgo.HasValue
                ? _now.AddDays(-completedDaysAgo.Value)
                : _now.AddDays(-2)
        });

        _result.Add("ProjectMilestone");
    }

    private CustomFieldDefinition AddCustomField(
        Workspace workspace,
        Project? project,
        string name,
        CustomFieldType fieldType,
        string? optionsJson)
    {
        var definition = new CustomFieldDefinition
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspace.Id,
            ProjectId = project?.Id,
            Name = name,
            FieldType = fieldType,
            OptionsJson = optionsJson,
            CreatedAt = _now.AddDays(-120),
            UpdatedAt = _now.AddDays(-10)
        };

        _db.CustomFieldDefinitions.Add(definition);
        _result.Add("CustomFieldDefinition");
        return definition;
    }

    private void AddCustomFieldValue(
        CustomFieldDefinition definition,
        TaskEntity task,
        string? text = null,
        decimal? number = null,
        DateTime? date = null,
        bool? boolean = null,
        string? selected = null)
    {
        _db.CustomFieldValues.Add(new CustomFieldValue
        {
            Id = Guid.NewGuid(),
            CustomFieldDefinitionId = definition.Id,
            TaskId = task.Id,
            TextValue = text,
            NumberValue = number,
            DateValue = date,
            BooleanValue = boolean,
            SelectedValue = selected,
            CreatedAt = _now.AddDays(-30),
            UpdatedAt = _now.AddDays(-1)
        });

        _result.Add("CustomFieldValue");
    }

    private void AddAutomationRule(
        Workspace workspace,
        ApplicationUser creator,
        string name,
        string triggerType,
        string conditionsJson,
        string actionsJson,
        bool enabled,
        int executionCount,
        int? lastExecutedDaysAgo,
        int createdDaysAgo)
    {
        _db.AutomationRules.Add(new AutomationRule
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspace.Id,
            CreatedByUserId = creator.Id,
            Name = name,
            Description = $"{name} (seeded demo automation).",
            TriggerType = triggerType,
            ConditionsJson = conditionsJson,
            ActionsJson = actionsJson,
            IsEnabled = enabled,
            ExecutionCount = executionCount,
            LastExecutedAt = lastExecutedDaysAgo.HasValue
                ? _now.AddDays(-lastExecutedDaysAgo.Value)
                : null,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            UpdatedAt = _now.AddDays(-Math.Max(1, createdDaysAgo - 2))
        });

        _result.Add("AutomationRule");
    }

    private void AddSavedFilter(
        ApplicationUser user,
        Workspace workspace,
        Project? project,
        string name,
        string description,
        string filterJson,
        bool isDefault,
        bool isShared,
        int createdDaysAgo)
    {
        _db.SavedFilters.Add(new SavedFilter
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            WorkspaceId = workspace.Id,
            ProjectId = project?.Id,
            Name = name,
            Description = description,
            FilterDefinitionJson = filterJson,
            IsDefault = isDefault,
            IsShared = isShared,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            UpdatedAt = _now.AddDays(-Math.Max(1, createdDaysAgo - 2))
        });

        _result.Add("SavedFilter");
    }

    private void AddSavedView(
        ApplicationUser user,
        Workspace workspace,
        Project? project,
        string name,
        SavedViewType viewType,
        string configurationJson,
        bool isDefault,
        bool isShared,
        int createdDaysAgo)
    {
        _db.SavedViews.Add(new SavedView
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            WorkspaceId = workspace.Id,
            ProjectId = project?.Id,
            Name = name,
            Description = $"{viewType} view for {name}.",
            ViewType = viewType,
            ConfigurationJson = configurationJson,
            IsDefault = isDefault,
            IsShared = isShared,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            UpdatedAt = _now.AddDays(-Math.Max(1, createdDaysAgo - 2))
        });

        _result.Add("SavedView");
    }

    private void AddAnalysisItem(
        AIAnalysisSession session,
        TaskEntity task,
        TaskPriority priority,
        int score,
        string explanation,
        int recommendedOrder,
        string riskLevel)
    {
        _db.AIAnalysisItems.Add(new AIAnalysisItem
        {
            Id = Guid.NewGuid(),
            AIAnalysisSessionId = session.Id,
            TaskId = task.Id,
            SuggestedPriority = priority,
            PriorityScore = score,
            Explanation = explanation,
            RecommendedOrder = recommendedOrder,
            RiskLevel = riskLevel,
            CreatedAt = session.CreatedAt.AddMinutes(1)
        });

        _result.Add("AIAnalysisItem");
    }

    private void AddRecommendation(
        TaskEntity task,
        ApplicationUser requestedBy,
        TaskPriority priority,
        int score,
        string explanation,
        int recommendedOrder,
        string provider,
        string model,
        ApplicationUser? approvedBy,
        int? approvedDaysAgo)
    {
        _db.TaskAIRecommendations.Add(new TaskAIRecommendation
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            RequestedByUserId = requestedBy.Id,
            SuggestedPriority = priority,
            PriorityScore = score,
            Explanation = explanation,
            RecommendedOrder = recommendedOrder,
            ModelProvider = provider,
            ModelName = model,
            IsApproved = approvedBy is not null ? true : null,
            ApprovedByUserId = approvedBy?.Id,
            ApprovedAt = approvedDaysAgo.HasValue ? _now.AddDays(-approvedDaysAgo.Value) : null,
            CreatedAt = _now.AddDays(-4)
        });

        _result.Add("TaskAIRecommendation");
    }
}
