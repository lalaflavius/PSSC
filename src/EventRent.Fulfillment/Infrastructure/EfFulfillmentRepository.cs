using EventRent.Fulfillment.Application;
using EventRent.Fulfillment.Domain;
using Microsoft.EntityFrameworkCore;

namespace EventRent.Fulfillment.Infrastructure;

public sealed class EfFulfillmentRepository(FulfillmentDbContext db) : IFulfillmentRepository
{
    public async Task<EquipmentDelivery?> GetByInvoice(string invoiceId, CancellationToken ct)
    {
        var row = await db.Deliveries.Include(x => x.Lines).SingleOrDefaultAsync(x => x.InvoiceId == invoiceId, ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<EquipmentDelivery?> Get(string idOrOrderId, CancellationToken ct)
    {
        var row = await db.Deliveries.Include(x => x.Lines)
            .SingleOrDefaultAsync(x => x.Id == idOrOrderId || x.OrderId == idOrOrderId, ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<IReadOnlyList<EquipmentDelivery>> List(CancellationToken ct) =>
        (await db.Deliveries.Include(x => x.Lines).OrderByDescending(x => x.DeliveryDate).ToListAsync(ct))
            .Select(ToDomain).ToArray();

    public async Task Add(EquipmentDelivery delivery, CancellationToken ct)
    {
        db.Deliveries.Add(ToRow(delivery));
        await db.SaveChangesAsync(ct);
    }

    public async Task Save(EquipmentDelivery delivery, CancellationToken ct)
    {
        var row = await db.Deliveries.SingleOrDefaultAsync(x => x.Id == delivery.Id, ct);
        if (row is null) return;
        row.State = delivery.State.GetType().Name;
        row.InvoicePaid = delivery.InvoicePaid;
        row.InspectionCondition = delivery.ReturnInspection?.Condition;
        row.AllReturned = delivery.ReturnInspection?.AllReturned;
        row.InspectionNotes = delivery.ReturnInspection?.Notes;
        row.InspectedAt = delivery.ReturnInspection is null ? null : DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static DeliveryRow ToRow(EquipmentDelivery d) => new()
    {
        Id = d.Id, InvoiceId = d.InvoiceId, OrderId = d.OrderId, CustomerName = d.CustomerName, CustomerEmail = d.CustomerEmail,
        Address = d.Address, DeliveryDate = d.DeliveryDate.ToDateTime(TimeOnly.MinValue), CollectionDate = d.CollectionDate.ToDateTime(TimeOnly.MinValue),
        State = d.State.GetType().Name, InvoicePaid = d.InvoicePaid,
        Lines = d.Lines.Select(x => new DeliveryLineRow { Id = Guid.NewGuid().ToString("N"), EquipmentId = x.Id, Name = x.Name, Quantity = x.Quantity }).ToList()
    };

    private static EquipmentDelivery ToDomain(DeliveryRow x) => new(x.Id, x.InvoiceId, x.OrderId, x.CustomerName, x.CustomerEmail, x.Address,
        DateOnly.FromDateTime(x.DeliveryDate), DateOnly.FromDateTime(x.CollectionDate),
        x.Lines.Select(y => (y.EquipmentId, y.Name, y.Quantity)).ToArray(),
        x.State switch
        {
            "EquipmentPrepared" => new FulfillmentState.EquipmentPrepared(),
            "Dispatched" => new FulfillmentState.Dispatched(),
            "Delivered" => new FulfillmentState.Delivered(),
            "CollectionScheduled" => new FulfillmentState.CollectionScheduled(),
            "Collected" => new FulfillmentState.Collected(),
            "Inspected" => new FulfillmentState.Inspected(),
            "Completed" => new FulfillmentState.Completed(),
            _ => new FulfillmentState.DeliveryRequested()
        }, x.InvoicePaid, x.InspectionCondition is null ? null : Inspection.Create(x.InspectionCondition, x.AllReturned ?? false, x.InspectionNotes ?? "Recorded inspection").Value);
}
