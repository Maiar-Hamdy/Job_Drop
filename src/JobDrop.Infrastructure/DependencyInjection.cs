using JobDrop.Infrastructure.Notifications;
using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Identity;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Application.Features.Billing.Services;
using JobDrop.Application.Services;
using JobDrop.Domain.Services;
using JobDrop.Infrastructure.Common;
using JobDrop.Infrastructure.Persistence;
using JobDrop.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobDrop.Infrastructure;

public static class InfrastructureServiceExtensions
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Register DbContext with PostGIS/NTS support
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("DefaultConnection"), o => o.UseNetTopologySuite()));

        // Register the interface mapping
        services.AddScoped<IApplicationDbContext, ApplicationDbContext>();

        // Register DateTime Provider
        services.AddScoped<JobDrop.Domain.Common.IDateTimeProvider, JobDrop.Infrastructure.Common.SystemDateTimeProvider>();

        // ============================================================================
        // ASP.NET Core Identity — registers BOTH UserManager AND SignInManager
        // ============================================================================
        services.AddIdentity<AppUser, AppRole>(options =>
        {
            options.Password.RequireDigit = true;
            options.Password.RequiredLength = 10; // Spec requires >= 10
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.AllowedForNewUsers = true;
            options.User.RequireUniqueEmail = true;
        })
        .AddEntityFrameworkStores<ApplicationDbContext>()
        .AddDefaultTokenProviders();

        // ============================================================================
        // Identity & Auth Services
        // ============================================================================
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<ITokenService, JobDrop.Infrastructure.Identity.JwtTokenService>();

        // ============================================================================
        // Resource Authorization (S-03 — STUB, real implementation in Sprint 1)
        // ============================================================================
        services.AddScoped<IResourceAuthorizer, ResourceAuthorizer>();

        // ============================================================================
        // Domain Services
        // ============================================================================
        services.AddSingleton<DropWalletPolicy>();

        // ============================================================================
        // Application Services (STUBS — real implementations in Sprint 2)
        // ============================================================================
        services.AddScoped<TalentSearchService>();
        services.AddScoped<DossierPreviewService>();
        services.AddScoped<ConversationService>();
        services.AddScoped<CompanyRankingService>();
        services.AddScoped<NeutralAvatarService>();
        services.AddScoped<RefundSafetyService>();

        // ============================================================================
        // Background Workers (§3.7)
        // ============================================================================
        services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.OutboxNotificationWorker>();
        services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.PaymobReconcilerWorker>();
        services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.QueueDispatchWorker>();
        services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.ReverseDropExpiryWorker>();
        services.AddHostedService<JobDrop.Infrastructure.Workers.SlaExpirationRefundWorker>();
        services.AddHostedService<JobDrop.Infrastructure.Workers.AccountDeletionPurgeWorker>();
        services.AddHostedService<JobDrop.Infrastructure.Workers.DocumentScanWorker>();

        // ============================================================================
        // Spatial Query Registration
        // ============================================================================
        services.AddScoped<JobDrop.Application.Contracts.Geography.IOperatingAreaQuery, JobDrop.Infrastructure.Geography.SqlSpatialOperatingAreaQuery>();

                // ============================================================================
        // Notifications
        // ============================================================================
        services.AddTransient<JobDrop.Application.Contracts.Notifications.IEmailSender, EmailSender>();
        // §3.4: Blind screening services
        services.AddTransient<JobDrop.Domain.Services.CandidateCodeGenerator>();
        services.AddTransient<JobDrop.Domain.Services.BlindDossierProjector>();

        return services;
    }
}





