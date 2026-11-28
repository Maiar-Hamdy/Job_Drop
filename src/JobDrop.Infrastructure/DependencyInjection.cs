using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobDrop.Infrastructure;

public static class InfrastructureServiceExtensions
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Register DbContext
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("DefaultConnection"), o => o.UseNetTopologySuite()));

        // Register the interface mapping
        services.AddScoped<IApplicationDbContext, ApplicationDbContext>();
        
        // Register DateTime Provider
        services.AddScoped<IDateTimeProvider, JobDrop.Application.Common.SystemDateTimeProvider>();
        services.AddScoped<JobDrop.Application.Contracts.Identity.IIdentityService, JobDrop.Infrastructure.Persistence.Identity.IdentityService>();

        // --- 3.7: Register Background Workers ---
        services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.OutboxNotificationWorker>();
        services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.PaymobReconcilerWorker>();
        services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.QueueDispatchWorker>();
        services.AddHostedService<JobDrop.Infrastructure.BackgroundJobs.ReverseDropExpiryWorker>();
        services.AddHostedService<JobDrop.Infrastructure.Workers.SlaExpirationRefundWorker>();
        services.AddHostedService<JobDrop.Infrastructure.Workers.AccountDeletionPurgeWorker>();
        services.AddHostedService<JobDrop.Infrastructure.Workers.DocumentScanWorker>();
        // --- Spatial Query Registration ---
        services.AddScoped<JobDrop.Application.Contracts.Geography.IOperatingAreaQuery, JobDrop.Infrastructure.Geography.SqlSpatialOperatingAreaQuery>();


        return services;
    }
}



