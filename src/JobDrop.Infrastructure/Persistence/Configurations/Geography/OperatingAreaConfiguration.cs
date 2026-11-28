using JobDrop.Domain.Entities.Geography;
using JobDrop.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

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

        // GIS data stored as jsonb. Spatial calculations are handled by the external GIS API.
        builder.Property(x => x.BoundaryGeoJson)
            .HasColumnName("boundary_geojson")
            .HasColumnType("jsonb")
            .IsRequired();

        var geoPointConverter = new ValueConverter<GeoPoint, string>(
            v => System.Text.Json.JsonSerializer.Serialize(v),
            v => string.IsNullOrEmpty(v) ? new GeoPoint(0, 0) : System.Text.Json.JsonSerializer.Deserialize<GeoPoint>(v) ?? new GeoPoint(0, 0));

        builder.Property(x => x.CenterPoint)
            .HasColumnName("center_point")
            .HasColumnType("jsonb")
            .IsRequired()
            .HasConversion(geoPointConverter);

        builder.HasIndex(x => x.MarketCode).IsUnique().HasDatabaseName("uq_operating_areas_market_code");
    }
}
