using System.Text.Json;
using EventRent.Orders.Domain;
using Microsoft.EntityFrameworkCore;

namespace EventRent.Orders.Infrastructure;

public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    public DbSet<EquipmentRow> Equipment => Set<EquipmentRow>();
    public DbSet<OrderRow> Orders => Set<OrderRow>();
    public DbSet<OrderLineRow> OrderLines => Set<OrderLineRow>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<EquipmentRow>().HasKey(x => x.Id);
        model.Entity<OrderRow>().HasKey(x => x.Id);
        model.Entity<OrderLineRow>().HasKey(x => x.Id);
        model.Entity<OrderRow>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<EquipmentRow>().HasData(
            new EquipmentRow { Id="tables", Name="Banquet table", Description="Round table for 8 guests", Category="Furniture", PricePerDay=12m, TotalQuantity=120 },
            new EquipmentRow { Id="chairs", Name="Folding chair", Description="White event chair", Category="Furniture", PricePerDay=2m, TotalQuantity=500 },
            new EquipmentRow { Id="tent", Name="Event tent", Description="6x12m weather-resistant tent", Category="Outdoor", PricePerDay=180m, TotalQuantity=12 },
            new EquipmentRow { Id="sound", Name="Sound system", Description="PA speaker and mixer set", Category="Audio", PricePerDay=95m, TotalQuantity=15 },
            new EquipmentRow { Id="lights", Name="Lighting kit", Description="LED wash lighting kit", Category="Lighting", PricePerDay=65m, TotalQuantity=20 },
            new EquipmentRow { Id="projector", Name="Projector", Description="Full HD event projector", Category="Presentation", PricePerDay=55m, TotalQuantity=10 },
            new EquipmentRow { Id="screen", Name="Projection screen", Description="Portable 120 inch screen", Category="Presentation", PricePerDay=25m, TotalQuantity=10 },
            new EquipmentRow { Id="stage", Name="Stage deck", Description="Modular 2x1m stage platform", Category="Stage", PricePerDay=18m, TotalQuantity=40 },
            new EquipmentRow { Id="heater", Name="Patio heater", Description="Outdoor propane patio heater", Category="Outdoor", PricePerDay=38m, TotalQuantity=18 },
            new EquipmentRow { Id="tablecloth", Name="Tablecloth", Description="White linen tablecloth", Category="Decoration", PricePerDay=8m, TotalQuantity=150 });
    }
}

public sealed class EquipmentRow
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "";
    public decimal PricePerDay { get; set; }
    public int TotalQuantity { get; set; }
    public int MaintenanceQuantity { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class OrderRow
{
    public string Id { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string CustomerEmail { get; set; } = "";
    public string EventName { get; set; } = "";
    public string DeliveryAddress { get; set; } = "";
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string State { get; set; } = "";
    public List<OrderLineRow> Lines { get; set; } = [];

    public static OrderRow From(RentalOrder order) => new()
    {
        Id = order.Id, CustomerName = order.CustomerName, CustomerEmail = order.CustomerEmail, EventName = order.EventName,
        DeliveryAddress = order.DeliveryAddress, StartDate = order.Period.Start.ToDateTime(TimeOnly.MinValue),
        EndDate = order.Period.End.ToDateTime(TimeOnly.MinValue), CreatedAt = order.CreatedAt, State = order.State.GetType().Name,
        Lines = order.Lines.Select(x => new OrderLineRow { Id = Guid.NewGuid().ToString("N"), EquipmentId = x.EquipmentId.Value,
            Name = x.Name, Quantity = x.Quantity.Value, UnitPricePerDay = x.UnitPricePerDay.Value }).ToList()
    };

    public RentalOrder ToDomain() => new(Id, CustomerName, CustomerEmail, EventName, DeliveryAddress,
        RentalPeriod.Create(DateOnly.FromDateTime(StartDate), DateOnly.FromDateTime(EndDate)).Value,
        Lines.Select(x => new RentalLine(EquipmentId.Create(x.EquipmentId).Value, x.Name, Quantity.Create(x.Quantity).Value, UnitRentalPrice.Create(x.UnitPricePerDay).Value)).ToArray(),
        CreatedAt, State switch
        {
            "Confirmed" => new RentalOrderState.Confirmed(),
            "Validated" => new RentalOrderState.Validated(),
            "Cancelled" => new RentalOrderState.Cancelled(),
            _ => new RentalOrderState.Draft()
        });
}

public sealed class OrderLineRow
{
    public string Id { get; set; } = "";
    public string OrderId { get; set; } = "";
    public string EquipmentId { get; set; } = "";
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPricePerDay { get; set; }
}
