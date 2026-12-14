using EventRent.BuildingBlocks.Results;
using EventRent.Contracts;
using EventRent.Orders.Domain;

namespace EventRent.Orders.Application;

public sealed record CreateOrderRequest(string CustomerName, string CustomerEmail, string EventName, string DeliveryAddress, DateOnly StartDate, DateOnly EndDate, IReadOnlyList<OrderLineRequest> Lines);
public sealed record OrderLineRequest(string EquipmentId, int Quantity);
public sealed record EquipmentView(string Id, string Name, string Description, string Category, decimal PricePerDay, int TotalQuantity, int AvailableQuantity);
public sealed record EquipmentAvailabilityView(string Id, string Name, int Stock, int Reserved, int Available);
public sealed record OrderView(string Id, string CustomerName, string CustomerEmail, string EventName, string DeliveryAddress, DateOnly StartDate, DateOnly EndDate, string State, decimal Subtotal, IReadOnlyList<RentalLineContract> Lines);
public sealed record EquipmentCatalogItem(string Id, string Name, string Description, string Category, decimal PricePerDay, int TotalQuantity, int MaintenanceQuantity);

public interface IOrdersRepository
{
    Task<IReadOnlyList<EquipmentCatalogItem>> ActiveEquipment(CancellationToken ct);
    Task<IReadOnlyList<Reservation>> Reservations(RentalPeriod period, CancellationToken ct);
    Task Add(RentalOrder order, CancellationToken ct);
    Task<RentalOrder?> Get(string id, CancellationToken ct);
    Task<IReadOnlyList<RentalOrder>> List(CancellationToken ct);
    Task Save(RentalOrder order, CancellationToken ct);
}

public sealed class OrdersService(IOrdersRepository repository)
{
    private static readonly SemaphoreSlim ReservationGate = new(1, 1);

    public async Task<IReadOnlyList<EquipmentView>> Equipment(CancellationToken ct) =>
        (await repository.ActiveEquipment(ct)).OrderBy(x => x.Name)
            .Select(x => new EquipmentView(x.Id, x.Name, x.Description, x.Category, x.PricePerDay,
                x.TotalQuantity, x.TotalQuantity - x.MaintenanceQuantity)).ToArray();

    public async Task<EquipmentView?> EquipmentById(string id, CancellationToken ct)
    {
        var item = (await repository.ActiveEquipment(ct)).SingleOrDefault(x => x.Id == id);
        return item is null ? null : new EquipmentView(item.Id, item.Name, item.Description, item.Category,
            item.PricePerDay, item.TotalQuantity, item.TotalQuantity - item.MaintenanceQuantity);
    }

    public async Task<Result<IReadOnlyList<EquipmentAvailabilityView>, OrderError>> Availability(
        DateOnly start, DateOnly end, CancellationToken ct)
    {
        var period = RentalPeriod.Create(start, end);
        if (period.IsFailure) return Result.Failure<IReadOnlyList<EquipmentAvailabilityView>, OrderError>(period.Error);
        var stock = await repository.ActiveEquipment(ct);
        var reservations = await repository.Reservations(period.Value, ct);
        var items = stock.Select(e =>
        {
            var reserved = reservations.Where(x => x.EquipmentId.Value == e.Id).Sum(x => x.Quantity);
            return new EquipmentAvailabilityView(e.Id, e.Name, e.TotalQuantity - e.MaintenanceQuantity,
                reserved, Math.Max(0, e.TotalQuantity - e.MaintenanceQuantity - reserved));
        }).ToArray();
        return Result.Success<IReadOnlyList<EquipmentAvailabilityView>, OrderError>(items);
    }

    public async Task<Result<OrderView, OrderError>> Create(CreateOrderRequest request, CancellationToken ct)
    {
        if (request.Lines is null || request.Lines.Count == 0)
            return Result.Failure<OrderView, OrderError>(new OrderError.InvalidInput("At least one equipment line is required."));
        var periodResult = RentalPeriod.Create(request.StartDate, request.EndDate);
        if (periodResult.IsFailure) return Result.Failure<OrderView, OrderError>(periodResult.Error);
        var catalog = await repository.ActiveEquipment(ct);
        var equipmentById = catalog.ToDictionary(x => x.Id);
        var lines = new List<RentalLine>();
        foreach (var input in request.Lines)
        {
            if (input is null)
                return Result.Failure<OrderView, OrderError>(new OrderError.InvalidInput("Equipment line cannot be null."));
            var id = EquipmentId.Create(input.EquipmentId);
            var quantity = Quantity.Create(input.Quantity);
            if (id.IsFailure) return Result.Failure<OrderView, OrderError>(id.Error);
            if (quantity.IsFailure) return Result.Failure<OrderView, OrderError>(quantity.Error);
            if (!equipmentById.TryGetValue(id.Value.Value, out var equipment))
                return Result.Failure<OrderView, OrderError>(new OrderError.NotFound($"Equipment '{input.EquipmentId}' was not found."));
            var price = UnitRentalPrice.Create(equipment.PricePerDay);
            if (price.IsFailure) return Result.Failure<OrderView, OrderError>(price.Error);
            lines.Add(new RentalLine(id.Value, equipment.Name, quantity.Value, price.Value));
        }

        var period = periodResult.Value;
        var availability = catalog.Select(x => new EquipmentAvailability(
            EquipmentId.Create(x.Id).Value, x.TotalQuantity - x.MaintenanceQuantity)).ToArray();
        await ReservationGate.WaitAsync(ct);
        try
        {
            var reservations = await repository.Reservations(period, ct);
            var checkedStock = OrderOperations.CheckAvailability(lines, period, availability, reservations);
            if (checkedStock.IsFailure) return Result.Failure<OrderView, OrderError>(checkedStock.Error);

            var created = RentalOrder.Create(request.CustomerName, request.CustomerEmail, request.EventName, request.DeliveryAddress, period, lines);
            if (created.IsFailure) return Result.Failure<OrderView, OrderError>(created.Error);
            var validated = created.Value.Validate();
            var confirmed = validated.Bind(x => x.Confirm());
            if (confirmed.IsFailure) return Result.Failure<OrderView, OrderError>(confirmed.Error);
            await repository.Add(confirmed.Value, ct);
            return confirmed.Map(ToView);
        }
        finally
        {
            ReservationGate.Release();
        }
    }

    public async Task<OrderView?> Get(string id, CancellationToken ct) =>
        (await repository.Get(id, ct)) is { } order ? ToView(order) : null;

    public async Task<IReadOnlyList<OrderView>> List(CancellationToken ct) =>
        (await repository.List(ct)).Select(ToView).ToArray();

    public async Task<Result<OrderView, OrderError>> Cancel(string id, CancellationToken ct)
    {
        var order = await repository.Get(id, ct);
        if (order is null) return Result.Failure<OrderView, OrderError>(new OrderError.NotFound("Rental order was not found."));
        var cancelled = order.Cancel();
        if (cancelled.IsFailure) return Result.Failure<OrderView, OrderError>(cancelled.Error);
        await repository.Save(cancelled.Value, ct);
        return Result.Success<OrderView, OrderError>(ToView(cancelled.Value));
    }

    public async Task<RentalOrderConfirmedIntegrationEvent?> GetConfirmedContract(string id, CancellationToken ct)
    {
        var order = await repository.Get(id, ct);
        return order is null || order.State is not RentalOrderState.Confirmed ? null : new(
            order.Id, order.CustomerName, order.CustomerEmail, order.EventName, order.DeliveryAddress,
            order.Period.Start, order.Period.End, ToView(order).Lines);
    }

    private static OrderView ToView(RentalOrder order) => new(order.Id, order.CustomerName, order.CustomerEmail, order.EventName,
        order.DeliveryAddress, order.Period.Start, order.Period.End, order.State.GetType().Name, order.Subtotal,
        order.Lines.Select(x => new RentalLineContract(x.EquipmentId.Value, x.Name, x.Quantity.Value, x.UnitPricePerDay.Value)).ToArray());
}
