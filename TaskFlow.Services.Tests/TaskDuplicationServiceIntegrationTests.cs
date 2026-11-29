using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Tasks.Duplication;
using TaskFlow.Services.Tasks.Models;
using AsyncTask = System.Threading.Tasks.Task;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Services.Tests;

[Collection(SqlServerIntegrationCollection.Name)]
public sealed class TaskDuplicationServiceIntegrationTests
{
    private readonly SqlServerIntegrationFixture fixture;

    public TaskDuplicationServiceIntegrationTests(SqlServerIntegrationFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask WritersCanDuplicateViewersAndOutsidersCannot() => RunAsync(async s =>
    {
        foreach (var userId in new[] { s.MemberId, s.ManagerId, s.AdminId })
        {
            var r = await s.NewService().DuplicateAsync(s.TaskId, userId);
            Assert.True(r.Succeeded, r.ErrorMessage);
            Assert.NotNull(r.NewTaskId);
        }

        var viewer = await s.NewService().DuplicateAsync(s.TaskId, s.ViewerId);
        Assert.Equal(TaskFailureReason.Forbidden, viewer.Reason);

        foreach (var userId in new[] { s.OutsiderId, s.InactiveId, s.StrangerId })
        {
            var r = await s.NewService().DuplicateAsync(s.TaskId, userId);
            Assert.Equal(TaskFailureReason.NotFound, r.Reason);
        }

        Assert.Equal(1 + 3, await s.CountTasksAsync());
        Assert.Equal(NotFoundReason, (await s.NewService().DuplicateAsync(Guid.NewGuid(), s.ManagerId)).Reason);
    });

    private const TaskFailureReason NotFoundReason = TaskFailureReason.NotFound;

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask CopyHasNewIdPrefixedTitleAndSamePlainFields() => RunAsync(async s =>
    {
        var r = await s.NewService().DuplicateAsync(s.TaskId, s.MemberId);
        Assert.True(r.Succeeded, r.ErrorMessage);

        var copy = await s.LoadTaskAsync(r.NewTaskId!.Value);
        var original = await s.LoadTaskAsync(s.TaskId);

        Assert.NotEqual(s.TaskId, copy.Id);
        Assert.Equal("Copy of Original", copy.Title);
        Assert.Equal(original.Description, copy.Description);
        Assert.Equal(original.Priority, copy.Priority);
        Assert.Equal(original.EstimatedMinutes, copy.EstimatedMinutes);
        Assert.Equal(original.BoardColumnId, copy.BoardColumnId);
        Assert.Equal(s.MemberId, copy.CreatedByUserId);
        Assert.Equal(original.Position + 1, copy.Position);
        Assert.Equal("Original", original.Title);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask LongTitlesAreCutToTwoHundred() => RunAsync(async s =>
    {
        await s.SetTitleAsync(new string('x', 200));

        var r = await s.NewService().DuplicateAsync(s.TaskId, s.ManagerId);

        Assert.Equal(200, (await s.LoadTaskAsync(r.NewTaskId!.Value)).Title.Length);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask LabelsChecklistAndSubtasksAreCopiedUncompleted() => RunAsync(async s =>
    {
        await s.SeedRelatedAsync();

        var r = await s.NewService().DuplicateAsync(s.TaskId, s.ManagerId);
        Assert.True(r.Succeeded, r.ErrorMessage);
        var id = r.NewTaskId!.Value;

        Assert.Equal(1, await s.CountLabelsOnAsync(id));

        var checklist = await s.ChecklistOfAsync(id);
        Assert.Equal(new[] { "Check 0", "Check 1" }, checklist.Select(c => c.Title).ToArray());
        Assert.Equal(new[] { 0, 1 }, checklist.Select(c => c.Position).ToArray());
        Assert.All(checklist, c => Assert.False(c.IsCompleted));

        var subs = await s.SubtasksOfAsync(id);
        Assert.Equal(new[] { "Sub 0", "Sub 1" }, subs.Select(x => x.Title).ToArray());
        Assert.All(subs, x => Assert.False(x.IsCompleted));
        Assert.Equal("Sub desc", subs[0].Description);

        // The original keeps its own (completed) items untouched.
        Assert.True((await s.ChecklistOfAsync(s.TaskId))[0].IsCompleted);
        Assert.Equal(2, (await s.ChecklistOfAsync(s.TaskId)).Count);
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask CommentsAssigneesAndTimeAreNotCopied() => RunAsync(async s =>
    {
        await s.SeedHistoryAsync();

        var r = await s.NewService().DuplicateAsync(s.TaskId, s.ManagerId);
        var id = r.NewTaskId!.Value;

        Assert.Equal(0, await s.CountCommentsAsync(id));
        Assert.Equal(0, await s.CountAssigneesAsync(id));
        Assert.Equal(0, await s.CountTimeEntriesAsync(id));

        Assert.Equal(1, await s.CountCommentsAsync(s.TaskId));
        Assert.Equal(1, await s.CountAssigneesAsync(s.TaskId));
    });

    [Fact]
    [Trait("Category", "Integration")]
    public AsyncTask ArchivedTasksCannotBeDuplicated() => RunAsync(async s =>
    {
        await s.ArchiveTaskAsync();

        var r = await s.NewService().DuplicateAsync(s.TaskId, s.ManagerId);

        Assert.Equal(TaskFailureReason.Forbidden, r.Reason);
        Assert.Equal(1, await s.CountTasksAsync());
    });

    // ---------------- Plumbing ----------------

    private async AsyncTask RunAsync(Func<DupScenario, AsyncTask> test)
    {
        await using var connection = fixture.CreateConnection();
        await connection.OpenAsync();

        var transaction = await connection.BeginTransactionAsync();
        Exception? originalException = null;

        try
        {
            await using var scenario = await DupScenario.CreateAsync(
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

    private sealed class DupScenario : IAsyncDisposable
    {
        private readonly SqlServerIntegrationFixture fixture;
        private readonly SqlConnection connection;
        private readonly DbTransaction transaction;
        private readonly List<ApplicationDbContext> contexts = new();

        private Guid workspaceId;
        private Guid columnId;

        private DupScenario(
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

        public Guid TaskId { get; } = Guid.NewGuid();

        public static async System.Threading.Tasks.Task<DupScenario> CreateAsync(
            SqlServerIntegrationFixture fixture,
            SqlConnection connection,
            DbTransaction transaction)
        {
            var scenario = new DupScenario(fixture, connection, transaction);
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

        public TaskDuplicationService NewService() => new(NewContext());

        public async System.Threading.Tasks.Task<int> CountTasksAsync() =>
            await NewContext().Tasks.CountAsync(t => t.BoardColumnId == columnId);

        public async System.Threading.Tasks.Task<TaskEntity> LoadTaskAsync(Guid id) =>
            await NewContext().Tasks.AsNoTracking().SingleAsync(t => t.Id == id);

        public async System.Threading.Tasks.Task<int> CountLabelsOnAsync(Guid id) =>
            await NewContext().TaskLabels.CountAsync(tl => tl.TaskId == id);

        public async System.Threading.Tasks.Task<List<ChecklistItem>> ChecklistOfAsync(Guid id) =>
            await NewContext().ChecklistItems.AsNoTracking()
                .Where(i => i.TaskId == id).OrderBy(i => i.Position).ToListAsync();

        public async System.Threading.Tasks.Task<List<Subtask>> SubtasksOfAsync(Guid id) =>
            await NewContext().Subtasks.AsNoTracking()
                .Where(i => i.TaskId == id).OrderBy(i => i.Position).ToListAsync();

        public async System.Threading.Tasks.Task<int> CountCommentsAsync(Guid id) =>
            await NewContext().TaskComments.CountAsync(c => c.TaskId == id);

        public async System.Threading.Tasks.Task<int> CountAssigneesAsync(Guid id) =>
            await NewContext().TaskAssignees.CountAsync(a => a.TaskId == id);

        public async System.Threading.Tasks.Task<int> CountTimeEntriesAsync(Guid id) =>
            await NewContext().TimeEntries.CountAsync(e => e.TaskId == id);

        public async AsyncTask SetTitleAsync(string title)
        {
            var context = NewContext();
            var task = await context.Tasks.SingleAsync(t => t.Id == TaskId);
            task.Title = title;
            await context.SaveChangesAsync();
        }

        public async AsyncTask ArchiveTaskAsync()
        {
            var context = NewContext();
            var task = await context.Tasks.SingleAsync(t => t.Id == TaskId);
            task.IsArchived = true;
            await context.SaveChangesAsync();
        }

        public async AsyncTask SeedRelatedAsync()
        {
            var context = NewContext();
            var labelId = Guid.NewGuid();

            context.Labels.Add(new Label
            {
                Id = labelId,
                WorkspaceId = workspaceId,
                Name = "Bug",
                Color = "#FF0000",
                CreatedAt = DateTime.UtcNow
            });
            context.TaskLabels.Add(new TaskLabel
            {
                Id = Guid.NewGuid(),
                TaskId = TaskId,
                LabelId = labelId,
                AssignedAt = DateTime.UtcNow
            });

            for (var i = 0; i < 2; i++)
            {
                context.ChecklistItems.Add(new ChecklistItem
                {
                    TaskId = TaskId,
                    Title = $"Check {i}",
                    Position = i,
                    IsCompleted = true,
                    CompletedAt = DateTime.UtcNow
                });
                context.Subtasks.Add(new Subtask
                {
                    Id = Guid.NewGuid(),
                    TaskId = TaskId,
                    Title = $"Sub {i}",
                    Description = i == 0 ? "Sub desc" : null,
                    Position = i,
                    IsCompleted = true,
                    CreatedAt = DateTime.UtcNow
                });
            }

            await context.SaveChangesAsync();
        }

        public async AsyncTask SeedHistoryAsync()
        {
            var context = NewContext();

            context.TaskComments.Add(new TaskComment
            {
                Id = Guid.NewGuid(),
                TaskId = TaskId,
                UserId = MemberId,
                Content = "A comment",
                CreatedAt = DateTime.UtcNow
            });
            context.TaskAssignees.Add(new TaskAssignee
            {
                TaskId = TaskId,
                UserId = MemberId,
                AssignedAt = DateTime.UtcNow,
                AssignedByUserId = ManagerId
            });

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

            workspaceId = Guid.NewGuid();
            columnId = Guid.NewGuid();
            var teamId = Guid.NewGuid();
            var otherTeamId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            var otherProjectId = Guid.NewGuid();
            var boardId = Guid.NewGuid();
            var otherBoardId = Guid.NewGuid();
            var otherColumnId = Guid.NewGuid();

            context.AddRange(
                User(ManagerId), User(MemberId), User(ViewerId), User(InactiveId),
                User(AdminId), User(OutsiderId), User(StrangerId),

                new Workspace { Id = workspaceId, Name = "Dup workspace" },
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
                Membership(projectId, ViewerId, ProjectRole.Viewer, true),
                Membership(projectId, InactiveId, ProjectRole.Member, false),
                Membership(otherProjectId, OutsiderId, ProjectRole.Manager, true),

                new TaskEntity
                {
                    Id = TaskId,
                    BoardColumnId = columnId,
                    CreatedByUserId = ManagerId,
                    Title = "Original",
                    Description = "Some description",
                    Priority = TaskPriority.High,
                    EstimatedMinutes = 90,
                    Position = 1
                });

            await context.SaveChangesAsync();
        }

        private static string NewUserId(string label) => $"dup-{label}-{Guid.NewGuid():N}";

        private static ApplicationUser User(string id) => new()
        {
            Id = id,
            UserName = $"{id}@taskflow.test",
            NormalizedUserName = $"{id}@taskflow.test".ToUpperInvariant(),
            Email = $"{id}@taskflow.test",
            NormalizedEmail = $"{id}@taskflow.test".ToUpperInvariant(),
            FirstName = "Dup",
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