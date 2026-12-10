using Npgsql;

internal sealed class BookingWorker(BookingStore store, ILogger<BookingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        do
        {
            try
            {
                while (!stoppingToken.IsCancellationRequested && await store.ProcessNextAsync(stoppingToken)) { }
            }
            catch (NpgsqlException error) when (error.IsTransient && !stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Booking database temporarily unavailable. The worker will check the persisted queue again.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
