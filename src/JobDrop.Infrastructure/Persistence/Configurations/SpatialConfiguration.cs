using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using JobDrop.Domain.ValueObjects;

namespace JobDrop.Infrastructure.Persistence.Configurations;

public static class SpatialConfiguration
{
    public static void ApplyAll(ModelBuilder builder)
    {
        // Enable PostGIS extension
        builder.HasPostgresExtension("postgis");

        ConfigureGeoPointValueConverters(builder);
        ConfigureSpatialIndexes(builder);
    }

    /// <summary>
    /// Maps Domain GeoPoint Value Objects to PostGIS geography(Point, 4326)
    /// </summary>
    private static void ConfigureGeoPointValueConverters(ModelBuilder builder)
    {
        // CompanyOffice.Location
        builder.Entity<JobDrop.Domain.Entities.Companies.CompanyOffice>()
            .Property(o => o.Location)
            .HasColumnType("geography (Point, 4326)")
            .HasConversion(
                v => new Point(v.Longitude, v.Latitude) { SRID = 4326 },
                v => new GeoPoint(v.Y, v.X)
            );

        // StartingPoint.Location
        builder.Entity<JobDrop.Domain.Entities.Candidates.StartingPoint>()
            .Property(s => s.Location)
            .HasColumnType("geography (Point, 4326)")
            .HasConversion(
                v => new Point(v.Longitude, v.Latitude) { SRID = 4326 },
                v => new GeoPoint(v.Y, v.X)
            );

        // OperatingArea.CenterPoint
        builder.Entity<JobDrop.Domain.Entities.Geography.OperatingArea>()
            .Property(o => o.CenterPoint)
            .HasColumnType("geography (Point, 4326)")
            .HasConversion(
                v => new Point(v.Longitude, v.Latitude) { SRID = 4326 },
                v => new GeoPoint(v.Y, v.X)
            );

        // OfficeFieldAudit.GpsPoint
        builder.Entity<JobDrop.Domain.Entities.Companies.OfficeFieldAudit>()
            .Property(a => a.GpsPoint)
            .HasColumnType("geography (Point, 4326)")
            .HasConversion(
                v => v == null ? null : new Point(v.Longitude, v.Latitude) { SRID = 4326 },
                v => v == null ? null : new GeoPoint(v.Y, v.X)
            );
    }

    /// <summary>
    /// Adds GiST indexes for spatial queries
    /// </summary>
    private static void ConfigureSpatialIndexes(ModelBuilder builder)
    {
        builder.Entity<JobDrop.Domain.Entities.Companies.CompanyOffice>()
            .HasIndex(o => o.Location)
            .HasMethod("gist");

        builder.Entity<JobDrop.Domain.Entities.Candidates.StartingPoint>()
            .HasIndex(s => s.Location)
            .HasMethod("gist");

        builder.Entity<JobDrop.Domain.Entities.Geography.OperatingArea>()
            .HasIndex(o => o.CenterPoint)
            .HasMethod("gist");

        builder.Entity<JobDrop.Domain.Entities.Companies.OfficeFieldAudit>()
            .HasIndex(a => a.GpsPoint)
            .HasMethod("gist");
    }
}
