using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Data.Seed;

/// <summary>
/// Startup-driven, transactional demo data initializer.
///
/// The seeder is intentionally independent from the web layer: it can be run
/// from application startup, a console host or an integration fixture. All
/// domain objects are created through their normal entity model; no domain or
/// persistence configuration is changed to accommodate demo data.
///
/// Two modes are supported:
/// <list type="bullet">
/// <item><c>ResetDemoData</c>: drops and recreates the database with the
/// current migrations, then inserts a complete demo dataset.</item>
/// <item><c>SeedDemoData</c>: inserts a complete demo dataset only when the
/// core collaboration tables are still empty. Existing data is never
/// modified.</item>
/// </list>
/// </summary>
public sealed partial class TaskFlowDemoDataSeeder
{
    public const string DefaultPassword = "Demo1234!";

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger<TaskFlowDemoDataSeeder> _logger;

    private readonly Dictionary<Guid, int> _nextTaskPosition = new();

    private DemoDataOptions _options = new();
    private DemoDataSeedResult _result = new();
    private DateTime _now;

    public TaskFlowDemoDataSeeder(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        ILogger<TaskFlowDemoDataSeeder> logger)
    {
        _db = db;
        _userManager = userManager;
        _logger = logger;
    }

    public async Task<DemoDataSeedResult> SeedAsync(
        DemoDataOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
        _result = new DemoDataSeedResult();
        _now = DateTime.UtcNow;
        _nextTaskPosition.Clear();

        if (options.ResetDemoData)
        {
            _logger.LogWarning(
                "Demo data reset requested. Recreating database '{Database}' from migrations.",
                _db.Database.GetDbConnection().Database);

            await _db.Database.EnsureDeletedAsync(cancellationToken);
            await _db.Database.MigrateAsync(cancellationToken);
            _result.DatabaseReset = true;
        }
        else if (await HasCoreDataAsync(cancellationToken))
        {
            _result.Skipped = true;
            _logger.LogInformation(
                "Demo data seeding skipped because the core tables already contain data.");
            return _result;
        }

        await using var transaction =
            await _db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var context = await SeedOrganizationAsync(cancellationToken);

            SeedBoardsAndColumns(context);
            SeedTasks(context);
            SeedCollaboration(context);
            SeedPlanning(context);
            SeedEngagement(context);

            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        _logger.LogInformation(
            "Demo data seed completed for database '{Database}'. {Summary}",
            _db.Database.GetDbConnection().Database,
            _result.Summary);

        return _result;
    }

    private async Task<bool> HasCoreDataAsync(CancellationToken cancellationToken)
    {
        return await _db.Workspaces.AnyAsync(cancellationToken)
            || await _db.Teams.AnyAsync(cancellationToken)
            || await _db.Projects.AnyAsync(cancellationToken)
            || await _db.Boards.AnyAsync(cancellationToken)
            || await _db.Tasks.AnyAsync(cancellationToken);
    }

    // ------------------------------------------------------------------
    // Identity and organization
    // ------------------------------------------------------------------

    private async Task<SeedContext> SeedOrganizationAsync(CancellationToken cancellationToken)
    {
        var owner = await EnsureUserAsync(
            "demo.owner@taskflow.local", "Dana", "Whitfield", 240, cancellationToken);
        var admin = await EnsureUserAsync(
            "demo.admin@taskflow.local", "Avery", "Chen", 235, cancellationToken);
        var member = await EnsureUserAsync(
            "demo.member@taskflow.local", "Morgan", "Reyes", 210, cancellationToken);
        var viewer = await EnsureUserAsync(
            "demo.viewer@taskflow.local", "Vic", "Patel", 180, cancellationToken);
        var invitee = await EnsureUserAsync(
            "demo.invitee@taskflow.local", "Taylor", "Brooks", 10, cancellationToken);

        var atlas = AddWorkspace(
            "Atlas Studio",
            "Product delivery workspace for the flagship web and mobile platform.",
            -180,
            null);
        var orbit = AddWorkspace(
            "Orbit Labs",
            "Research and operations workspace exploring new markets and vendors.",
            -120,
            null);
        var nova = AddWorkspace(
            "Nova Partners",
            "Client-facing workspace with tightly controlled membership.",
            -45,
            null);

        // Atlas keeps one member of every workspace role.
        AddWorkspaceMember(atlas, owner, WorkspaceRole.Owner, 180);
        AddWorkspaceMember(atlas, admin, WorkspaceRole.Admin, 178);
        AddWorkspaceMember(atlas, member, WorkspaceRole.Member, 170);
        AddWorkspaceMember(atlas, viewer, WorkspaceRole.Viewer, 160);

        // Orbit deliberately swaps the Member/Viewer roles.
        AddWorkspaceMember(orbit, owner, WorkspaceRole.Owner, 120);
        AddWorkspaceMember(orbit, admin, WorkspaceRole.Admin, 118);
        AddWorkspaceMember(orbit, member, WorkspaceRole.Viewer, 110);
        AddWorkspaceMember(orbit, viewer, WorkspaceRole.Member, 100);

        // Nova is reserved for an admin pair; the viewer has a pending invitation.
        AddWorkspaceMember(nova, owner, WorkspaceRole.Owner, 45);
        AddWorkspaceMember(nova, admin, WorkspaceRole.Admin, 40);

        var platform = AddTeam(
            atlas, "Platform", "Core product engineering and design.", false, 175);
        var growth = AddTeam(
            atlas, "Growth", "Acquisition, campaigns and lifecycle messaging.", false, 150);
        var security = AddTeam(
            atlas, "Security", "Restricted security response and access reviews.", true, 90);

        var operations = AddTeam(
            orbit, "Operations", "Vendor management and internal operations.", false, 118);
        var research = AddTeam(
            orbit, "Research", "Private product research and prototype lab.", true, 100);

        var clientDelivery = AddTeam(
            nova, "Client Delivery", "Dedicated delivery squad for Nova clients.", false, 44);

        AddTeamMember(platform, owner, TeamRole.Lead, 175);
        AddTeamMember(platform, admin, TeamRole.Member, 174);
        AddTeamMember(platform, member, TeamRole.Member, 168);
        AddTeamMember(platform, viewer, TeamRole.Viewer, 158);

        AddTeamMember(growth, owner, TeamRole.Lead, 150);
        AddTeamMember(growth, admin, TeamRole.Member, 148);
        AddTeamMember(growth, member, TeamRole.Member, 140);

        AddTeamMember(security, owner, TeamRole.Lead, 90);
        AddTeamMember(security, admin, TeamRole.Member, 88);

        AddTeamMember(operations, owner, TeamRole.Lead, 118);
        AddTeamMember(operations, admin, TeamRole.Member, 116);
        AddTeamMember(operations, member, TeamRole.Member, 109);
        AddTeamMember(operations, viewer, TeamRole.Member, 99);

        AddTeamMember(research, owner, TeamRole.Lead, 100);
        AddTeamMember(research, admin, TeamRole.Member, 98);

        AddTeamMember(clientDelivery, owner, TeamRole.Lead, 44);
        AddTeamMember(clientDelivery, admin, TeamRole.Member, 42);

        var website = AddProject(
            platform,
            "Website Revamp",
            "Rebuild the public marketing site around a faster, accessible experience.",
            ProjectStatus.Active,
            170,
            -60,
            30);
        var mobile = AddProject(
            platform,
            "Mobile App",
            "Private initiative to validate and ship the first mobile release.",
            ProjectStatus.Planned,
            150,
            10,
            120,
            isPrivate: true);
        var campaign = AddProject(
            growth,
            "Q1 Campaign",
            "Cross-channel campaign for the first-quarter product launch.",
            ProjectStatus.OnHold,
            120,
            -30,
            15);
        var accessReview = AddProject(
            security,
            "Access Review",
            "Quarterly review of privileged access and contractor accounts.",
            ProjectStatus.Active,
            80,
            -20,
            10,
            isPrivate: true);
        var vendorRollout = AddProject(
            operations,
            "Vendor Rollout",
            "Introduce two logistics partners and retire the manual intake process.",
            ProjectStatus.Active,
            110,
            -25,
            40);
        var hiring = AddProject(
            operations,
            "Hiring Plan",
            "Plan and open the next round of engineering hires.",
            ProjectStatus.Planned,
            90,
            5,
            75);
        var prototype = AddProject(
            research,
            "Prototype Lab",
            "Private sensor and data-capture prototype for field research.",
            ProjectStatus.Active,
            95,
            -15,
            60,
            isPrivate: true);
        var clientOnboarding = AddProject(
            clientDelivery,
            "Client Onboarding",
            "Onboard the first Nova client onto the managed delivery platform.",
            ProjectStatus.Active,
            40,
            -10,
            45);
        var legacy = AddProject(
            platform,
            "Legacy Portal",
            "Retired customer portal retained for audit and redirects.",
            ProjectStatus.Completed,
            300,
            -300,
            -200,
            archived: true);

        AddProjectMember(website, owner, ProjectRole.Manager, 170);
        AddProjectMember(website, admin, ProjectRole.Member, 168);
        AddProjectMember(website, member, ProjectRole.Member, 160);
        AddProjectMember(website, viewer, ProjectRole.Viewer, 150);

        AddProjectMember(mobile, owner, ProjectRole.Manager, 150);
        AddProjectMember(mobile, admin, ProjectRole.Member, 148);

        AddProjectMember(campaign, owner, ProjectRole.Manager, 120);
        AddProjectMember(campaign, admin, ProjectRole.Member, 118);
        AddProjectMember(campaign, member, ProjectRole.Member, 110);

        AddProjectMember(accessReview, owner, ProjectRole.Manager, 80);
        AddProjectMember(accessReview, admin, ProjectRole.Member, 78);

        AddProjectMember(vendorRollout, owner, ProjectRole.Manager, 110);
        AddProjectMember(vendorRollout, admin, ProjectRole.Member, 108);
        AddProjectMember(vendorRollout, member, ProjectRole.Member, 100);
        AddProjectMember(vendorRollout, viewer, ProjectRole.Viewer, 95);

        AddProjectMember(hiring, owner, ProjectRole.Manager, 90);
        AddProjectMember(hiring, member, ProjectRole.Viewer, 80);

        AddProjectMember(prototype, owner, ProjectRole.Manager, 95);
        AddProjectMember(prototype, admin, ProjectRole.Member, 93);

        AddProjectMember(clientOnboarding, owner, ProjectRole.Manager, 40);
        AddProjectMember(clientOnboarding, admin, ProjectRole.Member, 38);

        AddProjectMember(legacy, owner, ProjectRole.Manager, 300);
        AddProjectMember(legacy, admin, ProjectRole.Viewer, 290);

        return new SeedContext
        {
            Now = _now,
            Owner = owner,
            Admin = admin,
            Member = member,
            Viewer = viewer,
            Invitee = invitee,
            Atlas = atlas,
            Orbit = orbit,
            Nova = nova,
            Platform = platform,
            Growth = growth,
            Security = security,
            Operations = operations,
            Research = research,
            ClientDelivery = clientDelivery,
            Website = website,
            Mobile = mobile,
            Campaign = campaign,
            AccessReview = accessReview,
            VendorRollout = vendorRollout,
            Hiring = hiring,
            Prototype = prototype,
            ClientOnboarding = clientOnboarding,
            Legacy = legacy
        };
    }

    private async Task<ApplicationUser> EnsureUserAsync(
        string email,
        string firstName,
        string lastName,
        int createdDaysAgo,
        CancellationToken cancellationToken)
    {
        var existing = await _userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            return existing;
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FirstName = firstName,
            LastName = lastName,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            IsActive = true
        };

        var password = string.IsNullOrWhiteSpace(_options.Password)
            ? DefaultPassword
            : _options.Password;

        var created = await _userManager.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            throw new InvalidOperationException(
                $"Demo account '{email}' could not be created: " +
                string.Join("; ", created.Errors.Select(error => error.Description)));
        }

        _result.Add("User");
        return user;
    }

    private Workspace AddWorkspace(
        string name,
        string description,
        int createdDaysAgo,
        string? logoUrl)
    {
        var workspace = new Workspace
        {
            Name = name,
            Description = description,
            LogoUrl = logoUrl,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            UpdatedAt = _now.AddDays(-Math.Max(1, createdDaysAgo - 5)),
            IsArchived = false
        };

        _db.Workspaces.Add(workspace);
        _result.Add("Workspace");
        return workspace;
    }

    private void AddWorkspaceMember(
        Workspace workspace,
        ApplicationUser user,
        WorkspaceRole role,
        int joinedDaysAgo)
    {
        _db.WorkspaceMembers.Add(new WorkspaceMember
        {
            WorkspaceId = workspace.Id,
            UserId = user.Id,
            Role = role,
            JoinedAt = _now.AddDays(-joinedDaysAgo),
            IsActive = true
        });

        _result.Add("WorkspaceMember");
    }

    private Team AddTeam(
        Workspace workspace,
        string name,
        string description,
        bool isPrivate,
        int createdDaysAgo)
    {
        var team = new Team
        {
            WorkspaceId = workspace.Id,
            Name = name,
            Description = description,
            IsPrivate = isPrivate,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            UpdatedAt = _now.AddDays(-Math.Max(1, createdDaysAgo - 4)),
            IsArchived = false
        };

        _db.Teams.Add(team);
        _result.Add("Team");
        return team;
    }

    private void AddTeamMember(
        Team team,
        ApplicationUser user,
        TeamRole role,
        int joinedDaysAgo)
    {
        _db.TeamMembers.Add(new TeamMember
        {
            TeamId = team.Id,
            UserId = user.Id,
            Role = role,
            JoinedAt = _now.AddDays(-joinedDaysAgo),
            IsActive = true
        });

        _result.Add("TeamMember");
    }

    private Project AddProject(
        Team team,
        string name,
        string description,
        ProjectStatus status,
        int createdDaysAgo,
        int? startInDays,
        int? endInDays,
        bool isPrivate = false,
        bool archived = false)
    {
        var project = new Project
        {
            TeamId = team.Id,
            Name = name,
            Description = description,
            Status = status,
            IsPrivate = isPrivate,
            IsArchived = archived,
            StartDate = startInDays.HasValue ? _now.Date.AddDays(startInDays.Value) : null,
            EndDate = endInDays.HasValue ? _now.Date.AddDays(endInDays.Value) : null,
            CreatedAt = _now.AddDays(-createdDaysAgo),
            UpdatedAt = _now.AddDays(-Math.Max(1, createdDaysAgo - 6))
        };

        _db.Projects.Add(project);
        _result.Add("Project");
        return project;
    }

    private void AddProjectMember(
        Project project,
        ApplicationUser user,
        ProjectRole role,
        int joinedDaysAgo)
    {
        _db.ProjectMembers.Add(new ProjectMember
        {
            ProjectId = project.Id,
            UserId = user.Id,
            Role = role,
            JoinedAt = _now.AddDays(-joinedDaysAgo),
            IsActive = true
        });

        _result.Add("ProjectMember");
    }
}
