using CHS.BLL.Services;

namespace CHS.Api.Infrastructure
{
    /// <summary>
    /// Once a day: incompletes whose make-up final wasn't sat by the end of the next academic year become W (bylaw art. 17).
    /// </summary>
    public sealed class IncompleteExpiryJob : BackgroundService
    {
        private readonly IServiceScopeFactory scopes;
        private readonly ILogger<IncompleteExpiryJob> logger;

        public IncompleteExpiryJob(IServiceScopeFactory scopes, ILogger<IncompleteExpiryJob> logger)
        {
            this.scopes = scopes;
            this.logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var result = await scope.ServiceProvider.GetRequiredService<IRegistrarService>().ExpireIncompletesAsync(stoppingToken);
                    if (result.Expired > 0)
                        logger.LogInformation("{Count} incompletes expired and became W.", result.Expired);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Expiring incompletes failed.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}
