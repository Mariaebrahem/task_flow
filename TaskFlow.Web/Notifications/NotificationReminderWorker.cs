using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TaskFlow.Services.Notifications;

namespace TaskFlow.Web.Notifications;

// Runs the due-soon / overdue scan on a timer. The scan itself lives in
// INotificationReminderService; this worker only owns the schedule and the
// per-run service scope, because ApplicationDbContext is scoped.
public sealed class NotificationReminderWorker : BackgroundService
{
    // Give the request pipeline a moment to finish starting up before the
    // first scan, then repeat at a low frequency. Reminders are not urgent
    // to the minute.
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NotificationReminderWorker> _logger;

    public NotificationReminderWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<NotificationReminderWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();

                var reminders = scope.ServiceProvider
                    .GetRequiredService<INotificationReminderService>();

                var created = await reminders.DispatchDueRemindersAsync(
                    DateTime.UtcNow,
                    stoppingToken);

                if (created > 0)
                {
                    _logger.LogInformation(
                        "Created {Count} due/overdue reminder notifications.",
                        created);
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Dispatching due/overdue reminder notifications failed.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
