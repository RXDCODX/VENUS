using Venera.Application.DTOs;
using Venera.Common;

namespace Venera.Application.Services;

public interface IConfigService
{
    Task<List<AutoPostConfigResponse>> GetAllAsync(CancellationToken ct = default);
    Task<AutoPostConfigResponse?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Result<AutoPostConfigResponse>> CreateAsync(CreateAutoPostConfigRequest request, string? userId, CancellationToken ct = default);
    Task<Result<AutoPostConfigResponse>> UpdateAsync(Guid id, UpdateAutoPostConfigRequest request, string? userId, CancellationToken ct = default);
    Task<Result> ArchiveAsync(Guid id, string? userId, CancellationToken ct = default);
    Task<Result<AutoPostConfigResponse>> EnableAsync(Guid id, string? userId, CancellationToken ct = default);
    Task<Result<AutoPostConfigResponse>> DisableAsync(Guid id, string? userId, CancellationToken ct = default);
    Task<Result<TelegramChannelCheckResponse>> ValidateChannelAsync(string chatId, CancellationToken ct = default);
    Task<Result<SearchTestResponse>> SearchTestAsync(SearchTestRequest request, CancellationToken ct = default);
    Task SyncSchedulersAsync(CancellationToken ct = default);
}

public interface IPublicationService
{
    Task<List<PublicationResponse>> GetQueueAsync(Guid? configId, int skip, int take, CancellationToken ct = default);
    Task<List<PublicationResponse>> GetHistoryAsync(Guid? configId, int skip, int take, CancellationToken ct = default);
    Task<PublicationResponse?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Result> CancelAsync(Guid id, string? userId, CancellationToken ct = default);
    Task<Result> RetryAsync(Guid id, string? userId, CancellationToken ct = default);
    Task<Result> ResolveUnknownAsync(Guid id, string action, string? messageId, string? userId, CancellationToken ct = default);
    Task<DashboardStatsResponse> GetDashboardStatsAsync(CancellationToken ct = default);
    Task<int> RunDiscoveryAsync(Guid configId, CancellationToken ct = default);
    Task<bool> PublishDueAsync(CancellationToken ct = default);
    Task<int> RecoverLeasesAsync(CancellationToken ct = default);
}
