using JobDrop.Domain.Entities.Geography;
using JobDrop.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NetTopologySuite.Geometries;

namespace JobDrop.Infrastructure.Persistence.Configurations.Geography;

public sealed class OperatingAreaConfiguration : IEntityTypeConfiguration<OperatingArea>
{
    public void Configure(EntityTypeBuilder<OperatingArea> builder)
    {
        builder.ToTable("operating_areas");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.MarketCode).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Country).HasMaxLength(100).IsRequired();
        builder.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TimeZoneId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.BoundarySource).HasMaxLength(50);

        // Boundary Value Converter (string <-> MultiPolygon)
        var boundaryConverter = new ValueConverter<string, MultiPolygon>(
            v => string.IsNullOrEmpty(v) ? null : DeserializeMultiPolygon(v),
            v => v != null ? SerializeMultiPolygon(v) : string.Empty
        );

        // CenterPoint Value Converter (GeoPoint <-> Point)
        var centerPointConverter = new ValueConverter<GeoPoint, Point>(
            v => v != null ? new Point(v.Longitude, v.Latitude) { SRID = 4326 } : null,
            v => v != null ? new GeoPoint(v.Y, v.X) : new GeoPoint(0, 0)
        );

        // Boundary stored as PostGIS geography (MultiPolygon, 4326)
        builder.Property(x => x.BoundaryGeoJson)
            .HasColumnName("boundary")
            .HasColumnType("geography(MultiPolygon, 4326)")
            .HasConversion(boundaryConverter)
            .IsRequired();

        // CenterPoint stored as PostGIS geography (Point, 4326)
        builder.Property(x => x.CenterPoint)
            .HasColumnName("center_point")
            .HasColumnType("geography(Point, 4326)")
            .HasConversion(centerPointConverter)
            .IsRequired();

        builder.HasIndex(x => x.MarketCode).IsUnique().HasDatabaseName("uq_operating_areas_market_code");
        
        // GiST index for spatial queries
        builder.HasIndex(x => x.CenterPoint).HasMethod("gist");
    }

    private static MultiPolygon? DeserializeMultiPolygon(string geoJson)
    {
        var serializer = NetTopologySuite.IO.GeoJsonSerializer.Create();
        using var reader = new System.IO.StringReader(geoJson);
        using var jsonReader = new Newtonsoft.Json.JsonTextReader(reader);
        return serializer.Deserialize<MultiPolygon>(jsonReader);
    }

    private static string SerializeMultiPolygon(MultiPolygon polygon)
    {
        var serializer = NetTopologySuite.IO.GeoJsonSerializer.Create();
        using var writer = new System.IO.StringWriter();
        serializer.Serialize(writer, polygon);
        return writer.ToString();
    }
}
