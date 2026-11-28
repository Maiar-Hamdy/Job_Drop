using Microsoft.EntityFrameworkCore;

namespace JobDrop.Infrastructure.Persistence.Configurations;

/// <summary>
/// §4.1: Configure spatial columns. 
/// NOTE: Domain entities currently use double Latitude/Longitude, GeoPoint VOs, or strings.
/// To map these to PostGIS geography columns, EF Core Value Converters must be implemented
/// to convert between Domain types and NetTopologySuite.Geometries types.
/// This is a placeholder until Value Converters are added.
/// </summary>
public static class SpatialConfiguration
{
    public static void ApplyAll(ModelBuilder builder)
    {
        // TODO: Implement Value Converters for:
        // - CompanyOffice (Latitude/Longitude -> Point)
        // - StartingPoint (Latitude/Longitude -> Point)
        // - OperatingArea (BoundaryGeoJson -> Polygon, CenterPoint -> Point)
        // - OfficeFieldAudit (GpsPoint: GeoPoint -> Point)
        
        // Example of how it will look once converters are registered:
        // builder.Entity<CompanyOffice>(b =>
        // {
        //     b.Property(o => o.Latitude).HasConversion(...);
        //     b.Property(o => o.Longitude).HasConversion(...);
        // });
    }
}