using JobDrop.WebApi.Middleware;
using JobDrop.WebApi.Options;
using JobDrop.Application;
using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Application.Contracts.Identity;
using JobDrop.Application.Contracts.Billing;
using JobDrop.Application.Contracts.Notifications;
using JobDrop.Domain.Entities.Identity;
using JobDrop.Infrastructure;
using JobDrop.Infrastructure.Persistence;
using JobDrop.Infrastructure.Identity;
using JobDrop.Infrastructure.Billing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Serilog;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// 1. Configure Serilog
builder.Host.UseSerilog((context, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console());

// 2. Add Core Services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

// 3. Add Application & Infrastructure
builder.Services.AddApplicationServices();
builder.Services.AddInfrastructureServices(builder.Configuration);

// 4. Database Context
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// 5. Identity Configuration (S-05: Fixed RequiredLength to 10, added lockout)
builder.Services.AddIdentity<AppUser, AppRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequiredLength = 10; // Spec requires >= 10
    options.User.RequireUniqueEmail = true;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
})
.AddEntityFrameworkStores<ApplicationDbContext>();

// 6. Scoped Registrations (Removed duplicates and mocks)
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());
builder.Services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<ApplicationDbContext>());
builder.Services.AddScoped<ICurrentUser, CurrentUserService>();
builder.Services.AddScoped<IResourceAuthorizer, JobDrop.Infrastructure.Authorization.ResourceAuthorizer>();
builder.Services.AddScoped<ITokenService, JwtTokenService>();
builder.Services.AddScoped<IEmailSender, JobDrop.Infrastructure.Notifications.EmailSender>();
builder.Services.AddHttpClient<IPaymobClient, PaymobClient>();

// Domain Services
builder.Services.AddSingleton<JobDrop.Domain.Services.DropWalletPolicy>();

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

// 7. Authentication (S-02)
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        var jwtOptions = builder.Configuration.GetSection("Jwt").Get<JobDrop.WebApi.Options.JwtOptions>() ?? throw new InvalidOperationException("Invalid JWT configuration");
        
        if (!builder.Environment.IsDevelopment() && (string.IsNullOrEmpty(jwtOptions.SecretKey) || jwtOptions.SecretKey.Length < 32))
        {
            throw new InvalidOperationException("JWT SecretKey is missing, placeholder, or less than 32 bytes.");
        }

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        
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

builder.Services.AddAuthorization(); // Required for UseAuthorization to work

// 8. CORS (S-02)
builder.Services.AddCors(options =>
{
    options.AddPolicy("DefaultPolicy", policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
        if (origins.Length == 0) origins = new[] { "http://localhost:3000" };
        policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
    });
});

// 9. Rate Limiting (S-02)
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

// 10. Health Checks & Hosted Services (S-02)
builder.Services.AddHealthChecks();
builder.Services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.OutboxNotificationWorker>();
builder.Services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.PaymobReconcilerWorker>();
builder.Services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.QueueDispatchWorker>();
builder.Services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.ReverseDropExpiryWorker>();
builder.Services.AddHostedService<JobDrop.Infrastructure.Workers.SlaExpirationRefundWorker>();
builder.Services.AddHostedService<JobDrop.Infrastructure.Workers.AccountDeletionPurgeWorker>();
builder.Services.AddHostedService<JobDrop.Infrastructure.Workers.DocumentScanWorker>();

var app = builder.Build();

// 11. Configure Middleware Pipeline (S-02 Order)
if (app.Environment.IsDevelopment())
{
    app.MapScalarApiReference();
    app.MapOpenApi();
}

app.UseSerilogRequestLogging();
app.UseHttpsRedirection();
app.UseRouting();

app.UseCorrelationId(); 
app.UseGlobalExceptionHandler(); 
app.UseHsts();

app.Use(async (context, next) =>
{
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    context.Response.Headers.Append("X-Frame-Options", "DENY");
    context.Response.Headers.Append("X-XSS-Protection", "1; mode=block");
    context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    context.Response.Headers.Append("Permissions-Policy", "geolocation=(), microphone=(), camera=()");
    await next();
});

app.UseCors("DefaultPolicy");
app.UseRateLimiter();
app.UseAuthentication();
app.UseTokenRevocation();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapControllers();

app.Run();

public partial class Program { }

