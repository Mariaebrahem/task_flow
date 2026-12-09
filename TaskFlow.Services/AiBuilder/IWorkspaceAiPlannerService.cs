using TaskFlow.Services.AiBuilder.Models;

namespace TaskFlow.Services.AiBuilder;

public interface IWorkspaceAiPlannerService
{
    Task<AiPlanGenerationResult> ContinueChatAsync(
        IReadOnlyList<ChatMessageDto> history,
        WorkspaceAiContextDto workspaceContext,
        string? latestUserMessage,
        IReadOnlyList<AiFileAttachmentDto> attachments,
        CancellationToken cancellationToken = default);
}