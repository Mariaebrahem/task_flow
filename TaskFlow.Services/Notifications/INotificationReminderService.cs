namespace TaskFlow.Services.Notifications;

// Creates the time-based reminders (due soon / overdue) that no user action
// can trigger on its own. Designed to be called repeatedly by a background
// worker; it must be safe to run against the same data many times.
public interface INotificationReminderService
{
    // Scans tasks and projects relative to utcNow and adds one notification
    // per recipient per item and reminder stage, then saves them. Returns
    // the number of notifications created.
    Task<int> DispatchDueRemindersAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}
