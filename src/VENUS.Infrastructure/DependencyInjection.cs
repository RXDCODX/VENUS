using VENUS.Application.Matoi;
using VENUS.Application.Providers;
using VENUS.Application.Services;
using VENUS.Application.Telegram;
using VENUS.Common;
using VENUS.Infrastructure.Data;
using VENUS.Infrastructure.Identity;
using VENUS.Infrastructure.Jobs;
using VENUS.Infrastructure.Matoi;
using VENUS.Infrastructure.Providers;
using VENUS.Infrastructure.Services;
using VENUS.Infrastructure.Telegram;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Quartz;

namespace VENUS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration["DATABASE:CONNECTIONSTRING"]
            ?? configuration.GetConnectionString("Default")
            ?? "Host=localhost;Database=autoposter;Username=autoposter;Password=change_me";

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                {
                    npgsql.UseNodaTime();
                    npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                })
                .UseSnakeCaseNamingConvention());

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireDigit = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
                options.User.RequireUniqueEmail = false;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();

        services.AddSingleton<IClock, SystemClock>();

        // Matoi
        services.Configure<MatoiOptions>(configuration.GetSection("MATOI"));
        services.AddHttpClient<IMatoiClient, MatoiClient>((sp, client) =>
            {
                var opts = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<MatoiOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseUrl.TrimEnd('/'));
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.MaxRetryAttempts = 3;
                options.Retry.Delay = TimeSpan.FromSeconds(1);
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(15);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(30);
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
            });

        // Providers. Scoped rather than singleton because IMatoiClient is a typed HttpClient (transient);
        // capturing it from a singleton would create a captive dependency.
        services.AddScoped<IMediaFetcher, MatoiMediaFetcher>();
        services.AddScoped<IProviderRegistry, ProviderRegistry>();

        // Telegram - NO automatic resilience retry (delivery unknown risk)
        services.Configure<TelegramOptions>(configuration.GetSection("TELEGRAM"));
        services.AddHttpClient<ITelegramClient, TelegramClient>((sp, client) =>
            {
                client.BaseAddress = new Uri("https://api.telegram.org/");
                client.Timeout = TimeSpan.FromSeconds(60);
            });

        // Quartz
        var quartzSection = configuration.GetSection("QUARTZ");
        var clustered = quartzSection.GetValue<bool>("ISCLUSTERED");
        var instanceName = quartzSection.GetValue<string>("INSTANCENAME") ?? "AutoPosterScheduler";
        var instanceId = quartzSection.GetValue<string>("INSTANCEID") ?? "AUTO";

        services.AddQuartz(q =>
        {
            q.SchedulerId = instanceId;
            q.SchedulerName = instanceName;
            q.UsePersistentStore(s =>
            {
                s.UsePostgres(pg =>
                {
                    pg.ConnectionString = connectionString;
                    pg.TablePrefix = "qrtz_";
                });
                // A non-RAM job store requires an explicit object serializer; without one the scheduler
                // throws at startup. UseProperties=true keeps the JobDataMap string-only, so the
                // Newtonsoft-backed JSON serializer from Quartz.Serialization.Json is sufficient.
                s.UseNewtonsoftJsonSerializer();
                if (clustered)
                {
                    s.UseClustering(c =>
                    {
                        c.CheckinInterval = TimeSpan.FromSeconds(10);
                        c.CheckinMisfireThreshold = TimeSpan.FromSeconds(20);
                    });
                }
                s.UseProperties = true;
            });
            q.MisfireThreshold = TimeSpan.FromSeconds(60);

            // Global discovery job - every 30 minutes
            var discoveryJobKey = new JobKey("discovery-global", "autoposter");
            q.AddJob<DiscoveryJob>(opts => opts.WithIdentity(discoveryJobKey).StoreDurably());
            q.AddTrigger(opts => opts
                .ForJob(discoveryJobKey)
                .WithIdentity("discovery-global-trigger", "autoposter")
                .WithSimpleSchedule(x => x.WithInterval(TimeSpan.FromMinutes(30)).RepeatForever().WithMisfireHandlingInstructionNextWithRemainingCount())
                .StartNow());

            // Recovery job - every 30 seconds
            var recoveryJobKey = new JobKey("recovery-global", "autoposter");
            q.AddJob<RecoveryJob>(opts => opts.WithIdentity(recoveryJobKey).StoreDurably());
            q.AddTrigger(opts => opts
                .ForJob(recoveryJobKey)
                .WithIdentity("recovery-global-trigger", "autoposter")
                .WithSimpleSchedule(x => x.WithInterval(TimeSpan.FromSeconds(30)).RepeatForever())
                .StartNow());
        });
        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = false);

        // App services
        services.AddScoped<IConfigService, ConfigService>();
        services.AddScoped<IPublicationService, PublicationService>();

        return services;
    }
}
