using System.Security.Claims;
using VENUS.Application;
using VENUS.Common.Localization;
using VENUS.Infrastructure;
using VENUS.Infrastructure.Data;
using VENUS.Infrastructure.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Serilog;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Serilog
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(new Serilog.Formatting.Json.JsonFormatter(renderMessage: true))
    .CreateLogger();
builder.Host.UseSerilog();

// Services
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    })
    .AddIdentityCookies();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(12);
    options.Events = new CookieAuthenticationEvents
    {
        OnRedirectToLogin = ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api"))
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }
            ctx.Response.Redirect(ctx.RedirectUri);
            return Task.CompletedTask;
        },
        OnRedirectToAccessDenied = ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api"))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            }
            ctx.Response.Redirect(ctx.RedirectUri);
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-XSRF-TOKEN";
    options.Cookie.Name = "XSRF-TOKEN";
    options.Cookie.HttpOnly = false;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

builder.Services.AddAuthorization();
builder.Services.AddLocalization();
builder.Services.Configure<RequestLocalizationOptions>(LocalizationDefaults.ConfigureRequestLocalization);
builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var localizer = context.HttpContext.RequestServices.GetRequiredService<IStringLocalizer<Messages>>();
            var problem = new ValidationProblemDetails(context.ModelState)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = localizer["problem.bad_request_title"].Value,
                Detail = localizer["problem.bad_request_detail"].Value
            };
            return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
        };
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("login", o =>
    {
        o.PermitLimit = 5;
        o.Window = TimeSpan.FromMinutes(1);
        o.QueueLimit = 0;
    });
});

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database");

builder.Services.AddProblemDetails();

var app = builder.Build();

// Migrate & bootstrap in dev (and when configured)
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var db = services.GetRequiredService<AppDbContext>();
        if (app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("APP:AutoMigrate"))
        {
            // Prefer migrations when available; fallback to EnsureCreated for quick dev start.
            try { await db.Database.MigrateAsync(); }
            catch { await db.Database.EnsureCreatedAsync(); }
            await EnsureQuartzTablesAsync(db);
        }
        await BootstrapAdminAsync(services, builder.Configuration, app.Environment);

        // Sync config triggers
        try
        {
            var configService = services.GetRequiredService<VENUS.Application.Services.IConfigService>();
            await configService.SyncSchedulersAsync();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to sync schedulers at startup");
        }
    }
    catch (Exception ex)
    {
        Log.Error(ex, "Startup initialization failed");
        throw;
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();
app.UseRequestLocalization();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/ready");

app.MapControllers();

// SPA fallback
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapFallbackToFile("index.html");

app.Run();

static async Task EnsureQuartzTablesAsync(AppDbContext db)
{
    try
    {
        // Check if qrtz tables exist; if not, create from embedded resource
        var conn = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT to_regclass('public.qrtz_job_details')";
        var exists = await cmd.ExecuteScalarAsync();
        if (exists is DBNull || exists == null || string.IsNullOrWhiteSpace(exists?.ToString()))
        {
            var asm = typeof(VENUS.Infrastructure.DependencyInjection).Assembly;
            var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("tables_postgres.sql", StringComparison.OrdinalIgnoreCase));
            if (name != null)
            {
                await using var stream = asm.GetManifestResourceStream(name);
                if (stream != null)
                {
                    using var reader = new StreamReader(stream);
                    var sql = await reader.ReadToEndAsync();
                    await db.Database.ExecuteSqlRawAsync(sql);
                    Log.Information("Quartz tables created from embedded schema");
                }
            }
        }
    }
    catch (Exception ex)
    {
        Log.Warning(ex, "Could not ensure Quartz tables");
    }
}

static async Task BootstrapAdminAsync(IServiceProvider services, IConfiguration config, IHostEnvironment env)
{
    var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
    var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();

    const string adminRole = "ADMIN";
    if (!await roleManager.RoleExistsAsync(adminRole))
    {
        await roleManager.CreateAsync(new IdentityRole(adminRole));
    }

    if (await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(userManager.Users)) return;

    var username = config["ADMIN_BOOTSTRAP_USERNAME"];
    var password = config["ADMIN_BOOTSTRAP_PASSWORD"];

    if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
    {
        if (env.IsProduction())
            throw new InvalidOperationException("ADMIN_BOOTSTRAP_USERNAME and ADMIN_BOOTSTRAP_PASSWORD must be set for first run in production.");
        username = "admin";
        password = "Admin123!";
    }

    var user = new ApplicationUser { UserName = username };
    var result = await userManager.CreateAsync(user, password);
    if (!result.Succeeded)
    {
        throw new InvalidOperationException("Failed to create bootstrap admin: " +
            string.Join("; ", result.Errors.Select(e => e.Description)));
    }
    await userManager.AddToRoleAsync(user, adminRole);
    Log.Information("Bootstrap admin user '{Username}' created", username);
}

public partial class Program { }
