using Venera.Application.Services;
using Microsoft.Extensions.Logging;
using Quartz;

namespace Venera.Infrastructure.Jobs;

[DisallowConcurrentExecution]
public sealed class PublishingJob : IJob
{
    private readonly IPublicationService _publicationService;
    private readonly ILogger<PublishingJob> _logger;

    public PublishingJob(IPublicationService publicationService, ILogger<PublishingJob> logger)
    {
        _publicationService = publicationService;
        _logger = logger;
    }

    public async Task Execute(IJobExecutionContext context)
    {
        var configIdStr = context.MergedJobDataMap.GetString("configId");
        _logger.LogInformation("PublishingJob triggered. configId={ConfigId}", configIdStr);
        try
        {
            // Publish due items (claims atomically). Run a few times to handle available slots? MVP: once per tick.
            var published = await _publicationService.PublishDueAsync(context.CancellationToken);
            _logger.LogInformation("PublishingJob completed. configId={ConfigId} published={Published}", configIdStr, published);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "PublishingJob failed. configId={ConfigId}", configIdStr);
        }
    }
}

[DisallowConcurrentExecution]
public sealed class DiscoveryJob : IJob
{
    private readonly IPublicationService _publicationService;
    private readonly IConfigService _configService;
    private readonly ILogger<DiscoveryJob> _logger;

    public DiscoveryJob(IPublicationService publicationService, IConfigService configService, ILogger<DiscoveryJob> logger)
    {
        _publicationService = publicationService;
        _configService = configService;
        _logger = logger;
    }

    public async Task Execute(IJobExecutionContext context)
    {
        _logger.LogInformation("DiscoveryJob triggered");
        try
        {
            var configs = await _configService.GetAllAsync(context.CancellationToken);
            foreach (var c in configs.Where(x => x.Enabled))
            {
                try
                {
                    var created = await _publicationService.RunDiscoveryAsync(c.Id, context.CancellationToken);
                    _logger.LogInformation("Discovery completed for config {ConfigId}: created={Created}", c.Id, created);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Discovery failed for config {ConfigId}", c.Id);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "DiscoveryJob failed");
        }
    }
}

[DisallowConcurrentExecution]
public sealed class RecoveryJob : IJob
{
    private readonly IPublicationService _publicationService;
    private readonly ILogger<RecoveryJob> _logger;

    public RecoveryJob(IPublicationService publicationService, ILogger<RecoveryJob> logger)
    {
        _publicationService = publicationService;
        _logger = logger;
    }

    public async Task Execute(IJobExecutionContext context)
    {
        try
        {
            var recovered = await _publicationService.RecoverLeasesAsync(context.CancellationToken);
            if (recovered > 0)
                _logger.LogInformation("RecoveryJob recovered {Count} publications", recovered);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "RecoveryJob failed");
        }
    }
}
