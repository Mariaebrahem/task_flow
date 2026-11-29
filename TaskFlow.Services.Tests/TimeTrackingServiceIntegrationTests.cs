using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Tasks.Models;
using TaskFlow.Services.Tasks.TimeTracking;
using AsyncTask = System.Threading.Tasks.Task;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Services.Tests;

internal sealed class ManualClock : TimeProvider
{
    private DateTimeOffset now;

    public ManualClock(DateTimeOffset start) => now = start;

    public override DateTimeOffset GetUtcNow() => now;

    public void Advance(TimeSpan by) => now = now.Add(by);
}

[Collection(SqlServerIntegrationCollection.Name)]
public sealed class TimeTrackingServiceIntegrationTests
{
    private readonly SqlServerIntegrationFixture fixture;

    public TimeTrackingServiceIntegrationTests(SqlServerIntegrationFixture fixture)
    {
        this.fixture = fixture;
    }

    // ---------------- Timer ----------------

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask WritersCanStartAndStopWithExactDuration() => RunAsync(async s =>
    {
        foreach (var userId in new[] { s.MemberId, s.ManagerId, s.AdminId })
        {
            var start = await s.NewService().StartTimerAsync(s.TaskId, userId);
            Assert.True(start.Succeeded, start.ErrorMessage);

            s.Clock.Advance(TimeSpan.FromMinutes(30));

            var stop = await s.NewService().StopTimerAsync(s.TaskId, userId);
            Assert.True(stop.Succeeded, stop.ErrorMessage);
        }

        var entries = await s.EntriesAsync();
        Assert.Equal(3, entries.Count);
        Assert.All(entries, e => Assert.Equal(30, e.DurationMinutes));
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask ViewersOutsidersAndInactiveCannotTrack() => RunAsync(async s =>
    {
        Assert.Equal(TaskFailureReason.Forbidden,
            (await s.NewService().StartTimerAsync(s.TaskId, s.ViewerId)).Reason);

        foreach (var userId in new[] { s.OutsiderId, s.InactiveId, s.StrangerId })
            Assert.Equal(TaskFailureReason.NotFound,
                (await s.NewService().StartTimerAsync(s.TaskId, userId)).Reason);

        Assert.Equal(0, await s.TimerCountAsync());
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask PauseAndResumeExcludePausedTime() => RunAsync(async s =>
    {
        await s.NewService().StartTimerAsync(s.TaskId, s.MemberId);
        s.Clock.Advance(TimeSpan.FromMinutes(10));

        Assert.True((await s.NewService().PauseTimerAsync(s.TaskId, s.MemberId)).Succeeded);
        Assert.Equal(TaskFailureReason.Invalid,
            (await s.NewService().PauseTimerAsync(s.TaskId, s.MemberId)).Reason);

        s.Clock.Advance(TimeSpan.FromMinutes(20));

        Assert.True((await s.NewService().ResumeTimerAsync(s.TaskId, s.MemberId)).Succeeded);
        Assert.Equal(TaskFailureReason.Invalid,
            (await s.NewService().ResumeTimerAsync(s.TaskId, s.MemberId)).Reason);

        s.Clock.Advance(TimeSpan.FromMinutes(5));

        Assert.True((await s.NewService().StopTimerAsync(s.TaskId, s.MemberId)).Succeeded);

        Assert.Equal(15, Assert.Single(await s.EntriesAsync()).DurationMinutes);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask StoppingWhilePausedCountsOnlyUntilThePause() => RunAsync(async s =>
    {
        await s.NewService().StartTimerAsync(s.TaskId, s.MemberId);
        s.Clock.Advance(TimeSpan.FromMinutes(12));
        await s.NewService().PauseTimerAsync(s.TaskId, s.MemberId);
        s.Clock.Advance(TimeSpan.FromHours(3));

        await s.NewService().StopTimerAsync(s.TaskId, s.MemberId);

        Assert.Equal(12, Assert.Single(await s.EntriesAsync()).DurationMinutes);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask UnderAMinuteIsDiscardedWithANotice() => RunAsync(async s =>
    {
        await s.NewService().StartTimerAsync(s.TaskId, s.MemberId);
        s.Clock.Advance(TimeSpan.FromSeconds(40));

        var stop = await s.NewService().StopTimerAsync(s.TaskId, s.MemberId);

        Assert.True(stop.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(stop.Notice));
        Assert.Empty(await s.EntriesAsync());
        Assert.Equal(0, await s.ActiveTimerCountAsync());
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask OnlyOneActiveTimerPerPerson() => RunAsync(async s =>
    {
        await s.NewService().StartTimerAsync(s.TaskId, s.MemberId);

        var same = await s.NewService().StartTimerAsync(s.TaskId, s.MemberId);
        Assert.Equal(TaskFailureReason.Invalid, same.Reason);

        s.Clock.Advance(TimeSpan.FromMinutes(20));

        var other = await s.NewService().StartTimerAsync(s.SecondTaskId, s.MemberId);
        Assert.True(other.Succeeded, other.ErrorMessage);
        Assert.False(string.IsNullOrWhiteSpace(other.Notice));

        var entry = Assert.Single(await s.EntriesAsync());
        Assert.Equal(20, entry.DurationMinutes);
        Assert.Equal(s.TaskId, entry.TaskId);
        Assert.Equal(1, await s.ActiveTimerCountAsync());

        var mine = await s.NewService().GetMyActiveTimerAsync(s.MemberId);
        Assert.Equal(s.SecondTaskId, mine!.TaskId);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask ATimerLeftRunningIsStoppedAtTwelveHours() => RunAsync(async s =>
    {
        await s.NewService().StartTimerAsync(s.TaskId, s.MemberId);
        s.Clock.Advance(TimeSpan.FromHours(20));

        Assert.Null(await s.NewService().GetMyActiveTimerAsync(s.MemberId));

        var entry = Assert.Single(await s.EntriesAsync());
        Assert.Equal(720, entry.DurationMinutes);
        Assert.Equal(0, await s.ActiveTimerCountAsync());
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask OneUserCannotTouchAnothersTimer() => RunAsync(async s =>
    {
        await s.NewService().StartTimerAsync(s.TaskId, s.MemberId);

        var stop = await s.NewService().StopTimerAsync(s.TaskId, s.ManagerId);
        Assert.Equal(TaskFailureReason.Invalid, stop.Reason);
        Assert.Equal(1, await s.ActiveTimerCountAsync());
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask ArchivedTasksAreReadOnlyForTime() => RunAsync(async s =>
    {
        await s.ArchiveTaskAsync();

        Assert.Equal(TaskFailureReason.Forbidden,
            (await s.NewService().StartTimerAsync(s.TaskId, s.ManagerId)).Reason);
        Assert.Equal(TaskFailureReason.Forbidden,
            (await s.NewService().AddEntryAsync(s.TaskId, s.ManagerId, s.Clock.GetUtcNow().UtcDateTime, 30, null)).Reason);
    });

    // ---------------- Manual entries ----------------

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask ManualEntryRulesAreEnforced() => RunAsync(async s =>
    {
        var today = s.Clock.GetUtcNow().UtcDateTime;

        Assert.True((await s.NewService().AddEntryAsync(s.TaskId, s.MemberId, today, 45, "  work  ")).Succeeded);
        Assert.True((await s.NewService().AddEntryAsync(s.TaskId, s.MemberId, today, 1440, null)).Succeeded);

        foreach (var bad in new[] { 0, -5, 1441 })
            Assert.Equal(TaskFailureReason.Invalid,
                (await s.NewService().AddEntryAsync(s.TaskId, s.MemberId, today, bad, null)).Reason);

        Assert.Equal(TaskFailureReason.Invalid,
            (await s.NewService().AddEntryAsync(s.TaskId, s.MemberId, today.AddDays(1), 30, null)).Reason);
        Assert.Equal(TaskFailureReason.Invalid,
            (await s.NewService().AddEntryAsync(s.TaskId, s.MemberId, today, 30, new string('d', 1001))).Reason);

        Assert.Equal(TaskFailureReason.Forbidden,
            (await s.NewService().AddEntryAsync(s.TaskId, s.ViewerId, today, 30, null)).Reason);
        Assert.Equal(TaskFailureReason.NotFound,
            (await s.NewService().AddEntryAsync(s.TaskId, s.StrangerId, today, 30, null)).Reason);

        var entries = await s.EntriesAsync();
        Assert.Equal(2, entries.Count);
        Assert.Equal("work", entries.Single(e => e.DurationMinutes == 45).Description);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask EditIsForTheAuthorAndDeleteForAuthorOrManager() => RunAsync(async s =>
    {
        var today = s.Clock.GetUtcNow().UtcDateTime;

        await s.NewService().AddEntryAsync(s.TaskId, s.MemberId, today, 30, null);
        var id = (await s.EntriesAsync())[0].Id;

        Assert.True((await s.NewService().UpdateEntryAsync(s.TaskId, id, s.MemberId, today, 50, "edited")).Succeeded);
        Assert.Equal(50, (await s.EntriesAsync())[0].DurationMinutes);

        foreach (var userId in new[] { s.ManagerId, s.AdminId, s.ViewerId })
            Assert.Equal(TaskFailureReason.Forbidden,
                (await s.NewService().UpdateEntryAsync(s.TaskId, id, userId, today, 99, null)).Reason);

        Assert.Equal(TaskFailureReason.Forbidden,
            (await s.NewService().DeleteEntryAsync(s.TaskId, id, s.OtherMemberId)).Reason);
        Assert.Equal(TaskFailureReason.Forbidden,
            (await s.NewService().DeleteEntryAsync(s.TaskId, id, s.ViewerId)).Reason);
        Assert.Equal(TaskFailureReason.NotFound,
            (await s.NewService().DeleteEntryAsync(s.TaskId, id, s.StrangerId)).Reason);

        Assert.True((await s.NewService().DeleteEntryAsync(s.TaskId, id, s.ManagerId)).Succeeded);
        Assert.Empty(await s.EntriesAsync());

        await s.NewService().AddEntryAsync(s.TaskId, s.MemberId, today, 30, null);
        var own = (await s.EntriesAsync())[0].Id;
        Assert.True((await s.NewService().DeleteEntryAsync(s.TaskId, own, s.MemberId)).Succeeded);
    });

    // ---------------- Reading ----------------

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask EstimateVersusActualAndFlags() => RunAsync(async s =>
    {
        var today = s.Clock.GetUtcNow().UtcDateTime;

        await s.NewService().AddEntryAsync(s.TaskId, s.MemberId, today, 60, null);

        var d = await s.NewService().GetTaskTimeAsync(s.TaskId, s.ViewerId);
        Assert.Equal(60, d!.LoggedMinutes);
        Assert.Equal(120, d.EstimatedMinutes);
        Assert.Equal(60, d.RemainingMinutes);
        Assert.Equal(50, d.Percent);
        Assert.False(d.OverEstimate);
        Assert.False(d.CanTrack);
        Assert.All(d.Entries, e => { Assert.False(e.CanEdit); Assert.False(e.CanDelete); });

        await s.NewService().AddEntryAsync(s.TaskId, s.ManagerId, today, 90, null);

        var over = await s.NewService().GetTaskTimeAsync(s.TaskId, s.ManagerId);
        Assert.Equal(150, over!.LoggedMinutes);
        Assert.Equal(0, over.RemainingMinutes);
        Assert.Equal(100, over.Percent);
        Assert.True(over.OverEstimate);
        Assert.True(over.CanTrack);

        foreach (var userId in new[] { s.OutsiderId, s.InactiveId, s.StrangerId })
            Assert.Null(await s.NewService().GetTaskTimeAsync(s.TaskId, userId));
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask NoEstimateGivesNullFigures() => RunAsync(async s =>
    {
        var d = await s.NewService().GetTaskTimeAsync(s.SecondTaskId, s.ManagerId);

        Assert.Equal(0, d!.LoggedMinutes);
        Assert.Null(d.EstimatedMinutes);
        Assert.Null(d.RemainingMinutes);
        Assert.Null(d.Percent);
        Assert.False(d.OverEstimate);
    });

    // ---------------- Plumbing ----------------

    private async AsyncTask RunAsync(Func<TimeScenario, AsyncTask> test)
    {
        await using var connection = fixture.CreateConnection();
        await connection.OpenAsync();

        var transaction = await connection.BeginTransactionAsync();
        Exception? originalException = null;

        try
        {
            await using var scenario = await TimeScenario.CreateAsync(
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

    private sealed class TimeScenario : IAsyncDisposable
    {
        private readonly SqlServerIntegrationFixture fixture;
        private readonly SqlConnection connection;
        private readonly DbTransaction transaction;
        private readonly List<ApplicationDbContext> contexts = new();

        private TimeScenario(
            SqlServerIntegrationFixture fixture,
            SqlConnection connection,
            DbTransaction transaction)
        {
            this.fixture = fixture;
            this.connection = connection;
            this.transaction = transaction;
        }

        public ManualClock Clock { get; } =
            new(new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero));

        public string ManagerId { get; } = NewUserId("manager");
        public string MemberId { get; } = NewUserId("member");
        public string OtherMemberId { get; } = NewUserId("other");
        public string ViewerId { get; } = NewUserId("viewer");
        public string InactiveId { get; } = NewUserId("inactive");
        public string AdminId { get; } = NewUserId("admin");
        public string OutsiderId { get; } = NewUserId("outsider");
        public string StrangerId { get; } = NewUserId("stranger");

        public Guid TaskId { get; } = Guid.NewGuid();        // estimate 120
        public Guid SecondTaskId { get; } = Guid.NewGuid();  // no estimate

        public static async System.Threading.Tasks.Task<TimeScenario> CreateAsync(
            SqlServerIntegrationFixture fixture,
            SqlConnection connection,
            DbTransaction transaction)
        {
            var scenario = new TimeScenario(fixture, connection, transaction);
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

        public TimeTrackingService NewService() => new(NewContext(), Clock);

        public async System.Threading.Tasks.Task<List<TimeEntry>> EntriesAsync() =>
            await NewContext().TimeEntries.AsNoTracking()
                .Where(e => e.TaskId == TaskId || e.TaskId == SecondTaskId)
                .OrderBy(e => e.CreatedAt).ToListAsync();

        public async System.Threading.Tasks.Task<int> TimerCountAsync() =>
            await NewContext().TaskTimers.CountAsync(
                t => t.TaskId == TaskId || t.TaskId == SecondTaskId);

        public async System.Threading.Tasks.Task<int> ActiveTimerCountAsync() =>
            await NewContext().TaskTimers.CountAsync(
                t => t.IsActive && (t.TaskId == TaskId || t.TaskId == SecondTaskId));

        public async AsyncTask ArchiveTaskAsync()
        {
            var context = NewContext();
            var task = await context.Tasks.SingleAsync(t => t.Id == TaskId);
            task.IsArchived = true;
            await context.SaveChangesAsync();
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
            var teamId = Guid.NewGuid();
            var otherTeamId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            var otherProjectId = Guid.NewGuid();
            var boardId = Guid.NewGuid();
            var otherBoardId = Guid.NewGuid();
            var columnId = Guid.NewGuid();
            var otherColumnId = Guid.NewGuid();

            context.AddRange(
                User(ManagerId), User(MemberId), User(OtherMemberId), User(ViewerId),
                User(InactiveId), User(AdminId), User(OutsiderId), User(StrangerId),

                new Workspace { Id = workspaceId, Name = "Time workspace" },
                new Team { Id = teamId, WorkspaceId = workspaceId, Name = "Team A" },
                new Team { Id = otherTeamId, WorkspaceId = workspaceId, Name = "Team B" },

                new Project { Id = projectId, TeamId = teamId, Name = "Project A", Status = ProjectStatus.Active },
                new Project { Id = otherProjectId, TeamId = otherTeamId, Name = "Project B", Status = ProjectStatus.Active },

                new Board { Id = boardId, ProjectId = projectId, Name = "Board A", IsDefault = true },
                new Board { Id = otherBoardId, ProjectId = otherProjectId, Name = "Board B", IsDefault = true },

                new BoardColumn { Id = columnId, BoardId = boardId, Name = "To Do", Position = 1, IsDefault = true },
                new BoardColumn { Id = otherColumnId, BoardId = otherBoardId, Name = "To Do", Position = 1, IsDefault = true },

                new WorkspaceMember { WorkspaceId = workspaceId, UserId = AdminId, Role = WorkspaceRole.Admin },

                Membership(projectId, ManagerId, ProjectRole.Manager, true),
                Membership(projectId, MemberId, ProjectRole.Member, true),
                Membership(projectId, OtherMemberId, ProjectRole.Member, true),
                Membership(projectId, ViewerId, ProjectRole.Viewer, true),
                Membership(projectId, InactiveId, ProjectRole.Member, false),
                Membership(otherProjectId, OutsiderId, ProjectRole.Manager, true),

                new TaskEntity
                {
                    Id = TaskId,
                    BoardColumnId = columnId,
                    CreatedByUserId = ManagerId,
                    Title = "Task A",
                    Priority = TaskPriority.Medium,
                    EstimatedMinutes = 120,
                    Position = 1
                },
                new TaskEntity
                {
                    Id = SecondTaskId,
                    BoardColumnId = columnId,
                    CreatedByUserId = ManagerId,
                    Title = "Task A2",
                    Priority = TaskPriority.Medium,
                    Position = 2
                });

            await context.SaveChangesAsync();
        }

        private static string NewUserId(string label) => $"tm-{label}-{Guid.NewGuid():N}";

        private static ApplicationUser User(string id) => new()
        {
            Id = id,
            UserName = $"{id}@taskflow.test",
            NormalizedUserName = $"{id}@taskflow.test".ToUpperInvariant(),
            Email = $"{id}@taskflow.test",
            NormalizedEmail = $"{id}@taskflow.test".ToUpperInvariant(),
            FirstName = "Time",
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