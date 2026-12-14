using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Data.Seed;

public sealed partial class TaskFlowDemoDataSeeder
{
    private static readonly string[] DefaultColumnNames =
    {
        "Backlog",
        "In Progress",
        "Blocked",
        "In Review",
        "Done"
    };

    private static readonly string[] LaunchColumnNames =
    {
        "Ideas",
        "Validation",
        "Shipped"
    };

    // ------------------------------------------------------------------
    // Boards and columns
    // ------------------------------------------------------------------

    private void SeedBoardsAndColumns(SeedContext context)
    {
        var websiteBoard = AddBoard(context.Website, "Delivery Board", true, 169);
        AddColumns(context, websiteBoard, DefaultColumnNames);

        var launchBoard = AddBoard(context.Website, "Launch Readiness", false, 120);
        AddColumns(context, launchBoard, LaunchColumnNames);

        var mobileBoard = AddBoard(context.Mobile, "Delivery Board", true, 149);
        AddColumns(context, mobileBoard, DefaultColumnNames);

        var campaignBoard = AddBoard(context.Campaign, "Delivery Board", true, 119);
        AddColumns(context, campaignBoard, DefaultColumnNames);

        var accessBoard = AddBoard(context.AccessReview, "Delivery Board", true, 79);
        AddColumns(context, accessBoard, DefaultColumnNames);

        var vendorBoard = AddBoard(context.VendorRollout, "Delivery Board", true, 109);
        AddColumns(context, vendorBoard, DefaultColumnNames);

        var hiringBoard = AddBoard(context.Hiring, "Delivery Board", true, 89);
        AddColumns(context, hiringBoard, DefaultColumnNames);

        var prototypeBoard = AddBoard(context.Prototype, "Delivery Board", true, 94);
        AddColumns(context, prototypeBoard, DefaultColumnNames);

        var clientBoard = AddBoard(context.ClientOnboarding, "Delivery Board", true, 39);
        AddColumns(context, clientBoard, DefaultColumnNames);

        var legacyBoard = AddBoard(context.Legacy, "Delivery Board", true, 299, archived: true);
        AddColumns(context, legacyBoard, DefaultColumnNames);
    }

    private Board AddBoard(
        Project project,
        string name,
        bool isDefault,
        int createdDaysAgo,
        bool archived = false)
    {
        var board = new Board
        {
            ProjectId = project.Id,
            Name = name,
            Description = isDefault
                ? "Primary delivery board for this project."
                : "Supporting board for launch-readiness work.",
            IsDefault = isDefault,
            IsArchived = archived,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            UpdatedAt = _now.AddDays(-Math.Max(1, createdDaysAgo - 3))
        };

        _db.Boards.Add(board);
        _result.Add("Board");
        return board;
    }

    private void AddColumns(
        SeedContext context,
        Board board,
        IReadOnlyList<string> names)
    {
        var columns = new Dictionary<string, BoardColumn>(StringComparer.Ordinal);

        for (var index = 0; index < names.Count; index++)
        {
            var name = names[index];
            var isCompleted = index == names.Count - 1;

            var column = new BoardColumn
            {
                BoardId = board.Id,
                Name = name,
                Description = name switch
                {
                    "Backlog" => "Prioritised work that has not started yet.",
                    "In Progress" => "Work actively being delivered.",
                    "Blocked" => "Work waiting on a dependency or decision.",
                    "In Review" => "Work awaiting review or sign-off.",
                    "Done" => "Completed and verified work.",
                    "Ideas" => "Candidate launch activities.",
                    "Validation" => "Launch checks in progress.",
                    "Shipped" => "Completed launch activities.",
                    _ => null
                },
                Position = index,
                WipLimit = name == "In Progress" ? 5 : name == "Blocked" ? 2 : null,
                IsDefault = index == 0,
                IsCompleted = isCompleted,
                CreatedAt = board.CreatedAt.AddMinutes(index * 5),
                UpdatedAt = board.CreatedAt.AddMinutes(index * 5)
            };

            _db.BoardColumns.Add(column);
            columns[name] = column;
            _result.Add("BoardColumn");
        }

        context.Columns[board.Id] = columns;
    }

    // ------------------------------------------------------------------
    // Tasks
    // ------------------------------------------------------------------

    private void SeedTasks(SeedContext context)
    {
        var websiteBoard = FindBoard(context.Website);
        var launchBoard = FindBoard(context.Website, "Launch Readiness");
        var mobileBoard = FindBoard(context.Mobile);
        var campaignBoard = FindBoard(context.Campaign);
        var accessBoard = FindBoard(context.AccessReview);
        var vendorBoard = FindBoard(context.VendorRollout);
        var hiringBoard = FindBoard(context.Hiring);
        var prototypeBoard = FindBoard(context.Prototype);
        var clientBoard = FindBoard(context.ClientOnboarding);
        var legacyBoard = FindBoard(context.Legacy);

        AddTask(context, "website.discovery", context.Website, websiteBoard, "Backlog",
            "Audit current landing page performance",
            "Capture Core Web Vitals, bundle size and third-party script cost for the current landing page.",
            TaskPriority.High, context.Member, 35, -5, 5, 240);

        AddTask(context, "website.navigation", context.Website, websiteBoard, "In Progress",
            "Rebuild navigation and mega menu",
            "Replace the legacy menu with an accessible, keyboard-friendly navigation component.",
            TaskPriority.Critical, context.Admin, 28, -3, 8, 480);

        AddTask(context, "website.pricing", context.Website, websiteBoard, "In Progress",
            "Implement responsive pricing table",
            "Build the new pricing comparison table with a mobile-friendly stacked layout.",
            TaskPriority.Medium, context.Member, 24, -2, 12, 360);

        AddTask(context, "website.accessibility", context.Website, websiteBoard, "Blocked",
            "Accessibility pass on forms",
            "Resolve focus-order and labelling issues found during the accessibility audit.",
            TaskPriority.High, context.Owner, 20, -1, 6, 300);

        AddTask(context, "website.designreview", context.Website, websiteBoard, "In Review",
            "Design review with stakeholders",
            "Walk stakeholders through the final homepage design and capture sign-off.",
            TaskPriority.Medium, context.Owner, 18, -6, 3, 120);

        AddTask(context, "website.launch", context.Website, websiteBoard, "Done",
            "Launch new homepage",
            "Deploy the redesigned homepage behind the launch flag and verify analytics.",
            TaskPriority.High, context.Owner, 60, -40, -2, 600,
            completed: true, completedDaysAgo: 2);

        AddTask(context, "website.redirects", context.Website, websiteBoard, "Done",
            "Retire legacy redirects",
            "Remove redirect rules that are no longer reached by production traffic.",
            TaskPriority.Low, context.Admin, 90, -70, -5, 180,
            completed: true, completedDaysAgo: 5, archived: true);

        AddTask(context, "website.loadtest", context.Website, launchBoard, "Validation",
            "Load test checkout flow",
            "Simulate launch-day traffic against checkout and confirm the autoscaling policy.",
            TaskPriority.High, context.Admin, 12, 0, 15, 300);

        AddTask(context, "website.announcement", context.Website, launchBoard, "Ideas",
            "Draft launch announcement",
            "Prepare the internal and external announcement copy for review.",
            TaskPriority.Medium, context.Member, 8, 2, 20, 150);

        AddTask(context, "mobile.mvp", context.Mobile, mobileBoard, "Done",
            "Define MVP feature set",
            "Agree the smallest useful mobile release with product and support.",
            TaskPriority.High, context.Owner, 60, -50, -10, 480,
            completed: true, completedDaysAgo: 10);

        AddTask(context, "mobile.sync", context.Mobile, mobileBoard, "In Progress",
            "Prototype offline sync",
            "Validate conflict resolution for tasks edited while the device is offline.",
            TaskPriority.Critical, context.Admin, 30, -5, 14, 600);

        AddTask(context, "mobile.push", context.Mobile, mobileBoard, "In Review",
            "Choose push notification provider",
            "Compare delivery reliability, cost and privacy posture of the shortlisted providers.",
            TaskPriority.Medium, context.Admin, 22, -3, 7, 180);

        AddTask(context, "mobile.threat", context.Mobile, mobileBoard, "Backlog",
            "Threat model authentication",
            "Review token storage, biometric fallback and device revocation flows.",
            TaskPriority.High, context.Owner, 15, 5, 21, 300);

        AddTask(context, "mobile.store", context.Mobile, mobileBoard, "Backlog",
            "Prepare App Store listing",
            "Draft screenshots, description and privacy labels for the first release.",
            TaskPriority.Low, context.Admin, 10, 15, 35, 240);

        AddTask(context, "campaign.message", context.Campaign, campaignBoard, "Done",
            "Finalise campaign message",
            "Lock the core value proposition and supporting proof points.",
            TaskPriority.High, context.Owner, 45, -40, -6, 240,
            completed: true, completedDaysAgo: 6);

        AddTask(context, "campaign.social", context.Campaign, campaignBoard, "In Progress",
            "Book paid social inventory",
            "Reserve impression volume for the launch window across the two primary channels.",
            TaskPriority.High, context.Admin, 30, -5, 4, 180);

        AddTask(context, "campaign.video", context.Campaign, campaignBoard, "Blocked",
            "Produce customer testimonial video",
            "Edit the customer interview into a 60-second launch asset. Waiting on legal approval.",
            TaskPriority.Medium, context.Member, 26, -10, 9, 600);

        AddTask(context, "campaign.utm", context.Campaign, campaignBoard, "In Review",
            "Set up UTM tracking",
            "Apply the campaign taxonomy and verify attribution in the analytics workspace.",
            TaskPriority.Low, context.Admin, 20, -2, 2, 120);

        AddTask(context, "campaign.retro", context.Campaign, campaignBoard, "Backlog",
            "Post-campaign retrospective",
            "Capture channel performance, creative learnings and next-quarter recommendations.",
            TaskPriority.Low, context.Owner, 5, 20, 30, 90);

        AddTask(context, "access.inventory", context.AccessReview, accessBoard, "Done",
            "Inventory privileged accounts",
            "Export every account with administrative rights across production systems.",
            TaskPriority.Critical, context.Owner, 30, -25, -8, 360,
            completed: true, completedDaysAgo: 8);

        AddTask(context, "access.contractors", context.AccessReview, accessBoard, "In Progress",
            "Review contractor access",
            "Confirm each contractor still needs the access granted for their engagement.",
            TaskPriority.High, context.Admin, 20, -10, 5, 300);

        AddTask(context, "access.service", context.AccessReview, accessBoard, "In Progress",
            "Remediate stale service accounts",
            "Disable or rotate credentials for service accounts unused in the last 90 days.",
            TaskPriority.Critical, context.Owner, 18, -8, 10, 420);

        AddTask(context, "access.exceptions", context.AccessReview, accessBoard, "In Review",
            "Document exception approvals",
            "Record the owner, expiry and justification for every approved exception.",
            TaskPriority.Medium, context.Admin, 12, -5, 3, 150);

        AddTask(context, "vendor.shortlist", context.VendorRollout, vendorBoard, "Done",
            "Shortlist logistics vendors",
            "Compare three vendors on coverage, cost and integration effort.",
            TaskPriority.Medium, context.Member, 50, -45, -12, 240,
            completed: true, completedDaysAgo: 12);

        AddTask(context, "vendor.contract", context.VendorRollout, vendorBoard, "In Progress",
            "Negotiate service agreement",
            "Align pricing, termination terms and data-processing obligations.",
            TaskPriority.High, context.Owner, 35, -10, 9, 480);

        AddTask(context, "vendor.pilot", context.VendorRollout, vendorBoard, "Backlog",
            "Pilot onboarding with two vendors",
            "Run a four-week pilot and measure hand-off time against the current baseline.",
            TaskPriority.Medium, context.Admin, 20, 10, 25, 600);

        AddTask(context, "vendor.sla", context.VendorRollout, vendorBoard, "Blocked",
            "Define SLA monitoring dashboard",
            "Agree the metrics and alert thresholds with operations. Blocked on vendor API access.",
            TaskPriority.High, context.Admin, 18, -5, 15, 360);

        AddTask(context, "vendor.sign", context.VendorRollout, vendorBoard, "Backlog",
            "Sign master contract",
            "Obtain final legal and finance approval for the master services agreement.",
            TaskPriority.Critical, context.Owner, 8, 12, 18, 120);

        AddTask(context, "hiring.scorecards", context.Hiring, hiringBoard, "In Review",
            "Write role scorecards",
            "Define interview signals and the evidence expected at each level.",
            TaskPriority.Medium, context.Owner, 25, -8, 6, 240);

        AddTask(context, "hiring.requisition", context.Hiring, hiringBoard, "In Progress",
            "Open senior engineer requisition",
            "Finalise the job description and open the requisition with finance approval.",
            TaskPriority.High, context.Owner, 18, -4, 4, 120);

        AddTask(context, "hiring.panel", context.Hiring, hiringBoard, "Backlog",
            "Schedule interview panel training",
            "Train the panel on structured interviews and scorecard calibration.",
            TaskPriority.Low, context.Member, 10, 8, 20, 90);

        AddTask(context, "prototype.sensors", context.Prototype, prototypeBoard, "Done",
            "Evaluate sensor kit options",
            "Bench-test the three candidate kits for accuracy, battery life and SDK quality.",
            TaskPriority.Medium, context.Owner, 40, -35, -14, 300,
            completed: true, completedDaysAgo: 14);

        AddTask(context, "prototype.capture", context.Prototype, prototypeBoard, "In Progress",
            "Build data capture prototype",
            "Implement the capture loop and local buffering for the field test.",
            TaskPriority.High, context.Admin, 28, -8, 12, 720);

        AddTask(context, "prototype.field", context.Prototype, prototypeBoard, "Backlog",
            "Run field usability session",
            "Observe two field teams using the prototype and record friction points.",
            TaskPriority.Medium, context.Owner, 15, 12, 28, 480);

        AddTask(context, "prototype.findings", context.Prototype, prototypeBoard, "Backlog",
            "Summarise prototype findings",
            "Combine benchmark and field-session results into a recommendation memo.",
            TaskPriority.Low, context.Admin, 6, 30, 40, 180);

        AddTask(context, "client.assets", context.ClientOnboarding, clientBoard, "Done",
            "Collect client brand assets",
            "Receive approved logos, typography and product imagery from the client.",
            TaskPriority.Medium, context.Admin, 30, -25, -5, 120,
            completed: true, completedDaysAgo: 5);

        AddTask(context, "client.staging", context.ClientOnboarding, clientBoard, "In Progress",
            "Configure staging environment",
            "Provision the client staging tenant, domains and single sign-on connection.",
            TaskPriority.Critical, context.Owner, 20, -6, 3, 360);

        AddTask(context, "client.runbook", context.ClientOnboarding, clientBoard, "In Review",
            "Draft onboarding runbook",
            "Document the first-week checklist, escalation paths and support hours.",
            TaskPriority.High, context.Admin, 15, -5, 6, 240);

        AddTask(context, "client.kickoff", context.ClientOnboarding, clientBoard, "Backlog",
            "Schedule kickoff workshop",
            "Agree attendees and the agenda for the joint kickoff workshop.",
            TaskPriority.Medium, context.Owner, 10, 2, 8, 60);

        AddTask(context, "legacy.freeze", context.Legacy, legacyBoard, "Done",
            "Freeze feature development",
            "Communicate the feature freeze and redirect new requests to the new platform.",
            TaskPriority.Medium, context.Owner, 320, -310, -210, 60,
            completed: true, completedDaysAgo: 210);

        AddTask(context, "legacy.export", context.Legacy, legacyBoard, "Done",
            "Export customer data",
            "Export and archive the remaining customer records for the retention period.",
            TaskPriority.High, context.Admin, 300, -260, -205, 480,
            completed: true, completedDaysAgo: 205);

        AddTask(context, "legacy.redirect", context.Legacy, legacyBoard, "Done",
            "Redirect legacy URLs",
            "Map high-traffic legacy URLs to their replacements and monitor 404s.",
            TaskPriority.Medium, context.Owner, 280, -240, -200, 180,
            completed: true, completedDaysAgo: 200);
    }

    private TaskEntity AddTask(
        SeedContext context,
        string key,
        Project project,
        Board board,
        string columnName,
        string title,
        string description,
        TaskPriority priority,
        ApplicationUser creator,
        int createdDaysAgo,
        int? startInDays,
        int? dueInDays,
        int? estimatedMinutes,
        bool completed = false,
        int? completedDaysAgo = null,
        bool archived = false)
    {
        var column = context.Columns[board.Id][columnName];
        var position = _nextTaskPosition.GetValueOrDefault(column.Id);
        _nextTaskPosition[column.Id] = position + 1;

        var createdAt = _now.AddDays(-createdDaysAgo);
        var completedAt = completed
            ? _now.AddDays(-(completedDaysAgo ?? 1))
            : (DateTime?)null;

        var task = new TaskEntity
        {
            BoardColumnId = column.Id,
            CreatedByUserId = creator.Id,
            Title = title,
            Description = description,
            Priority = priority,
            StartDate = startInDays.HasValue ? _now.Date.AddDays(startInDays.Value) : null,
            DueDate = dueInDays.HasValue ? _now.Date.AddDays(dueInDays.Value) : null,
            EstimatedMinutes = estimatedMinutes,
            Position = position,
            CreatedAt = createdAt,
            UpdatedAt = completedAt ?? createdAt.AddDays(1),
            CompletedAt = completedAt,
            IsArchived = archived
        };

        _db.Tasks.Add(task);
        context.AllTasks.Add(task);
        context.Tasks[key] = task;
        _result.Add("Task");

        if (!context.TasksByProject.TryGetValue(project.Id, out var projectTasks))
        {
            projectTasks = new List<TaskEntity>();
            context.TasksByProject[project.Id] = projectTasks;
        }

        projectTasks.Add(task);

        return task;
    }

    private Board FindBoard(Project project, string? name = null)
    {
        // Boards were added to the change tracker in SeedBoardsAndColumns and
        // have not been persisted yet, so query the local collection.
        return _db.Boards.Local.First(board =>
            board.ProjectId == project.Id &&
            (name is null ? board.IsDefault : board.Name == name));
    }
}
