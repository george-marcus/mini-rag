using MiniRag.Core.Configuration;
using MiniRag.Core.Features.Tasks.Contracts;

namespace MiniRag.Worker.Features.Tasks.Maintenance;

public sealed class MaintenanceService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AppSettings _settings;
    private readonly ILogger<MaintenanceService> _logger;

    public MaintenanceService(IServiceScopeFactory scopeFactory, AppSettings settings,
        ILogger<MaintenanceService> logger)
    {
        _scopeFactory = scopeFactory;
        _settings = settings;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, _settings.Tasks.Maintenance.IntervalSeconds)));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var idempotency = scope.ServiceProvider.GetRequiredService<IIdempotencyManager>();
                var removed = await idempotency.CleanupOldTasksAsync(_settings.Tasks.Maintenance.RetentionSeconds, stoppingToken);
                if (removed > 0)
                {
                    _logger.LogInformation("Maintenance removed {Count} expired task records", removed);
                }
            }
            catch (Exception e)
            {
                _logger.LogError("Maintenance task failed: {Message}", e.Message);
            }
        }
    }
}
