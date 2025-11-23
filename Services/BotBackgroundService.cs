namespace YamaSportServer.Services
{
    public class BotBackgroundService : BackgroundService
    {
        private readonly BotService _botService;
        private readonly ILogger<BotBackgroundService> _logger;

        public BotBackgroundService(BotService botService, ILogger<BotBackgroundService> logger)
        {
            _botService = botService;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("BotBackgroundService запущен");

            try
            {
                await _botService.StartBotAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка в BotBackgroundService");
            }
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("BotBackgroundService остановлен");
            await base.StopAsync(cancellationToken);
        }
    }
}
