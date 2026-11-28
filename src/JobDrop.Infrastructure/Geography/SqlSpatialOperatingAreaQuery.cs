using JobDrop.Application.Contracts.Geography;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Infrastructure.Geography;

/// <summary>
/// Implementation of IOperatingAreaQuery.
/// NOTE: Spatial calculations (point-in-polygon, reverse geocoding) are handled 
/// by the external, separated GIS API. This class provides basic CRUD retrieval.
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
    /// TODO: Delegate to external GIS API for point-in-polygon check.
    /// For now, returns false as backend does not perform spatial math.
    /// </summary>
    public Task<bool> ContainsPointAsync(Guid operatingAreaId, GeoPoint point, CancellationToken cancellationToken)
    {
        // TODO: Call external GIS API: GET /api/gis/contains?areaId={operatingAreaId}&lat={point.Location.Location.Latitude}&lon={point.Location.Location.Longitude}
        return Task.FromResult(false);
    }

    /// <summary>
    /// TODO: Delegate to external GIS API for reverse geocoding.
    /// For now, returns null as backend does not perform spatial math.
    /// </summary>
    public Task<OperatingAreaInfo?> FindAreaForPointAsync(GeoPoint point, CancellationToken cancellationToken)
    {
        // TODO: Call external GIS API: GET /api/gis/find-area?lat={point.Location.Location.Latitude}&lon={point.Location.Location.Longitude}
        return Task.FromResult<OperatingAreaInfo?>(null);
    }
}


