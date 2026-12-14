using EventRent.Billing.Domain;
using EventRent.Fulfillment.Domain;
using EventRent.Orders.Domain;
using EventRent.Billing.Application;
using EventRent.Billing.Infrastructure;
using EventRent.Fulfillment.Application;
using EventRent.Fulfillment.Infrastructure;
using EventRent.Orders.Application;
using EventRent.Orders.Infrastructure;
using EventRent.Orchestration;
using Microsoft.EntityFrameworkCore;
using Xunit;
using OrderQuantity = EventRent.Orders.Domain.Quantity;

namespace EventRent.Tests;

public sealed class DomainWorkflowTests
{
    [Fact]
    public void Rental_period_includes_both_calendar_days()
    {
        var period = RentalPeriod.Create(new DateOnly(2027, 6, 1), new DateOnly(2027, 6, 3));
        Assert.True(period.IsSuccess);
        Assert.Equal(3, period.Value.Days);
    }

    [Fact]
    public void Rental_period_rejects_end_before_start()
    {
        var period = RentalPeriod.Create(new DateOnly(2027, 6, 3), new DateOnly(2027, 6, 1));
        Assert.True(period.IsFailure);
    }

    [Fact]
    public void Reservations_only_reduce_stock_for_overlapping_periods()
    {
        var equipment = EquipmentId.Create("chairs").Value;
        var period = RentalPeriod.Create(new DateOnly(2027, 6, 1), new DateOnly(2027, 6, 3)).Value;
        var otherPeriod = RentalPeriod.Create(new DateOnly(2027, 6, 4), new DateOnly(2027, 6, 6)).Value;
        var line = new RentalLine(equipment, "Chair", OrderQuantity.Create(60).Value, UnitRentalPrice.Create(2m).Value);
        var stock = new[] { new EquipmentAvailability(equipment, 100) };
        var reservations = new[] { new Reservation(equipment, 60, otherPeriod) };
        var available = OrderOperations.CheckAvailability(new[] { line }, period, stock, reservations);
        Assert.True(available.IsSuccess);
    }

    [Fact]
    public void Overlapping_reservations_cannot_exceed_equipment_stock()
    {
        var equipment = EquipmentId.Create("chairs").Value;
        var period = RentalPeriod.Create(new DateOnly(2027, 6, 1), new DateOnly(2027, 6, 3)).Value;
        var line = new RentalLine(equipment, "Chair", OrderQuantity.Create(41).Value, UnitRentalPrice.Create(2m).Value);
        var stock = new[] { new EquipmentAvailability(equipment, 100) };
        var reservations = new[] { new Reservation(equipment, 60, period) };
        var available = OrderOperations.CheckAvailability(new[] { line }, period, stock, reservations);
        Assert.True(available.IsFailure);
    }

    [Fact]
    public void Duplicate_equipment_lines_are_aggregated_before_stock_validation()
    {
        var equipment = EquipmentId.Create("chairs").Value;
        var period = RentalPeriod.Create(new DateOnly(2027, 6, 1), new DateOnly(2027, 6, 2)).Value;
        var line = new RentalLine(equipment, "Chair", OrderQuantity.Create(60).Value, UnitRentalPrice.Create(2m).Value);
        var result = OrderOperations.CheckAvailability(new[] { line, line },
            period, new[] { new EquipmentAvailability(equipment, 100) }, Array.Empty<Reservation>());
        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Confirmed_orders_cannot_be_cancelled_after_invoice_and_delivery_are_started()
    {
        var period = RentalPeriod.Create(new DateOnly(2027, 8, 1), new DateOnly(2027, 8, 1)).Value;
        var line = new RentalLine(EquipmentId.Create("chairs").Value, "Chair",
            OrderQuantity.Create(1).Value, UnitRentalPrice.Create(2m).Value);
        var order = RentalOrder.Create("Test Customer", "test@example.test", "Test event", "10 Example Street", period, new[] { line }).Value;
        var confirmed = order.Validate().Value.Confirm().Value;
        Assert.True(confirmed.Cancel().IsFailure);
        Assert.IsType<RentalOrderState.Cancelled>(order.Validate().Value.Cancel().Value.State);
    }

    [Fact]
    public void Invoice_payment_supports_partial_then_full_but_rejects_overpayment()
    {
        var invoice = RentalInvoice.Create("order-1", "Example", "customer@example.test",
            new[] { new InvoiceLine("chairs", "Chair", 2, 10m) }, 2, .30m).Value.Issue().Value;
        var partial = invoice.RegisterPayment(10m);
        Assert.True(partial.IsSuccess);
        Assert.IsType<InvoiceState.PartiallyPaid>(partial.Value.State);
        Assert.True(partial.Value.RegisterPayment(100m).IsFailure);
        var paid = partial.Value.RegisterPayment(partial.Value.Balance);
        Assert.IsType<InvoiceState.Paid>(paid.Value.State);
        Assert.True(paid.Value.RegisterPayment(1m).IsFailure);
    }

    [Fact]
    public void Money_rejects_negative_amount_and_mixed_currency_addition()
    {
        Assert.True(Money.Create(-1m).IsFailure);
        var euros = Money.Create(4m, "EUR").Value;
        var dollars = Money.Create(3m, "USD").Value;
        Assert.True(euros.Add(dollars).IsFailure);
    }

    [Fact]
    public void Fulfillment_requires_payment_and_preparation_before_dispatch()
    {
        var delivery = EquipmentDelivery.Request("invoice", "order", "Customer", "c@example.test", "1 Main Street",
            new DateOnly(2027, 7, 1), new DateOnly(2027, 7, 3), new[] { ("chairs", "Chair", 10) }).Value;
        Assert.IsType<FulfillmentError.InvalidState>(delivery.MarkPaid().Value.Dispatch().Error);
        Assert.IsType<FulfillmentError.PaymentRequired>(delivery.Dispatch().Error);
        var unpaidPrepared = delivery.Prepare().Value;
        Assert.IsType<FulfillmentError.PaymentRequired>(unpaidPrepared.Dispatch().Error);
        var authorized = unpaidPrepared.MarkPaid().Value;
        Assert.IsType<FulfillmentState.Dispatched>(authorized.Dispatch().Value.State);
    }

    [Fact]
    public void Fulfillment_cannot_complete_before_return_inspection()
    {
        var delivery = EquipmentDelivery.Request("invoice", "order", "Customer", "c@example.test", "1 Main Street",
            new DateOnly(2027, 7, 1), new DateOnly(2027, 7, 3), new[] { ("chairs", "Chair", 10) }).Value;
        Assert.True(delivery.Complete().IsFailure);
        var completedPath = delivery.MarkPaid().Value.Prepare().Value.Dispatch().Value.ConfirmDelivery().Value
            .ScheduleCollection().Value.Collect().Value;
        Assert.True(completedPath.Complete().IsFailure);
        var inspection = Inspection.Create("Good", true, "All chairs returned in good condition.").Value;
        Assert.IsType<FulfillmentState.Completed>(completedPath.Inspect(inspection).Value.Complete().Value.State);
    }

    [Fact]
    public async Task Orders_database_initializes_and_seeds_catalog()
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<EventRent.Orders.Infrastructure.OrdersDbContext>()
            .UseSqlite(connection).Options;
        await using var db = new EventRent.Orders.Infrastructure.OrdersDbContext(options);
        await db.Database.EnsureCreatedAsync();
        Assert.Equal(10, await db.Equipment.CountAsync());
    }

    [Fact]
    public async Task Complete_rental_workflow_persists_each_context_and_enforces_payment_gate()
    {
        await using var ordersConnection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await using var billingConnection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await using var fulfillmentConnection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await ordersConnection.OpenAsync();
        await billingConnection.OpenAsync();
        await fulfillmentConnection.OpenAsync();
        var ordersOptions = new DbContextOptionsBuilder<OrdersDbContext>().UseSqlite(ordersConnection).Options;
        var billingOptions = new DbContextOptionsBuilder<BillingDbContext>().UseSqlite(billingConnection).Options;
        var fulfillmentOptions = new DbContextOptionsBuilder<FulfillmentDbContext>().UseSqlite(fulfillmentConnection).Options;
        await using var ordersDb = new OrdersDbContext(ordersOptions);
        await using var billingDb = new BillingDbContext(billingOptions);
        await using var fulfillmentDb = new FulfillmentDbContext(fulfillmentOptions);
        await ordersDb.Database.EnsureCreatedAsync();
        await billingDb.Database.EnsureCreatedAsync();
        await fulfillmentDb.Database.EnsureCreatedAsync();

        var workflow = new RentalWorkflow(
            new OrdersService(new EfOrdersRepository(ordersDb)),
            new BillingService(new EfBillingRepository(billingDb), new BillingOptions()),
            new FulfillmentService(new EfFulfillmentRepository(fulfillmentDb)));
        var created = await workflow.CreateRentalOrder(new CreateOrderRequest(
            "Demo Customer", "demo@example.test", "Test event", "10 Example Road",
            new DateOnly(2027, 5, 1), new DateOnly(2027, 5, 1),
            new[] { new OrderLineRequest("chairs", 10) }), CancellationToken.None);
        Assert.Null(created.Error);
        Assert.Equal("Confirmed", created.Value!.Order.State);
        Assert.Equal("Issued", created.Value.Invoice.State);
        Assert.Equal("DeliveryRequested", created.Value.Delivery.State);

        var exactRemainingStock = await new OrdersService(new EfOrdersRepository(ordersDb)).Create(new CreateOrderRequest(
            "Second Customer", "second@example.test", "Another event", "20 Example Road",
            new DateOnly(2027, 5, 1), new DateOnly(2027, 5, 1),
            new[] { new OrderLineRequest("chairs", 490) }), CancellationToken.None);
        Assert.True(exactRemainingStock.IsSuccess);
        var overReserved = await new OrdersService(new EfOrdersRepository(ordersDb)).Create(new CreateOrderRequest(
            "Third Customer", "third@example.test", "Overlapping event", "30 Example Road",
            new DateOnly(2027, 5, 1), new DateOnly(2027, 5, 1),
            new[] { new OrderLineRequest("chairs", 1) }), CancellationToken.None);
        Assert.True(overReserved.IsFailure);

        var unauthorized = await workflow.DeliveryAction(created.Value.Delivery.Id, "prepare", null, CancellationToken.None);
        Assert.Null(unauthorized.Error);
        var dispatchBeforePayment = await workflow.DeliveryAction(created.Value.Delivery.Id, "dispatch", null, CancellationToken.None);
        Assert.NotNull(dispatchBeforePayment.Error);

        var payment = await workflow.RegisterPayment(created.Value.Invoice.Id,
            new PaymentRequest(created.Value.Invoice.TotalDue, "TEST-PAYMENT"), CancellationToken.None);
        Assert.Null(payment.Error);
        var dispatched = await workflow.DeliveryAction(created.Value.Delivery.Id, "dispatch", null, CancellationToken.None);
        Assert.Null(dispatched.Error);
        Assert.True(dispatched.Value!.InvoicePaid);

        Assert.Null((await workflow.DeliveryAction(created.Value.Delivery.Id, "confirm-delivery", null, CancellationToken.None)).Error);
        Assert.Null((await workflow.DeliveryAction(created.Value.Delivery.Id, "schedule-collection", null, CancellationToken.None)).Error);
        Assert.Null((await workflow.DeliveryAction(created.Value.Delivery.Id, "collect", null, CancellationToken.None)).Error);
        Assert.Null((await workflow.DeliveryAction(created.Value.Delivery.Id, "inspect",
            new InspectionRequest("Good", true, "Items returned safely."), CancellationToken.None)).Error);
        var completed = await workflow.DeliveryAction(created.Value.Delivery.Id, "complete", null, CancellationToken.None);
        Assert.Null(completed.Error);
        Assert.Equal("Completed", completed.Value!.State);
    }
}
