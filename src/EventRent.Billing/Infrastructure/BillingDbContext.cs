using Microsoft.EntityFrameworkCore;

namespace EventRent.Billing.Infrastructure;

public sealed class BillingDbContext(DbContextOptions<BillingDbContext> options) : DbContext(options)
{
    public DbSet<InvoiceRow> Invoices => Set<InvoiceRow>();
    public DbSet<InvoiceLineRow> Lines => Set<InvoiceLineRow>();
    public DbSet<PaymentRow> Payments => Set<PaymentRow>();
    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<InvoiceRow>().HasKey(x => x.Id);
        model.Entity<InvoiceRow>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<InvoiceRow>().HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<InvoiceLineRow>().HasKey(x => x.Id);
        model.Entity<PaymentRow>().HasKey(x => x.Id);
        model.Entity<InvoiceRow>().HasIndex(x => x.OrderId).IsUnique();
    }
}

public sealed class InvoiceRow
{
    public string Id { get; set; } = "";
    public string Number { get; set; } = "";
    public string OrderId { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string CustomerEmail { get; set; } = "";
    public int RentalDays { get; set; }
    public decimal Subtotal { get; set; }
    public decimal Deposit { get; set; }
    public decimal TotalDue { get; set; }
    public decimal AmountPaid { get; set; }
    public string Currency { get; set; } = "EUR";
    public string State { get; set; } = "Draft";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? IssuedAt { get; set; }
    public List<InvoiceLineRow> Lines { get; set; } = [];
    public List<PaymentRow> Payments { get; set; } = [];
}
public sealed class InvoiceLineRow
{
    public string Id { get; set; } = "";
    public string InvoiceId { get; set; } = "";
    public string EquipmentId { get; set; } = "";
    public string Description { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPricePerDay { get; set; }
}
public sealed class PaymentRow
{
    public string Id { get; set; } = "";
    public string InvoiceId { get; set; } = "";
    public decimal Amount { get; set; }
    public string Reference { get; set; } = "";
    public DateTimeOffset ReceivedAt { get; set; }
}
