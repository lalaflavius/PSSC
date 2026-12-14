using EventRent.BuildingBlocks.DomainEvents;
using EventRent.BuildingBlocks.Results;

namespace EventRent.Orders.Domain;

public abstract record OrderError
{
    private protected OrderError(string message) => Message = message;
    public string Message { get; }
    public sealed record InvalidInput(string Message) : OrderError(Message);
    public sealed record Unavailable(string Message) : OrderError(Message);
    public sealed record NotFound(string Message) : OrderError(Message);
    public sealed record InvalidState(string Message) : OrderError(Message);
}

public sealed record RentalOrderId
{
    private RentalOrderId(string value) => Value = value;
    public string Value { get; }
    public static Result<RentalOrderId, OrderError> Create(string value) => !string.IsNullOrWhiteSpace(value)
        ? Result.Success<RentalOrderId, OrderError>(new(value.Trim()))
        : Result.Failure<RentalOrderId, OrderError>(new OrderError.InvalidInput("Rental order ID is required."));
}

public sealed record CustomerId
{
    private CustomerId(string value) => Value = value;
    public string Value { get; }
    public static Result<CustomerId, OrderError> Create(string value) => !string.IsNullOrWhiteSpace(value)
        ? Result.Success<CustomerId, OrderError>(new(value.Trim()))
        : Result.Failure<CustomerId, OrderError>(new OrderError.InvalidInput("Customer ID is required."));
}

public sealed record CustomerName
{
    private CustomerName(string value) => Value = value;
    public string Value { get; }
    public static Result<CustomerName, OrderError> Create(string value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length >= 2
        ? Result.Success<CustomerName, OrderError>(new(value.Trim()))
        : Result.Failure<CustomerName, OrderError>(new OrderError.InvalidInput("Customer name must contain at least two characters."));
}

public sealed record CustomerEmail
{
    private CustomerEmail(string value) => Value = value;
    public string Value { get; }
    public static Result<CustomerEmail, OrderError> Create(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Contains('@') && value.IndexOf('@') > 0 && value.LastIndexOf('.') > value.IndexOf('@') + 1
            ? Result.Success<CustomerEmail, OrderError>(new(value.Trim()))
            : Result.Failure<CustomerEmail, OrderError>(new OrderError.InvalidInput("Customer email is invalid."));
}

public sealed record EventName
{
    private EventName(string value) => Value = value;
    public string Value { get; }
    public static Result<EventName, OrderError> Create(string value) => !string.IsNullOrWhiteSpace(value)
        ? Result.Success<EventName, OrderError>(new(value.Trim()))
        : Result.Failure<EventName, OrderError>(new OrderError.InvalidInput("Event name is required."));
}

public sealed record DeliveryAddress
{
    private DeliveryAddress(string value) => Value = value;
    public string Value { get; }
    public static Result<DeliveryAddress, OrderError> Create(string value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length >= 8
        ? Result.Success<DeliveryAddress, OrderError>(new(value.Trim()))
        : Result.Failure<DeliveryAddress, OrderError>(new OrderError.InvalidInput("Delivery address must include sufficient location detail."));
}

public sealed record UnitRentalPrice
{
    private UnitRentalPrice(decimal value) => Value = value;
    public decimal Value { get; }
    public static Result<UnitRentalPrice, OrderError> Create(decimal value) => value >= 0
        ? Result.Success<UnitRentalPrice, OrderError>(new(value))
        : Result.Failure<UnitRentalPrice, OrderError>(new OrderError.InvalidInput("Unit rental price cannot be negative."));
}

public sealed record EquipmentCategory
{
    private EquipmentCategory(string value) => Value = value;
    public string Value { get; }
    public static Result<EquipmentCategory, OrderError> Create(string value) => !string.IsNullOrWhiteSpace(value)
        ? Result.Success<EquipmentCategory, OrderError>(new(value.Trim()))
        : Result.Failure<EquipmentCategory, OrderError>(new OrderError.InvalidInput("Equipment category is required."));
}

public sealed record Quantity
{
    private Quantity(int value) => Value = value;
    public int Value { get; }
    public static Result<Quantity, OrderError> Create(int value) => value > 0
        ? Result.Success<Quantity, OrderError>(new(value))
        : Result.Failure<Quantity, OrderError>(new OrderError.InvalidInput("Quantity must be greater than zero."));
}

public sealed record RentalPeriod
{
    private RentalPeriod(DateOnly start, DateOnly end) { Start = start; End = end; }
    public DateOnly Start { get; }
    public DateOnly End { get; }
    public int Days => End.DayNumber - Start.DayNumber + 1;
    public bool Overlaps(RentalPeriod other) => Start <= other.End && other.Start <= End;
    public static Result<RentalPeriod, OrderError> Create(DateOnly start, DateOnly end) =>
        end >= start && start >= DateOnly.FromDateTime(DateTime.UtcNow)
            ? Result.Success<RentalPeriod, OrderError>(new(start, end))
            : Result.Failure<RentalPeriod, OrderError>(new OrderError.InvalidInput("Rental period must start today or later and end no earlier than it starts."));
}

public sealed record EquipmentId
{
    private EquipmentId(string value) => Value = value;
    public string Value { get; }
    public static Result<EquipmentId, OrderError> Create(string value) =>
        !string.IsNullOrWhiteSpace(value)
            ? Result.Success<EquipmentId, OrderError>(new(value.Trim()))
            : Result.Failure<EquipmentId, OrderError>(new OrderError.InvalidInput("Equipment ID is required."));
}

public sealed record RentalLine(EquipmentId EquipmentId, string Name, Quantity Quantity, UnitRentalPrice UnitPricePerDay);
public sealed record EquipmentAvailability(EquipmentId EquipmentId, int AvailableQuantity);
public sealed record Reservation(EquipmentId EquipmentId, int Quantity, RentalPeriod Period);

public abstract record RentalOrderState
{
    private RentalOrderState() { }
    public sealed record Draft : RentalOrderState;
    public sealed record Validated : RentalOrderState;
    public sealed record Confirmed : RentalOrderState;
    public sealed record Cancelled : RentalOrderState;
}

public sealed record RentalOrder(
    string Id,
    string CustomerName,
    string CustomerEmail,
    string EventName,
    string DeliveryAddress,
    RentalPeriod Period,
    IReadOnlyList<RentalLine> Lines,
    DateTimeOffset CreatedAt,
    RentalOrderState State)
{
    public IReadOnlyList<IDomainEvent> Events { get; init; } = [];
    public decimal Subtotal => Lines.Sum(x => x.UnitPricePerDay.Value * x.Quantity.Value * Period.Days);

    public static Result<RentalOrder, OrderError> Create(
        string customerName, string customerEmail, string eventName, string address,
        RentalPeriod period, IReadOnlyList<RentalLine> lines)
    {
        var customer = global::EventRent.Orders.Domain.CustomerName.Create(customerName);
        var email = global::EventRent.Orders.Domain.CustomerEmail.Create(customerEmail);
        var eventTitle = global::EventRent.Orders.Domain.EventName.Create(eventName);
        var deliveryAddress = global::EventRent.Orders.Domain.DeliveryAddress.Create(address);
        if (customer.IsFailure) return Result.Failure<RentalOrder, OrderError>(customer.Error);
        if (email.IsFailure) return Result.Failure<RentalOrder, OrderError>(email.Error);
        if (eventTitle.IsFailure) return Result.Failure<RentalOrder, OrderError>(eventTitle.Error);
        if (deliveryAddress.IsFailure) return Result.Failure<RentalOrder, OrderError>(deliveryAddress.Error);
        if (lines is null || lines.Count == 0)
            return Result.Failure<RentalOrder, OrderError>(new OrderError.InvalidInput("At least one valid rental line is required."));
        var id = Guid.NewGuid().ToString("N");
        var order = new RentalOrder(
            id, customerName.Trim(), customerEmail.Trim(), eventName.Trim(),
            address.Trim(), period, lines, DateTimeOffset.UtcNow, new RentalOrderState.Draft())
        {
            Events = [new RentalOrderCreated(id, DateTimeOffset.UtcNow)]
        };
        return Result.Success<RentalOrder, OrderError>(order);
    }

    public Result<RentalOrder, OrderError> Validate() => State is RentalOrderState.Draft
        ? Result.Success<RentalOrder, OrderError>(this with
        {
            State = new RentalOrderState.Validated(),
            Events = [new RentalOrderValidated(Id, DateTimeOffset.UtcNow)]
        })
        : Result.Failure<RentalOrder, OrderError>(new OrderError.InvalidState("Only a draft order can be validated."));

    public Result<RentalOrder, OrderError> Confirm() => State is RentalOrderState.Validated
        ? Result.Success<RentalOrder, OrderError>(this with
        {
            State = new RentalOrderState.Confirmed(),
            Events = new IDomainEvent[]
            {
                new RentalOrderConfirmed(Id, Subtotal, DateTimeOffset.UtcNow)
            }.Concat(Lines.Select(x => (IDomainEvent)new EquipmentReserved(Id, x.EquipmentId.Value, x.Quantity.Value, Period, DateTimeOffset.UtcNow))).ToArray()
        })
        : Result.Failure<RentalOrder, OrderError>(new OrderError.InvalidState("Only a validated order can be confirmed."));

    public Result<RentalOrder, OrderError> Cancel() => State is RentalOrderState.Draft or RentalOrderState.Validated
        ? Result.Success<RentalOrder, OrderError>(this with
        {
            State = new RentalOrderState.Cancelled(),
            Events = [new RentalOrderCancelled(Id, DateTimeOffset.UtcNow)]
        })
        : Result.Failure<RentalOrder, OrderError>(new OrderError.InvalidState("Only draft or validated orders can be cancelled; confirmed orders already have an invoice and delivery request."));
}

public sealed record RentalOrderCreated(string OrderId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record RentalOrderValidated(string OrderId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record RentalOrderConfirmed(string OrderId, decimal Subtotal, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record RentalOrderCancelled(string OrderId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record EquipmentReserved(string OrderId, string EquipmentId, int Quantity, RentalPeriod Period, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record EquipmentAvailabilityChecked(DateTimeOffset OccurredAt) : IDomainEvent;

public static class OrderOperations
{
    public static Result<IReadOnlyList<Reservation>, OrderError> CheckAvailability(
        IReadOnlyList<RentalLine> requested,
        RentalPeriod period,
        IReadOnlyList<EquipmentAvailability> inventory,
        IReadOnlyList<Reservation> reservations)
    {
        var groupedLines = requested.GroupBy(x => x.EquipmentId)
            .Select(group => new
            {
                EquipmentId = group.Key,
                Name = group.First().Name,
                Quantity = group.Sum(x => x.Quantity.Value)
            }).ToArray();
        foreach (var line in groupedLines)
        {
            var stock = inventory.FirstOrDefault(x => x.EquipmentId == line.EquipmentId);
            if (stock is null)
                return Result.Failure<IReadOnlyList<Reservation>, OrderError>(
                    new OrderError.NotFound($"Equipment '{line.EquipmentId.Value}' was not found or is inactive."));
            var reserved = reservations.Where(x => x.EquipmentId == line.EquipmentId && x.Period.Overlaps(period)).Sum(x => x.Quantity);
            if (line.Quantity > stock.AvailableQuantity - reserved)
                return Result.Failure<IReadOnlyList<Reservation>, OrderError>(
                    new OrderError.Unavailable($"Insufficient availability for {line.Name}: requested {line.Quantity}, available {Math.Max(0, stock.AvailableQuantity - reserved)}."));
        }
        return Result.Success<IReadOnlyList<Reservation>, OrderError>(
            groupedLines.Select(x => new Reservation(x.EquipmentId, x.Quantity, period)).ToArray());
    }
}
