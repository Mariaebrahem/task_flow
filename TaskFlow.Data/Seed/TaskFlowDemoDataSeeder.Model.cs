using TaskFlow.Data.Entities;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Data.Seed;

public sealed partial class TaskFlowDemoDataSeeder
{
    /// <summary>
    /// Immutable references to the aggregate roots created during the
    /// organization phase plus mutable lookups for rows created later.
    /// </summary>
    private sealed class SeedContext
    {
        public required DateTime Now { get; init; }

        public required ApplicationUser Owner { get; init; }
        public required ApplicationUser Admin { get; init; }
        public required ApplicationUser Member { get; init; }
        public required ApplicationUser Viewer { get; init; }
        public required ApplicationUser Invitee { get; init; }

        public required Workspace Atlas { get; init; }
        public required Workspace Orbit { get; init; }
        public required Workspace Nova { get; init; }

        public required Team Platform { get; init; }
        public required Team Growth { get; init; }
        public required Team Security { get; init; }
        public required Team Operations { get; init; }
        public required Team Research { get; init; }
        public required Team ClientDelivery { get; init; }

        public required Project Website { get; init; }
        public required Project Mobile { get; init; }
        public required Project Campaign { get; init; }
        public required Project AccessReview { get; init; }
        public required Project VendorRollout { get; init; }
        public required Project Hiring { get; init; }
        public required Project Prototype { get; init; }
        public required Project ClientOnboarding { get; init; }
        public required Project Legacy { get; init; }

        public Dictionary<Guid, Dictionary<string, BoardColumn>> Columns { get; } = new();

        public List<TaskEntity> AllTasks { get; } = new();

        public Dictionary<string, TaskEntity> Tasks { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, Label> Labels { get; } = new(StringComparer.Ordinal);

        public Dictionary<Guid, List<TaskEntity>> TasksByProject { get; } = new();
    }
}
