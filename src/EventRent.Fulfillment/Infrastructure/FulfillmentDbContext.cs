using Microsoft.EntityFrameworkCore;

namespace EventRent.Fulfillment.Infrastructure;

public sealed class FulfillmentDbContext(DbContextOptions<FulfillmentDbContext> options) : DbContext(options)
{
    public DbSet<DeliveryRow> Deliveries => Set<DeliveryRow>();
    public DbSet<DeliveryLineRow> Lines => Set<DeliveryLineRow>();
    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<DeliveryRow>().HasKey(x => x.Id);
        model.Entity<DeliveryRow>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.DeliveryId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<DeliveryLineRow>().HasKey(x => x.Id);
        model.Entity<DeliveryRow>().HasIndex(x => x.InvoiceId).IsUnique();
    }
}
public sealed class DeliveryRow
{
    public string Id { get; set; } = "";
    public string InvoiceId { get; set; } = "";
    public string OrderId { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string CustomerEmail { get; set; } = "";
    public string Address { get; set; } = "";
    public DateTime DeliveryDate { get; set; }
    public DateTime CollectionDate { get; set; }
    public string State { get; set; } = "";
    public bool InvoicePaid { get; set; }
    public string? InspectionCondition { get; set; }
    public bool? AllReturned { get; set; }
    public string? InspectionNotes { get; set; }
    public DateTimeOffset? InspectedAt { get; set; }
    public List<DeliveryLineRow> Lines { get; set; } = [];
}
public sealed class DeliveryLineRow
{
    public string Id { get; set; } = "";
    public string DeliveryId { get; set; } = "";
    public string EquipmentId { get; set; } = "";
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
}
