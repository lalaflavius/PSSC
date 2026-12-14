using EventRent.Orders.Application;
using EventRent.Orders.Domain;
using Microsoft.EntityFrameworkCore;

namespace EventRent.Orders.Infrastructure;

public sealed class EfOrdersRepository(OrdersDbContext db) : IOrdersRepository
{
    public async Task<IReadOnlyList<EquipmentCatalogItem>> ActiveEquipment(CancellationToken ct) =>
        (await db.Equipment.Where(x => x.Active).ToListAsync(ct))
            .Select(x => new EquipmentCatalogItem(x.Id, x.Name, x.Description, x.Category, x.PricePerDay, x.TotalQuantity, x.MaintenanceQuantity))
            .ToArray();

    public async Task<IReadOnlyList<Reservation>> Reservations(RentalPeriod period, CancellationToken ct)
    {
        var rows = await db.Orders.Include(x => x.Lines)
            .Where(x => x.State == "Confirmed" &&
                x.StartDate <= period.End.ToDateTime(TimeOnly.MinValue) &&
                x.EndDate >= period.Start.ToDateTime(TimeOnly.MinValue))
            .ToListAsync(ct);
        return rows.SelectMany(order => order.Lines.Select(line => new Reservation(
            EquipmentId.Create(line.EquipmentId).Value,
            line.Quantity,
            RentalPeriod.Create(DateOnly.FromDateTime(order.StartDate), DateOnly.FromDateTime(order.EndDate)).Value)))
            .ToArray();
    }

    public async Task Add(RentalOrder order, CancellationToken ct)
    {
        db.Orders.Add(OrderRow.From(order));
        await db.SaveChangesAsync(ct);
    }

    public async Task<RentalOrder?> Get(string id, CancellationToken ct)
    {
        var row = await db.Orders.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        return row?.ToDomain();
    }

    public async Task<IReadOnlyList<RentalOrder>> List(CancellationToken ct) =>
        (await db.Orders.Include(x => x.Lines).OrderByDescending(x => x.CreatedAt).ToListAsync(ct))
            .Select(x => x.ToDomain()).ToArray();

    public async Task Save(RentalOrder order, CancellationToken ct)
    {
        var row = await db.Orders.SingleOrDefaultAsync(x => x.Id == order.Id, ct);
        if (row is null) return;
        row.State = order.State.GetType().Name;
        await db.SaveChangesAsync(ct);
    }
}
