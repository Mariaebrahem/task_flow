using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Tasks.Search;
using AsyncTask = System.Threading.Tasks.Task;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Services.Tests;

[Collection(SqlServerIntegrationCollection.Name)]
public sealed class TaskSearchServiceIntegrationTests
{
    private readonly SqlServerIntegrationFixture fixture;

    public TaskSearchServiceIntegrationTests(SqlServerIntegrationFixture fixture)
    {
        this.fixture = fixture;
    }

    private static TaskSearchFilter All() => new() { State = StateFilter.All };

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask BoardListOnlyShowsItsOwnTasksAndColumns() => RunAsync(async s =>
    {
        var db = s.NewContext();
        var board = new Board { Id = Guid.NewGuid(), ProjectId = s.ProjectId, Name = "Empty board" };
        db.Boards.Add(board);
        await db.SaveChangesAsync();

        var service = s.NewService();
        var empty = await service.SearchAsync(s.ProjectId, s.ManagerId, All(), board.Id);
        Assert.NotNull(empty);
        Assert.Empty(empty.Rows);
        Assert.Empty(empty.Columns);
        Assert.Equal(0, empty.TotalCount);

        var existingId = await db.BoardColumns.Where(c => c.Id == s.TodoColumnId)
            .Select(c => c.BoardId).SingleAsync();
        var existing = await service.SearchAsync(s.ProjectId, s.ManagerId, All(), existingId);
        Assert.Equal(5, existing!.TotalCount);
        Assert.Equal(2, existing.Columns.Count);
        Assert.Null(await service.SearchAsync(s.ProjectId, s.OutsiderId, All(), existingId));
        var foreignId = await db.Boards.Where(b => b.ProjectId == s.OtherProjectId).Select(b => b.Id).SingleAsync();
        Assert.Null(await service.SearchAsync(s.ProjectId, s.ManagerId, All(), foreignId));
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask OnlyPeopleWhoCanReadTheProjectGetResults() => RunAsync(async s =>
    {
        foreach (var userId in new[] { s.ViewerId, s.MemberId, s.ManagerId, s.AdminId })
        {
            var r = await s.NewService().SearchAsync(s.ProjectId, userId, All());
            Assert.NotNull(r);
            Assert.Equal(5, r.TotalCount);
        }

        foreach (var userId in new[] { s.OutsiderId, s.InactiveId, s.StrangerId })
            Assert.Null(await s.NewService().SearchAsync(s.ProjectId, userId, All()));
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask NeverLeaksTasksFromAnotherProject() => RunAsync(async s =>
    {
        var r = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, Text = "Foreign" });

        Assert.Equal(0, r!.TotalCount);

        var other = await s.NewService().SearchAsync(s.OtherProjectId, s.ManagerId, All());
        Assert.Null(other);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask TextSearchIsCaseInsensitiveOnTitleAndDescription() => RunAsync(async s =>
    {
        var title = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, Text = "alpha" });
        Assert.Equal("Alpha", Assert.Single(title!.Rows).Title);

        var desc = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, Text = "SECRETWORD" });
        Assert.Equal("Bravo", Assert.Single(desc!.Rows).Title);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask PriorityAndLabelAndColumnFilters() => RunAsync(async s =>
    {
        var p = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, Priority = TaskPriority.Critical });
        Assert.Equal("Alpha", Assert.Single(p!.Rows).Title);

        var l = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, LabelId = s.LabelId });
        Assert.Equal("Charlie", Assert.Single(l!.Rows).Title);

        var c = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, ColumnId = s.DoneColumnId });
        Assert.Equal("Echo", Assert.Single(c!.Rows).Title);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask AssigneeFilters() => RunAsync(async s =>
    {
        var me = await s.NewService().SearchAsync(s.ProjectId, s.MemberId,
            new TaskSearchFilter { State = StateFilter.All, Assignee = AssigneeMode.Me });
        Assert.Equal("Alpha", Assert.Single(me!.Rows).Title);

        var person = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter
            {
                State = StateFilter.All,
                Assignee = AssigneeMode.Person,
                AssigneeUserId = s.MemberId
            });
        Assert.Equal("Alpha", Assert.Single(person!.Rows).Title);

        var none = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, Assignee = AssigneeMode.Unassigned });
        Assert.Equal(4, none!.TotalCount);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask StateAndDueFilters() => RunAsync(async s =>
    {
        var open = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.Open });
        Assert.Equal(4, open!.TotalCount);

        var done = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.Done });
        Assert.Equal("Echo", Assert.Single(done!.Rows).Title);

        var overdue = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, Due = DueFilter.Overdue });
        Assert.Equal("Bravo", Assert.Single(overdue!.Rows).Title);

        var noDate = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, Due = DueFilter.NoDate });
        Assert.Equal(2, noDate!.TotalCount);
        Assert.Equal(new[] { "Alpha", "Echo" },
            noDate.Rows.Select(r => r.Title).OrderBy(x => x).ToArray());
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask FiltersCanBeCombined() => RunAsync(async s =>
    {
        var r = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter
            {
                State = StateFilter.All,
                Priority = TaskPriority.Critical,
                Assignee = AssigneeMode.Me
            });
        Assert.Equal(0, r!.TotalCount);

        var r2 = await s.NewService().SearchAsync(s.ProjectId, s.MemberId,
            new TaskSearchFilter
            {
                State = StateFilter.All,
                Priority = TaskPriority.Critical,
                Assignee = AssigneeMode.Me
            });
        Assert.Equal("Alpha", Assert.Single(r2!.Rows).Title);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask SortingWorksInBothDirections() => RunAsync(async s =>
    {
        var asc = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, Sort = TaskSort.Title });
        Assert.Equal(new[] { "Alpha", "Bravo", "Charlie", "Delta", "Echo" },
            asc!.Rows.Select(r => r.Title).ToArray());

        var desc = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, Sort = TaskSort.Title, Descending = true });
        Assert.Equal(new[] { "Echo", "Delta", "Charlie", "Bravo", "Alpha" },
            desc!.Rows.Select(r => r.Title).ToArray());

        var prio = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, Sort = TaskSort.Priority });
        Assert.Equal("Alpha", prio!.Rows[0].Title);

        var manual = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId, All());
        Assert.Equal(5, manual!.Rows.Count);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask ArchivedTasksAreHiddenAndPagingWorks() => RunAsync(async s =>
    {
        await s.ArchiveAsync("Delta");
        var r = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId, All());
        Assert.Equal(4, r!.TotalCount);
        Assert.DoesNotContain(r.Rows, x => x.Title == "Delta");

        await s.SeedManyAsync(30);
        var p1 = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId, All());
        Assert.Equal(25, p1!.Rows.Count);
        Assert.Equal(34, p1.TotalCount);
        Assert.Equal(2, p1.TotalPages);

        var p2 = await s.NewService().SearchAsync(s.ProjectId, s.ManagerId,
            new TaskSearchFilter { State = StateFilter.All, Page = 2 });
        Assert.Equal(9, p2!.Rows.Count);
    });

    // ---------------- Plumbing ----------------

    private async AsyncTask RunAsync(Func<SearchScenario, AsyncTask> test)
    {
        await using var connection = fixture.CreateConnection();
        await connection.OpenAsync();

        var transaction = await connection.BeginTransactionAsync();
        Exception? originalException = null;

        try
        {
            await using var scenario = await SearchScenario.CreateAsync(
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

    private sealed class SearchScenario : IAsyncDisposable
    {
        private readonly SqlServerIntegrationFixture fixture;
        private readonly SqlConnection connection;
        private readonly DbTransaction transaction;
        private readonly List<ApplicationDbContext> contexts = new();

        private SearchScenario(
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
        public Guid OtherProjectId { get; } = Guid.NewGuid();
        public Guid TodoColumnId { get; } = Guid.NewGuid();
        public Guid DoneColumnId { get; } = Guid.NewGuid();
        public Guid LabelId { get; } = Guid.NewGuid();

        public static async System.Threading.Tasks.Task<SearchScenario> CreateAsync(
            SqlServerIntegrationFixture fixture,
            SqlConnection connection,
            DbTransaction transaction)
        {
            var scenario = new SearchScenario(fixture, connection, transaction);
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

        public TaskSearchService NewService() => new(NewContext());

        public async AsyncTask ArchiveAsync(string title)
        {
            var context = NewContext();
            var task = await context.Tasks.SingleAsync(
                t => t.Title == title && t.BoardColumnId == TodoColumnId);
            task.IsArchived = true;
            await context.SaveChangesAsync();
        }

        public async AsyncTask SeedManyAsync(int count)
        {
            var context = NewContext();
            for (var i = 0; i < count; i++)
            {
                context.Tasks.Add(new TaskEntity
                {
                    Id = Guid.NewGuid(),
                    BoardColumnId = TodoColumnId,
                    CreatedByUserId = ManagerId,
                    Title = $"Bulk {i}",
                    Priority = TaskPriority.Low,
                    Position = 100 + i
                });
            }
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
            var boardId = Guid.NewGuid();
            var otherBoardId = Guid.NewGuid();
            var otherColumnId = Guid.NewGuid();

            var taskA = Guid.NewGuid();
            var taskC = Guid.NewGuid();
            var today = DateTime.UtcNow.Date;

            context.AddRange(
                User(ManagerId), User(MemberId), User(ViewerId), User(InactiveId),
                User(AdminId), User(OutsiderId), User(StrangerId),

                new Workspace { Id = workspaceId, Name = "Search workspace" },
                new Team { Id = teamId, WorkspaceId = workspaceId, Name = "Team A" },
                new Team { Id = otherTeamId, WorkspaceId = workspaceId, Name = "Team B" },

                new Project { Id = ProjectId, TeamId = teamId, Name = "Project A", Status = ProjectStatus.Active },
                new Project { Id = OtherProjectId, TeamId = otherTeamId, Name = "Project B", Status = ProjectStatus.Active },

                new Board { Id = boardId, ProjectId = ProjectId, Name = "Board A", IsDefault = true },
                new Board { Id = otherBoardId, ProjectId = OtherProjectId, Name = "Board B", IsDefault = true },

                new BoardColumn { Id = TodoColumnId, BoardId = boardId, Name = "To Do", Position = 1, IsDefault = true },
                new BoardColumn { Id = DoneColumnId, BoardId = boardId, Name = "Done", Position = 2, IsCompleted = true },
                new BoardColumn { Id = otherColumnId, BoardId = otherBoardId, Name = "To Do", Position = 1, IsDefault = true },

                new WorkspaceMember { WorkspaceId = workspaceId, UserId = AdminId, Role = WorkspaceRole.Admin },

                Membership(ProjectId, ManagerId, ProjectRole.Manager, true),
                Membership(ProjectId, MemberId, ProjectRole.Member, true),
                Membership(ProjectId, ViewerId, ProjectRole.Viewer, true),
                Membership(ProjectId, InactiveId, ProjectRole.Member, false),
                Membership(OtherProjectId, OutsiderId, ProjectRole.Manager, true),

                new Label { Id = LabelId, WorkspaceId = workspaceId, Name = "Bug", Color = "#FF0000", CreatedAt = DateTime.UtcNow },

                Task(taskA, TodoColumnId, "Alpha", null, TaskPriority.Critical, null, 1),
                Task(Guid.NewGuid(), TodoColumnId, "Bravo", "has SecretWord inside", TaskPriority.High, today.AddDays(-3), 2),
                Task(taskC, TodoColumnId, "Charlie", null, TaskPriority.Medium, today.AddDays(2), 3),
                Task(Guid.NewGuid(), TodoColumnId, "Delta", null, TaskPriority.Low, today.AddDays(30), 4),
                Task(Guid.NewGuid(), DoneColumnId, "Echo", null, TaskPriority.Low, null, 1),
                Task(Guid.NewGuid(), otherColumnId, "Foreign", null, TaskPriority.Low, null, 1));

            await context.SaveChangesAsync();

            context.TaskAssignees.Add(new TaskAssignee
            {
                TaskId = taskA,
                UserId = MemberId,
                AssignedAt = DateTime.UtcNow,
                AssignedByUserId = ManagerId
            });
            context.TaskLabels.Add(new TaskLabel
            {
                Id = Guid.NewGuid(),
                TaskId = taskC,
                LabelId = LabelId,
                AssignedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
        }

        private TaskEntity Task(
            Guid id, Guid columnId, string title, string? description,
            TaskPriority priority, DateTime? due, int position) => new()
            {
                Id = id,
                BoardColumnId = columnId,
                CreatedByUserId = ManagerId,
                Title = title,
                Description = description,
                Priority = priority,
                DueDate = due,
                Position = position,
                CreatedAt = DateTime.UtcNow.AddMinutes(position)
            };

        private static string NewUserId(string label) => $"srch-{label}-{Guid.NewGuid():N}";

        private static ApplicationUser User(string id) => new()
        {
            Id = id,
            UserName = $"{id}@taskflow.test",
            NormalizedUserName = $"{id}@taskflow.test".ToUpperInvariant(),
            Email = $"{id}@taskflow.test",
            NormalizedEmail = $"{id}@taskflow.test".ToUpperInvariant(),
            FirstName = "Search",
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
