using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Tasks.Models;
using TaskFlow.Services.Tasks.Search;
using AsyncTask = System.Threading.Tasks.Task;

namespace TaskFlow.Services.Tests;

[Collection(SqlServerIntegrationCollection.Name)]
public sealed class SavedFilterServiceIntegrationTests
{
    private readonly SqlServerIntegrationFixture fixture;

    public SavedFilterServiceIntegrationTests(SqlServerIntegrationFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask OnlyReadersCanSaveAndList() => RunAsync(async s =>
    {
        foreach (var userId in new[] { s.ViewerId, s.MemberId, s.ManagerId, s.AdminId })
        {
            var r = await s.NewService().SaveAsync(
                s.ProjectId, userId, "Mine", new TaskSearchFilter(), false);
            Assert.True(r.Succeeded, r.ErrorMessage);
            Assert.NotNull(await s.NewService().ListAsync(s.ProjectId, userId));
        }

        foreach (var userId in new[] { s.OutsiderId, s.InactiveId, s.StrangerId })
        {
            Assert.Equal(TaskFailureReason.NotFound,
                (await s.NewService().SaveAsync(
                    s.ProjectId, userId, "Nope", new TaskSearchFilter(), false)).Reason);
            Assert.Null(await s.NewService().ListAsync(s.ProjectId, userId));
        }

        Assert.Equal(4, await s.CountAsync());
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask FiltersArePrivateToTheirOwner() => RunAsync(async s =>
    {
        await s.NewService().SaveAsync(s.ProjectId, s.MemberId, "Private", new TaskSearchFilter(), false);
        var id = (await s.NewService().ListAsync(s.ProjectId, s.MemberId))!.Single().Id;

        Assert.Empty((await s.NewService().ListAsync(s.ProjectId, s.ManagerId))!);
        Assert.Null(await s.NewService().GetAsync(s.ProjectId, id, s.ManagerId));
        Assert.Equal(TaskFailureReason.NotFound,
            (await s.NewService().DeleteAsync(s.ProjectId, id, s.ManagerId)).Reason);
        Assert.Equal(TaskFailureReason.NotFound,
            (await s.NewService().SetDefaultAsync(s.ProjectId, id, s.ManagerId, true)).Reason);
        Assert.Equal(1, await s.CountAsync());
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask NameRulesAndReplaceBySameName() => RunAsync(async s =>
    {
        Assert.Equal(TaskFailureReason.Invalid,
            (await s.NewService().SaveAsync(s.ProjectId, s.MemberId, "  ", new TaskSearchFilter(), false)).Reason);
        Assert.Equal(TaskFailureReason.Invalid,
            (await s.NewService().SaveAsync(s.ProjectId, s.MemberId, new string('a', 101), new TaskSearchFilter(), false)).Reason);

        await s.NewService().SaveAsync(s.ProjectId, s.MemberId, "Bugs",
            new TaskSearchFilter { Priority = TaskPriority.High }, false);
        await s.NewService().SaveAsync(s.ProjectId, s.MemberId, "bUGS",
            new TaskSearchFilter { Priority = TaskPriority.Low }, false);

        var list = (await s.NewService().ListAsync(s.ProjectId, s.MemberId))!;
        var only = Assert.Single(list);

        var loaded = await s.NewService().GetAsync(s.ProjectId, only.Id, s.MemberId);
        Assert.Equal(TaskPriority.Low, loaded!.Priority);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask AtMostTwentyFiltersPerProject() => RunAsync(async s =>
    {
        for (var i = 0; i < 20; i++)
            Assert.True((await s.NewService().SaveAsync(
                s.ProjectId, s.MemberId, "F" + i, new TaskSearchFilter(), false)).Succeeded);

        Assert.Equal(TaskFailureReason.Invalid,
            (await s.NewService().SaveAsync(
                s.ProjectId, s.MemberId, "One more", new TaskSearchFilter(), false)).Reason);

        // Replacing an existing one is still fine at the limit.
        Assert.True((await s.NewService().SaveAsync(
            s.ProjectId, s.MemberId, "F3", new TaskSearchFilter(), false)).Succeeded);

        // Another person has their own allowance.
        Assert.True((await s.NewService().SaveAsync(
            s.ProjectId, s.ManagerId, "Mine", new TaskSearchFilter(), false)).Succeeded);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask OnlyOneDefaultAndItRoundTrips() => RunAsync(async s =>
    {
        await s.NewService().SaveAsync(s.ProjectId, s.MemberId, "A",
            new TaskSearchFilter { Text = "alpha", State = StateFilter.All }, true);
        await s.NewService().SaveAsync(s.ProjectId, s.MemberId, "B",
            new TaskSearchFilter { Text = "beta" }, true);

        var list = (await s.NewService().ListAsync(s.ProjectId, s.MemberId))!;
        Assert.Equal("B", Assert.Single(list, f => f.IsDefault).Name);

        var def = await s.NewService().GetDefaultAsync(s.ProjectId, s.MemberId);
        Assert.Equal("beta", def!.Text);

        var a = list.Single(f => f.Name == "A").Id;
        Assert.True((await s.NewService().SetDefaultAsync(s.ProjectId, a, s.MemberId, true)).Succeeded);

        var again = (await s.NewService().ListAsync(s.ProjectId, s.MemberId))!;
        Assert.Equal("A", Assert.Single(again, f => f.IsDefault).Name);
        Assert.Equal(StateFilter.All,
            (await s.NewService().GetDefaultAsync(s.ProjectId, s.MemberId))!.State);

        Assert.True((await s.NewService().SetDefaultAsync(s.ProjectId, a, s.MemberId, false)).Succeeded);
        Assert.Null(await s.NewService().GetDefaultAsync(s.ProjectId, s.MemberId));
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask DeleteRemovesOnlyThatFilter() => RunAsync(async s =>
    {
        await s.NewService().SaveAsync(s.ProjectId, s.MemberId, "A", new TaskSearchFilter(), false);
        await s.NewService().SaveAsync(s.ProjectId, s.MemberId, "B", new TaskSearchFilter(), false);
        var id = (await s.NewService().ListAsync(s.ProjectId, s.MemberId))!.First().Id;

        Assert.True((await s.NewService().DeleteAsync(s.ProjectId, id, s.MemberId)).Succeeded);
        Assert.Single((await s.NewService().ListAsync(s.ProjectId, s.MemberId))!);
        Assert.Equal(TaskFailureReason.NotFound,
            (await s.NewService().DeleteAsync(s.ProjectId, id, s.MemberId)).Reason);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask BadJsonAndForeignIdsAreSanitised() => RunAsync(async s =>
    {
        var bad = await s.InsertRawAsync(s.MemberId, "Bad", "{ not json");
        var empty = await s.NewService().GetAsync(s.ProjectId, bad, s.MemberId);
        Assert.NotNull(empty);
        Assert.Null(empty.Text);
        Assert.Equal(StateFilter.Open, empty.State);

        var json = $"{{\"Assignee\":99,\"Priority\":77,\"Sort\":42," +
                   $"\"LabelId\":\"{s.ForeignLabelId}\",\"ColumnId\":\"{s.ForeignColumnId}\"}}";
        var weird = await s.InsertRawAsync(s.MemberId, "Weird", json);

        var f = await s.NewService().GetAsync(s.ProjectId, weird, s.MemberId);
        Assert.Equal(AssigneeMode.Any, f!.Assignee);
        Assert.Null(f.Priority);
        Assert.Equal(TaskSort.Manual, f.Sort);
        Assert.Null(f.LabelId);
        Assert.Null(f.ColumnId);

        var ownJson = $"{{\"LabelId\":\"{s.LabelId}\",\"ColumnId\":\"{s.ColumnId}\"}}";
        var own = await s.InsertRawAsync(s.MemberId, "Own", ownJson);
        var kept = await s.NewService().GetAsync(s.ProjectId, own, s.MemberId);
        Assert.Equal(s.LabelId, kept!.LabelId);
        Assert.Equal(s.ColumnId, kept.ColumnId);
    });

    // ---------------- Plumbing ----------------

    private async AsyncTask RunAsync(Func<SavedScenario, AsyncTask> test)
    {
        await using var connection = fixture.CreateConnection();
        await connection.OpenAsync();

        var transaction = await connection.BeginTransactionAsync();
        Exception? originalException = null;

        try
        {
            await using var scenario = await SavedScenario.CreateAsync(
                fixture, connection, transaction);

            await test(scenario);
        }
        catch (Exception exception)
        {
            originalException = exception;
            throw;
        }
        finally
        {
            await Stage3TestData.CleanupAsync(transaction, originalException);
        }
    }

    private sealed class SavedScenario : IAsyncDisposable
    {
        private readonly SqlServerIntegrationFixture fixture;
        private readonly SqlConnection connection;
        private readonly DbTransaction transaction;
        private readonly List<ApplicationDbContext> contexts = new();

        private SavedScenario(
            SqlServerIntegrationFixture fixture,
            SqlConnection connection,
            DbTransaction transaction)
        {
            this.fixture = fixture;
            this.connection = connection;
            this.transaction = transaction;
        }

        public string ManagerId { get; } = NewUserId("manager");
        public string MemberId { get; } = NewUserId("member");
        public string ViewerId { get; } = NewUserId("viewer");
        public string InactiveId { get; } = NewUserId("inactive");
        public string AdminId { get; } = NewUserId("admin");
        public string OutsiderId { get; } = NewUserId("outsider");
        public string StrangerId { get; } = NewUserId("stranger");

        public Guid ProjectId { get; } = Guid.NewGuid();
        public Guid ColumnId { get; } = Guid.NewGuid();
        public Guid LabelId { get; } = Guid.NewGuid();
        public Guid ForeignColumnId { get; } = Guid.NewGuid();
        public Guid ForeignLabelId { get; } = Guid.NewGuid();

        public static async System.Threading.Tasks.Task<SavedScenario> CreateAsync(
            SqlServerIntegrationFixture fixture,
            SqlConnection connection,
            DbTransaction transaction)
        {
            var scenario = new SavedScenario(fixture, connection, transaction);
            await scenario.SeedWorldAsync();
            return scenario;
        }

        public ApplicationDbContext NewContext()
        {
            var context = fixture.CreateContext(connection);
            context.Database.UseTransaction(transaction);
            contexts.Add(context);
            return context;
        }

        public SavedFilterService NewService() => new(NewContext());

        public async System.Threading.Tasks.Task<int> CountAsync() =>
            await NewContext().SavedFilters.CountAsync(f => f.ProjectId == ProjectId);

        public async System.Threading.Tasks.Task<Guid> InsertRawAsync(
            string userId, string name, string json)
        {
            var id = Guid.NewGuid();
            var context = NewContext();
            context.SavedFilters.Add(new SavedFilter
            {
                Id = id,
                UserId = userId,
                ProjectId = ProjectId,
                Name = name,
                FilterDefinitionJson = json,
                CreatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
            return id;
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var context in contexts)
                await context.DisposeAsync();
        }

        private async AsyncTask SeedWorldAsync()
        {
            await using var context = fixture.CreateContext(connection);
            context.Database.UseTransaction(transaction);

            var workspaceId = Guid.NewGuid();
            var otherWorkspaceId = Guid.NewGuid();
            var teamId = Guid.NewGuid();
            var otherTeamId = Guid.NewGuid();
            var otherProjectId = Guid.NewGuid();
            var boardId = Guid.NewGuid();
            var otherBoardId = Guid.NewGuid();

            context.AddRange(
                User(ManagerId), User(MemberId), User(ViewerId), User(InactiveId),
                User(AdminId), User(OutsiderId), User(StrangerId),

                new Workspace { Id = workspaceId, Name = "Saved workspace" },
                new Workspace { Id = otherWorkspaceId, Name = "Other saved workspace" },
                new Team { Id = teamId, WorkspaceId = workspaceId, Name = "Team A" },
                new Team { Id = otherTeamId, WorkspaceId = otherWorkspaceId, Name = "Team B" },

                new Project { Id = ProjectId, TeamId = teamId, Name = "Project A", Status = ProjectStatus.Active },
                new Project { Id = otherProjectId, TeamId = otherTeamId, Name = "Project B", Status = ProjectStatus.Active },

                new Board { Id = boardId, ProjectId = ProjectId, Name = "Board A", IsDefault = true },
                new Board { Id = otherBoardId, ProjectId = otherProjectId, Name = "Board B", IsDefault = true },

                new BoardColumn { Id = ColumnId, BoardId = boardId, Name = "To Do", Position = 1, IsDefault = true },
                new BoardColumn { Id = ForeignColumnId, BoardId = otherBoardId, Name = "To Do", Position = 1, IsDefault = true },

                new Label { Id = LabelId, WorkspaceId = workspaceId, Name = "Bug", Color = "#FF0000", CreatedAt = DateTime.UtcNow },
                new Label { Id = ForeignLabelId, WorkspaceId = otherWorkspaceId, Name = "Bug", Color = "#FF0000", CreatedAt = DateTime.UtcNow },

                new WorkspaceMember { WorkspaceId = workspaceId, UserId = AdminId, Role = WorkspaceRole.Admin },

                Membership(ProjectId, ManagerId, ProjectRole.Manager, true),
                Membership(ProjectId, MemberId, ProjectRole.Member, true),
                Membership(ProjectId, ViewerId, ProjectRole.Viewer, true),
                Membership(ProjectId, InactiveId, ProjectRole.Member, false),
                Membership(otherProjectId, OutsiderId, ProjectRole.Manager, true));

            await context.SaveChangesAsync();
        }

        private static string NewUserId(string label) => $"sf-{label}-{Guid.NewGuid():N}";

        private static ApplicationUser User(string id) => new()
        {
            Id = id,
            UserName = $"{id}@taskflow.test",
            NormalizedUserName = $"{id}@taskflow.test".ToUpperInvariant(),
            Email = $"{id}@taskflow.test",
            NormalizedEmail = $"{id}@taskflow.test".ToUpperInvariant(),
            FirstName = "Saved",
            LastName = "Tester"
        };

        private static ProjectMember Membership(
            Guid projectId, string userId, ProjectRole role, bool isActive) => new()
            {
                ProjectId = projectId,
                UserId = userId,
                Role = role,
                IsActive = isActive
            };
    }
}