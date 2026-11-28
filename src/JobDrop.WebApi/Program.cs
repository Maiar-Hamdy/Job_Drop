using Scalar.AspNetCore;
using Microsoft.EntityFrameworkCore;
using JobDrop.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Serilog;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// --- Logging ---
Log.Logger = new LoggerConfiguration()
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .CreateLogger();
builder.Host.UseSerilog();

// --- Core Services ---
builder.Services.AddControllers();
// Register Scalar for API Documentation
builder.Services.AddEndpointsApiExplorer(); // Required for Scalar to discover endpoints

builder.Services.AddEndpointsApiExplorer();


// Register DbContext (With PostGIS Support)
builder.Services.AddDbContext<ApplicationDbContext>((sp, options) =>
{
    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    if (string.IsNullOrEmpty(connectionString))
    {
        throw new InvalidOperationException("Connection string 'DefaultConnection' is missing.");
    }
    
    // Enable NetTopologySuite for PostGIS (§4.1)
    options.UseNpgsql(connectionString, o => 
    {
        o.UseNetTopologySuite(); 
        o.EnableRetryOnFailure();
    });
});

// --- Authentication (Skeleton - Real implementation requires IJwtTokenService which is missing) ---
// TODO: Implement IJwtTokenService and CurrentUserService before uncommenting this block
/*
var jwtOptions = builder.Configuration.GetSection("Jwt").Get<JwtOptions>();
if (jwtOptions != null && !string.IsNullOrEmpty(jwtOptions.SecretKey))
{
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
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
        });
    builder.Services.AddAuthorization();
}
*/

// --- Rate Limiting (Skeleton) ---
// TODO: Implement policies later
// builder.Services.AddRateLimiter(...);

// --- CORS ---
builder.Services.AddCors(options =>
{
    options.AddPolicy("DefaultPolicy", policy =>
    {
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod(); // Dev-only strictness
    });
});

// --- SignalR (Skeleton - Hubs missing) ---
// TODO: Implement NotificationHub and ConversationHub
// builder.Services.AddSignalR();

// --- Background Workers (Skeleton - Classes missing/stubs) ---
// TODO: Implement workers before registering
/*
builder.Services.AddHostedService<OutboxNotificationWorker>();
builder.Services.AddHostedService<QueueDispatchWorker>();
// ... other workers
*/

// --- Health Checks (Skeleton) ---
// TODO: Add Redis health check when Redis client is configured
builder.Services.AddHealthChecks()
    .AddNpgSql(builder.Configuration.GetConnectionString("DefaultConnection")!);

var app = builder.Build();

// --- Middleware Pipeline ---
if (app.Environment.IsDevelopment())
{
    
    
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();

// TODO: Add CorrelationIdMiddleware and GlobalExceptionMiddleware when created
// app.UseMiddleware<CorrelationIdMiddleware>();
// app.UseMiddleware<GlobalExceptionMiddleware>();

app.UseStaticFiles();
app.UseRouting();
app.UseCors("DefaultPolicy");

// TODO: Enable Rate Limiter
// app.UseRateLimiter();

// TODO: Enable Auth when implemented
// app.UseAuthentication();
// app.UseAuthorization();

app.MapControllers();
// Enable Scalar API Documentation at /docs
app.MapScalarApiReference();
// TODO: Map Hubs when implemented
// app.MapHub<NotificationHub>("/hubs/notifications");
// app.MapHub<ConversationHub>("/hubs/conversations");
app.MapHealthChecks("/health");

app.Run();