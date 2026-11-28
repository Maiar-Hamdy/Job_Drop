using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using JobDrop.Application;
using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Billing;
using JobDrop.Application.Contracts.Identity;
using JobDrop.Application.Features.Billing;
using JobDrop.Infrastructure;
using JobDrop.Infrastructure.Billing;
using JobDrop.Infrastructure.Identity;
using JobDrop.WebApi.Hubs;
using JobDrop.WebApi.Middleware;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ============================================================================
// 1. OPTIONS & VALIDATION (Fail fast on bad config)
// ============================================================================
builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection("Jwt"))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddOptions<PaymobOptions>()
    .Bind(builder.Configuration.GetSection("Paymob"))
    .ValidateDataAnnotations()
    .ValidateOnStart();

// ============================================================================
// 2. CORE SERVICES (Application & Infrastructure)
// ============================================================================
builder.Services.AddApplicationServices();
builder.Services.AddInfrastructureServices(builder.Configuration);

// ============================================================================
// 3. REAL SERVICE REGISTRATIONS (S-01: Replace Mocks)
// ============================================================================
builder.Services.AddHttpContextAccessor(); 
builder.Services.AddScoped<ICurrentUser, CurrentUserService>();
builder.Services.AddScoped<ITokenService, JwtTokenService>();
builder.Services.AddHttpClient<IPaymobClient, PaymobClient>();

// ============================================================================
// 4. AUTHENTICATION & AUTHORIZATION (S-02)
// ============================================================================
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        var jwtSettings = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() 
                          ?? throw new InvalidOperationException("JWT settings are missing.");
        
        if (!builder.Environment.IsDevelopment() && (string.IsNullOrEmpty(jwtSettings.SecretKey) || jwtSettings.SecretKey.Length < 32))
        {
            throw new InvalidOperationException("JWT SecretKey must be at least 32 characters in non-Development environments.");
        }

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidAudience = jwtSettings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SecretKey)),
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

builder.Services.AddAuthorization();

// ============================================================================
// 5. RATE LIMITING (S-02)
// ============================================================================
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    
    options.AddPolicy("LoginBucket", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
    
    options.AddPolicy("DropSlidingWindow", httpContext => RateLimitPartition.GetSlidingWindowLimiter(
        partitionKey: httpContext.User.Identity?.Name ?? "anonymous",
        factory: _ => new SlidingWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 2 }));

    options.AddPolicy("SearchSlidingWindow", httpContext => RateLimitPartition.GetSlidingWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new SlidingWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 3 }));

    options.AddPolicy("ExportConcurrencyLimit", httpContext => RateLimitPartition.GetConcurrencyLimiter(
        partitionKey: httpContext.User.Identity?.Name ?? "anonymous",
        factory: _ => new ConcurrencyLimiterOptions { PermitLimit = 3, QueueProcessingOrder = QueueProcessingOrder.OldestFirst, QueueLimit = 10 }));
});

// ============================================================================
// 6. CORS (S-02)
// ============================================================================
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

// ============================================================================
// 7. CONTROLLERS & PROBLEM DETAILS (Standards §10)
// ============================================================================
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddProblemDetails();

// ============================================================================
// 8. SIGNALR (S-02)
// ============================================================================
builder.Services.AddSignalR()
    .AddStackExchangeRedis(builder.Configuration.GetConnectionString("Redis") ?? "localhost:6379");

// ============================================================================
// 9. HEALTH CHECKS (S-02)
// ============================================================================
builder.Services.AddHealthChecks();

// ============================================================================
// 10. SWAGGER (Dev Only)
// ============================================================================
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Description = "JWT Authorization header using the Bearer scheme. Example: \"Authorization: Bearer {token}\"",
            Name = "Authorization",
            In = ParameterLocation.Header,
            Type = SecuritySchemeType.ApiKey,
            Scheme = "Bearer"
        });
        c.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
                },
                Array.Empty<string>()
            }
        });
    });
}

builder.Services.AddHostedService<JobDrop.Infrastructure.Workers.SlaExpirationRefundWorker>();
builder.Services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.QueueDispatchWorker>();
builder.Services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.OutboxNotificationWorker>();
builder.Services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.OutboxNotificationWorker>();

var app = builder.Build();

// ============================================================================
// 11. MIDDLEWARE PIPELINE (Strict Order - S-02)
// ============================================================================
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();

// Custom Middleware Order
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<GlobalExceptionMiddleware>(); 
app.UseMiddleware<SecurityHeadersMiddleware>();

app.UseCors();
app.UseRateLimiter();

app.UseAuthentication();
app.UseMiddleware<TokenRevocationMiddleware>();
app.UseAuthorization();

// ============================================================================
// 12. ENDPOINTS
// ============================================================================
app.MapControllers();
app.MapHub<NotificationHub>("/hubs/notifications");
app.MapHub<ConversationHub>("/hubs/conversations");
app.MapHealthChecks("/health");

app.Run();







