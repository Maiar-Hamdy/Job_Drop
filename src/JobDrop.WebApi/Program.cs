using JobDrop.WebApi.Middleware;
using Microsoft.AspNetCore.HttpsPolicy;
using JobDrop.WebApi.Options;
using JobDrop.Application;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using JobDrop.Infrastructure;
using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Domain.Entities.Identity;
using JobDrop.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Scalar.AspNetCore;
using JobDrop.Infrastructure.Identity;
using JobDrop.Infrastructure.Billing;


var builder = WebApplication.CreateBuilder(args);

// 1. Configure Serilog
builder.Host.UseSerilog((context, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console());

// 2. Add services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();

// Use Application and Infrastructure extension methods
builder.Services.AddApplicationServices();
builder.Services.AddInfrastructureServices(builder.Configuration);

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddIdentity<AppUser, AppRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequiredLength = 8;
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());
builder.Services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<ApplicationDbContext>());


    // --- FIX: Missing DI Registrations ---
    builder.Services.AddHttpContextAccessor();

    // ICurrentUser
    // TODO: Verify namespace for CurrentUserService
    builder.Services.AddScoped<JobDrop.Application.Common.ICurrentUser, JobDrop.Infrastructure.Identity.CurrentUserService>();
builder.Services.AddScoped<JobDrop.Application.Common.IResourceAuthorizer, JobDrop.Infrastructure.Authorization.ResourceAuthorizer>();
    // TODO: Verify namespace for TokenService
    builder.Services.AddScoped<JobDrop.Application.Contracts.Identity.ITokenService, JobDrop.Infrastructure.Identity.JwtTokenService>();
    // TODO: Verify namespace for PaymobClient
    builder.Services.AddHttpClient<JobDrop.Application.Contracts.Billing.IPaymobClient, JobDrop.Infrastructure.Billing.PaymobClient>();
    // TODO: Verify namespace for DropWalletPolicy
    // builder.Services.AddScoped<JobDrop.Domain.Services.DropWalletPolicy>();
    // -------------------------------------


    


    // --- Accurate Mock Service Registrations for Development ---
    
    // DropWalletPolicy is a sealed pure domain service, register it directly
    builder.Services.AddSingleton<JobDrop.Domain.Services.DropWalletPolicy>();
    // -----------------------------------------------------------


    // --- Accurate Mock Service Registrations for Development ---
    
    // DropWalletPolicy is a sealed pure domain service, register it directly
    builder.Services.AddSingleton<JobDrop.Domain.Services.DropWalletPolicy>();
    // -----------------------------------------------------------


    // BE-01 to BE-18: New Service Registrations
    

    // BE-01 to BE-18: Additional Service Registrations
    builder.Services.AddScoped<JobDrop.Application.Services.ConversationService>();
    builder.Services.AddScoped<JobDrop.Application.Services.TalentSearchService>();
    builder.Services.AddScoped<JobDrop.Application.Services.IntakeSchedulerService>();
    builder.Services.AddScoped<JobDrop.Application.Services.MultiModeCommuteService>();
    builder.Services.AddScoped<JobDrop.Application.Services.CompanyRankingService>();
    builder.Services.AddScoped<JobDrop.Application.Services.LocationPrivacyService>();
    builder.Services.AddScoped<JobDrop.Application.Services.DossierPreviewService>();
    builder.Services.AddScoped<JobDrop.Application.Features.Billing.Services.RefundSafetyService>();
    builder.Services.AddScoped<JobDrop.Application.Features.Candidates.Services.BlindModeService>();

    builder.Services.AddScoped<JobDrop.Application.Services.NeutralAvatarService>();

    
// --- JWT Authentication Configuration (S-02) ---
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        var jwtOptions = builder.Configuration.GetSection("Jwt").Get<JobDrop.WebApi.Options.JwtOptions>() ?? throw new InvalidOperationException("Invalid JWT configuration");
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey ?? throw new InvalidOperationException("JWT SecretKey is missing or null"))),
            ClockSkew = TimeSpan.FromMinutes(1) // Spec requires <= 1 min
        };
        
        // Allow SignalR hubs to receive the token from query string
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

// --- Problem Details (S-02) ---
builder.Services.AddProblemDetails();

// --- CORS Configuration (S-02) ---
builder.Services.AddCors(options =>
{
    options.AddPolicy("DefaultPolicy", policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
        if (origins.Length == 0) origins = new[] { "http://localhost:3000" }; // Fallback for dev
        policy.WithOrigins(origins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

// --- Rate Limiting Configuration (S-02) ---
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("LoginBucket", context => 
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions { AutoReplenishment = true, PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
            
    options.AddPolicy("DropSlidingWindow", context => 
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new SlidingWindowRateLimiterOptions { AutoReplenishment = true, PermitLimit = 100, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 10 }));

    options.AddPolicy("SearchSlidingWindow", context => 
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new SlidingWindowRateLimiterOptions { AutoReplenishment = true, PermitLimit = 60, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 10 }));

    options.AddPolicy("ExportConcurrencyLimit", context => 
        RateLimitPartition.GetConcurrencyLimiter(
            partitionKey: context.User.Identity?.Name ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new ConcurrencyLimiterOptions { PermitLimit = 2, QueueLimit = 0 }));
});

// --- Health Checks (S-02) ---
builder.Services.AddHealthChecks();
builder.Services.AddScoped<JobDrop.Application.Contracts.Notifications.IEmailSender, JobDrop.Infrastructure.Notifications.EmailSender>();
builder.Services.AddScoped<JobDrop.Application.Contracts.Notifications.IEmailSender, JobDrop.Infrastructure.Notifications.EmailSender>();



builder.Services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.OutboxNotificationWorker>();

builder.Services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.PaymobReconcilerWorker>();

builder.Services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.QueueDispatchWorker>();

builder.Services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.ReverseDropExpiryWorker>();


builder.Services.AddHostedService<JobDrop.Infrastructure.Workers.AccountDeletionPurgeWorker>();

builder.Services.AddHostedService<JobDrop.Infrastructure.Workers.DocumentScanWorker>();

builder.Services.AddHostedService<JobDrop.Infrastructure.Workers.SlaExpirationRefundWorker>();

var app = builder.Build();

// 3. Configure middleware
if (app.Environment.IsDevelopment())
{
    app.MapScalarApiReference();
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseSerilogRequestLogging();
    app.UseRouting();
    app.UseCorrelationId();
    app.UseHsts();
    app.Use(async (context, next) =>
    {
        // Security Headers (S-02)
        context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
        context.Response.Headers.Append("X-Frame-Options", "DENY");
        context.Response.Headers.Append("X-XSS-Protection", "1; mode=block");
        context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
        context.Response.Headers.Append("Permissions-Policy", "geolocation=(), microphone=(), camera=()");
        await next();
    });    app.UseCors("DefaultPolicy");
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseTokenRevocation();
    app.UseAuthorization();
    app.MapHealthChecks("/health");
app.MapControllers();

app.Run();

public partial class Program { }










