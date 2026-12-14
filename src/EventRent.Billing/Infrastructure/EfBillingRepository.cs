using EventRent.Billing.Application;
using EventRent.Billing.Domain;
using Microsoft.EntityFrameworkCore;

namespace EventRent.Billing.Infrastructure;

public sealed class EfBillingRepository(BillingDbContext db) : IBillingRepository
{
    public async Task<RentalInvoice?> GetByOrder(string orderId, CancellationToken ct)
    {
        var row = await db.Invoices.Include(x => x.Lines).SingleOrDefaultAsync(x => x.OrderId == orderId, ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<RentalInvoice?> Get(string id, CancellationToken ct)
    {
        var row = await db.Invoices.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<IReadOnlyList<RentalInvoice>> List(CancellationToken ct) =>
        (await db.Invoices.Include(x => x.Lines).OrderByDescending(x => x.CreatedAt).ToListAsync(ct))
            .Select(ToDomain).ToArray();

    public async Task Add(RentalInvoice invoice, CancellationToken ct)
    {
        db.Invoices.Add(ToRow(invoice));
        await db.SaveChangesAsync(ct);
    }

    public async Task RecordPayment(RentalInvoice invoice, decimal amount, string paymentId, string reference, CancellationToken ct)
    {
        var row = await db.Invoices.Include(x => x.Payments).SingleAsync(x => x.Id == invoice.Id, ct);
        row.AmountPaid = invoice.AmountPaid.Amount;
        row.State = invoice.State.GetType().Name;
        row.Payments.Add(new PaymentRow { Id = paymentId, Amount = amount, Reference = reference, ReceivedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
    }

    private static RentalInvoice ToDomain(InvoiceRow x) => new(x.Id, x.Number, x.OrderId, x.CustomerName, x.CustomerEmail,
        x.Lines.Select(y => new InvoiceLine(y.EquipmentId, y.Description, y.Quantity, y.UnitPricePerDay)).ToArray(),
        x.RentalDays, Money.Create(x.Subtotal, x.Currency).Value, Money.Create(x.Deposit, x.Currency).Value,
        Money.Create(x.TotalDue, x.Currency).Value, Money.Create(x.AmountPaid, x.Currency).Value, x.CreatedAt, x.IssuedAt,
        x.State switch
        {
            "Issued" => new InvoiceState.Issued(),
            "PartiallyPaid" => new InvoiceState.PartiallyPaid(),
            "Paid" => new InvoiceState.Paid(),
            _ => new InvoiceState.Draft()
        });

    private static InvoiceRow ToRow(RentalInvoice x) => new()
    {
        Id = x.Id, Number = x.Number, OrderId = x.OrderId, CustomerName = x.CustomerName, CustomerEmail = x.CustomerEmail,
        RentalDays = x.RentalDays, Subtotal = x.Subtotal.Amount, Deposit = x.Deposit.Amount, TotalDue = x.TotalDue.Amount,
        AmountPaid = x.AmountPaid.Amount, Currency = x.TotalDue.Currency, State = x.State.GetType().Name,
        CreatedAt = x.CreatedAt, IssuedAt = x.IssuedAt,
        Lines = x.Lines.Select(y => new InvoiceLineRow { Id = Guid.NewGuid().ToString("N"), EquipmentId = y.EquipmentId, Description = y.Description, Quantity = y.Quantity, UnitPricePerDay = y.UnitPricePerDay }).ToList()
    };
}
