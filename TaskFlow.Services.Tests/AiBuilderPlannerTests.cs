using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using TaskFlow.Services.AiBuilder;
using TaskFlow.Services.AiBuilder.Models;

namespace TaskFlow.Services.Tests;

public sealed class AiBuilderPlannerTests
{
    [Fact]
    public async Task ContinueChatAsync_ParsesGeminiWorkspaceActionFunctionCall()
    {
        const string responseJson = """
            {
              "candidates": [{
                "content": {"parts": [{"functionCall": {
                  "name": "execute_workspace_action",
                  "args": {
                    "assistantReply": "تم إنشاء مساحة العمل.",
                    "actionType": "CreateWorkspaceAndProject",
                    "blueprint": {
                      "workspaceName": "Launch",
                      "teamName": "Launch Team",
                      "projectName": "Launch Plan",
                      "boardName": "Main Board",
                      "members": [],
                      "columns": [],
                      "tasks": [{"title": "Prepare launch", "columnName": "To Do", "priority": "High", "assigneeEmails": []}],
                      "taskUpdates": []
                    }
                  }
                }}]}
              }]
            }
            """;
        var handler = new StubHandler(responseJson);
        var planner = CreatePlanner(handler);

        var result = await planner.ContinueChatAsync(
            Array.Empty<ChatMessageDto>(),
            new WorkspaceAiContextDto(),
            "Create a launch workspace and project with one task.",
            Array.Empty<AiFileAttachmentDto>());

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(WorkspaceAiActionType.CreateWorkspaceAndProject, result.ActionType);
        Assert.Equal("Launch Plan", result.Blueprint?.ProjectName);
        Assert.Single(result.Blueprint!.Tasks);
        Assert.Contains("functionDeclarations", handler.RequestBody);
    }

    [Fact]
    public async Task ContinueChatAsync_ReturnsPlainTextWhenNoActionWasRequested()
    {
        const string responseJson = """
            {"candidates": [{"content": {"parts": [{"text": "أخبرني باسم المشروع الذي تريد إنشاءه."}]}}]}
            """;
        var handler = new StubHandler(responseJson);
        var planner = CreatePlanner(handler);

        var result = await planner.ContinueChatAsync(
            Array.Empty<ChatMessageDto>(),
            new WorkspaceAiContextDto(),
            "Can you help me plan?",
            Array.Empty<AiFileAttachmentDto>());

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Null(result.Blueprint);
        Assert.Equal("أخبرني باسم المشروع الذي تريد إنشاءه.", result.AssistantReply);
        Assert.Contains("Never expose raw GUIDs, IDs", handler.RequestBody);
        Assert.Contains("For pure status questions", handler.RequestBody);
        Assert.Contains("call the tool in this same turn", handler.RequestBody);
        Assert.Contains("If the selected project/board has no tasks", handler.RequestBody);
        Assert.Contains("only for tasks that exist in the selected project", handler.RequestBody);
        Assert.Contains("checklistItems", handler.RequestBody);
        Assert.Contains("add a checklist to a named existing task", handler.RequestBody);
    }

    [Theory]
    [InlineData("", "Fix onboarding")]
    [InlineData("Fix onboarding", "")]
    [InlineData("8afc3d95-8c1f-4452-b101-d25e8bb81ac4", "Fix onboarding")]
    [InlineData("8afc3d95-8c1f-4452-b101-d25e8bb81ac4", "Saturday schedule")]
    public async Task ContinueChatAsync_ResolvesOrPreservesNamedTaskUpdateWhenIdDoesNotResolve(
        string taskId,
        string taskTitle)
    {
        var projectId = Guid.Parse("d60a1f84-c9a8-4984-80a6-640616f20212");
        var boardId = Guid.Parse("aa9c46b8-ad0e-4590-8256-652881591cb8");
        var existingTaskId = Guid.Parse("622d7ab8-07a0-4be2-94f8-2492f73578f8");
        var responseJson = $$$"""
            {
              "candidates": [{
                "content": {"parts": [{"functionCall": {
                  "name": "execute_workspace_action",
                  "args": {
                    "assistantReply": "سأحدث المهمة المطلوبة.",
                    "actionType": "UpdateOrMoveTasks",
                    "blueprint": {
                      "existingProjectId": "{{{projectId}}}",
                      "existingBoardId": "{{{boardId}}}",
                      "projectName": "Onboarding",
                      "columns": [],
                      "tasks": [],
                      "taskUpdates": [{"taskId": "{{{taskId}}}", "taskTitle": "{{{taskTitle}}}", "priority": "High", "checklistItems": ["Buy ingredients", "Prepare meals"], "assigneeEmails": []}]
                    }
                  }
                }}]}
              }]
            }
            """;
        var handler = new StubHandler(responseJson);
        var planner = CreatePlanner(handler);
        var context = new WorkspaceAiContextDto
        {
            Workspaces =
            {
                new ExistingWorkspaceSummaryDto
                {
                    Teams =
                    {
                        new ExistingTeamSummaryDto
                        {
                            Projects =
                            {
                                new ExistingProjectSummaryDto
                                {
                                    ProjectId = projectId,
                                    ProjectName = "Onboarding",
                                    BoardId = boardId,
                                    Boards =
                                    {
                                        new ExistingBoardSummaryDto
                                        {
                                            BoardId = boardId,
                                            Columns =
                                            {
                                                new ExistingColumnSummaryDto
                                                {
                                                    ColumnId = Guid.NewGuid(),
                                                    ColumnName = "To Do",
                                                    Tasks =
                                                    {
                                                        new ExistingTaskSummaryDto
                                                        {
                                                            Id = existingTaskId,
                                                            Title = "Fix onboarding",
                                                            ColumnName = "To Do",
                                                            Description = "Repair the first-run flow"
                                                        }
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        };

        var result = await planner.ContinueChatAsync(
            Array.Empty<ChatMessageDto>(),
            context,
            "Update the onboarding task priority.",
            Array.Empty<AiFileAttachmentDto>());

        Assert.True(result.Succeeded, result.ErrorMessage);
        var update = Assert.Single(result.Blueprint!.TaskUpdates);
        Assert.Equal(new[] { "Buy ingredients", "Prepare meals" }, update.ChecklistItems);
        if (taskTitle == "Saturday schedule")
        {
            Assert.Equal(taskId, update.TaskId);
            Assert.Equal(taskTitle, update.TaskTitle);
        }
        else
        {
            Assert.Equal(existingTaskId.ToString(), update.TaskId);
            Assert.Equal("Fix onboarding", update.TaskTitle);
        }
        Assert.Contains("If the selected project/board has no tasks", handler.RequestBody);
        Assert.Contains(existingTaskId.ToString(), handler.RequestBody);
        Assert.Contains("Fix onboarding", handler.RequestBody);
    }

    private static WorkspaceAiPlannerService CreatePlanner(StubHandler handler)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Gemini:ApiKey"] = "test-key",
                ["Gemini:Model"] = "test-model"
            })
            .Build();
        return new WorkspaceAiPlannerService(new HttpClient(handler), configuration);
    }

    private sealed class StubHandler(string responseJson) : HttpMessageHandler
    {
        public string RequestBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            };
        }
    }
}
