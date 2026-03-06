using Dapper;
using MySqlConnector;

namespace LeasePdfGeneratorPOC;

public sealed class LeasePacketBuilder
{
    private readonly string _cs;
    public LeasePacketBuilder(string connectionString) => _cs = connectionString;

    public async Task<LeasePacket> BuildAsync(int leaseId, CancellationToken ct = default)
    {
        await using var conn = new MySqlConnection(_cs);
        await conn.OpenAsync(ct);

        var lease = await conn.QuerySingleAsync<dynamic>(
            "SELECT * FROM leases WHERE Id = @LeaseId",
            new { LeaseId = leaseId });

        var property = await conn.QuerySingleAsync<dynamic>(
            "SELECT * FROM properties WHERE Id = @PropertyId",
            new { PropertyId = (int)lease.PropertyId });

        var landlord = await conn.QuerySingleOrDefaultAsync<dynamic>(
            @"SELECT c.*
              FROM propertyowners po
              JOIN contacts c ON c.Id = po.ContactId
              WHERE po.PropertyId = @PropertyId AND po.IsPrimary = 1
              LIMIT 1",
            new { PropertyId = (int)lease.PropertyId });

        var tenants = (await conn.QueryAsync<dynamic>(
            @"SELECT c.*, lt.IsPrimary
              FROM leasetenants lt
              JOIN contacts c ON c.Id = lt.ContactId
              WHERE lt.LeaseId = @LeaseId
              ORDER BY lt.IsPrimary DESC, lt.Id ASC",
            new { LeaseId = leaseId })).ToList();

        var tenantIds = tenants.Select(t => (int)t.Id).ToArray();
        var pets = tenantIds.Length == 0
            ? new List<dynamic>()
            : (await conn.QueryAsync<dynamic>(
                "SELECT * FROM pets WHERE ContactId IN @Ids",
                new { Ids = tenantIds })).ToList();

        return LeasePacketComposer.Compose(leaseId, lease, property, landlord, tenants, pets);
    }
}
