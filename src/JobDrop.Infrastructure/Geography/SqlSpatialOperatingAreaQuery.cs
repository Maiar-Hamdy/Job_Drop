using JobDrop.Application.Contracts.Geography;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Infrastructure.Geography;

/// <summary>
/// PostGIS implementation of IOperatingAreaQuery.
/// Uses parameterized raw SQL for spatial checks to avoid NTS value-converter LINQ translation issues,
/// keeping the Domain layer free of NetTopologySuite dependencies (Clean Architecture §6).
/// </summary>
public sealed class SqlSpatialOperatingAreaQuery : IOperatingAreaQuery
{
    private readonly IApplicationDbContext _db;

    public SqlSpatialOperatingAreaQuery(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<OperatingAreaInfo?> GetByMarketCodeAsync(string marketCode, CancellationToken cancellationToken)
    {
        return await _db.OperatingAreas.AsNoTracking()
            .Where(a => a.MarketCode == marketCode && a.IsActive)
            .Select(a => new OperatingAreaInfo(a.Id, a.MarketCode, a.Country, a.NameEn, a.NameAr, a.TimeZoneId))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OperatingAreaInfo>> ListActiveAsync(string? country, CancellationToken cancellationToken)
    {
        var q = _db.OperatingAreas.AsNoTracking().Where(a => a.IsActive);
        if (!string.IsNullOrEmpty(country))
            q = q.Where(a => a.Country == country);
            
        return await q.Select(a => new OperatingAreaInfo(a.Id, a.MarketCode, a.Country, a.NameEn, a.NameAr, a.TimeZoneId))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Uses PostGIS ST_Contains via parameterized raw SQL.
    /// </summary>
    public async Task<bool> ContainsPointAsync(Guid operatingAreaId, GeoPoint point, CancellationToken cancellationToken)
    {
        point.Validate();
        
        var sql = @"
            SELECT EXISTS (
                SELECT 1 FROM operating_areas 
                WHERE id = {0} AND is_active = true 
                AND ST_Contains(center_point, ST_SetSRID(ST_MakePoint({1}, {2}), 4326)::geography)
            )";
            
        return await _db.Database.SqlQueryRaw<bool>(sql, operatingAreaId, point.Longitude, point.Latitude)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Uses PostGIS ST_Contains via parameterized raw SQL to find the area containing the point.
    /// </summary>
    public async Task<OperatingAreaInfo?> FindAreaForPointAsync(GeoPoint point, CancellationToken cancellationToken)
    {
        point.Validate();
        
        var sql = @"
            SELECT id, market_code, country, name_en, name_ar, time_zone_id
            FROM operating_areas
            WHERE is_active = true 
              AND ST_Contains(center_point, ST_SetSRID(ST_MakePoint({0}, {1}), 4326)::geography)
            LIMIT 1";
            
        return await _db.Database.SqlQueryRaw<OperatingAreaInfo>(sql, point.Longitude, point.Latitude)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
