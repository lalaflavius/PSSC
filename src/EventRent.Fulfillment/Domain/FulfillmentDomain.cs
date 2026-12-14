using EventRent.BuildingBlocks.DomainEvents;
using EventRent.BuildingBlocks.Results;

namespace EventRent.Fulfillment.Domain;

public abstract record FulfillmentError
{
    private protected FulfillmentError(string message) => Message = message;
    public string Message { get; }
    public sealed record InvalidInput(string Message) : FulfillmentError(Message);
    public sealed record NotFound(string Message) : FulfillmentError(Message);
    public sealed record InvalidState(string Message) : FulfillmentError(Message);
    public sealed record PaymentRequired(string Message) : FulfillmentError(Message);
}

public sealed record DeliveryId
{
    private DeliveryId(string value) => Value = value;
    public string Value { get; }
    public static Result<DeliveryId, FulfillmentError> Create(string value) => !string.IsNullOrWhiteSpace(value)
        ? Result.Success<DeliveryId, FulfillmentError>(new(value.Trim()))
        : Result.Failure<DeliveryId, FulfillmentError>(new FulfillmentError.InvalidInput("Delivery ID is required."));
}

public sealed record DeliveryAddress
{
    private DeliveryAddress(string value) => Value = value;
    public string Value { get; }
    public static Result<DeliveryAddress, FulfillmentError> Create(string value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length >= 8
        ? Result.Success<DeliveryAddress, FulfillmentError>(new(value.Trim()))
        : Result.Failure<DeliveryAddress, FulfillmentError>(new FulfillmentError.InvalidInput("Delivery address must include sufficient location detail."));
}

public sealed record DeliveryDate
{
    private DeliveryDate(DateOnly value) => Value = value;
    public DateOnly Value { get; }
    public static Result<DeliveryDate, FulfillmentError> Create(DateOnly value) => value >= DateOnly.FromDateTime(DateTime.UtcNow)
        ? Result.Success<DeliveryDate, FulfillmentError>(new(value))
        : Result.Failure<DeliveryDate, FulfillmentError>(new FulfillmentError.InvalidInput("Delivery date cannot be in the past."));
}

public sealed record CollectionDate
{
    private CollectionDate(DateOnly value) => Value = value;
    public DateOnly Value { get; }
    public static Result<CollectionDate, FulfillmentError> Create(DateOnly value, DateOnly delivery) => value >= delivery
        ? Result.Success<CollectionDate, FulfillmentError>(new(value))
        : Result.Failure<CollectionDate, FulfillmentError>(new FulfillmentError.InvalidInput("Collection date must not precede delivery."));
}

public sealed record EquipmentCondition
{
    private EquipmentCondition(string value) => Value = value;
    public string Value { get; }
    public static Result<EquipmentCondition, FulfillmentError> Create(string value) =>
        new[] { "Excellent", "Good", "Damaged", "Missing" }.FirstOrDefault(x => string.Equals(x, value, StringComparison.OrdinalIgnoreCase)) is { } valid
            ? Result.Success<EquipmentCondition, FulfillmentError>(new(valid))
            : Result.Failure<EquipmentCondition, FulfillmentError>(new FulfillmentError.InvalidInput("Equipment condition must be Excellent, Good, Damaged or Missing."));
}

public sealed record InspectionNotes
{
    private InspectionNotes(string value) => Value = value;
    public string Value { get; }
    public static Result<InspectionNotes, FulfillmentError> Create(string value) => !string.IsNullOrWhiteSpace(value)
        ? Result.Success<InspectionNotes, FulfillmentError>(new(value.Trim()))
        : Result.Failure<InspectionNotes, FulfillmentError>(new FulfillmentError.InvalidInput("Inspection notes are required."));
}

public sealed record DeliveryConfirmation
{
    private DeliveryConfirmation(string value) => Reference = value;
    public string Reference { get; }
    public static Result<DeliveryConfirmation, FulfillmentError> Create(string value) => !string.IsNullOrWhiteSpace(value)
        ? Result.Success<DeliveryConfirmation, FulfillmentError>(new(value.Trim()))
        : Result.Failure<DeliveryConfirmation, FulfillmentError>(new FulfillmentError.InvalidInput("Delivery confirmation reference is required."));
}

public sealed record Quantity
{
    private Quantity(int value) => Value = value;
    public int Value { get; }
    public static Result<Quantity, FulfillmentError> Create(int value) => value > 0
        ? Result.Success<Quantity, FulfillmentError>(new(value))
        : Result.Failure<Quantity, FulfillmentError>(new FulfillmentError.InvalidInput("Quantity must be greater than zero."));
}

public sealed record Inspection
{
    private Inspection(string condition, bool allReturned, string notes) { Condition = condition; AllReturned = allReturned; Notes = notes; }
    public string Condition { get; }
    public bool AllReturned { get; }
    public string Notes { get; }
    public static Result<Inspection, FulfillmentError> Create(string condition, bool allReturned, string notes)
    {
        var parsedCondition = EquipmentCondition.Create(condition);
        var parsedNotes = InspectionNotes.Create(notes);
        return parsedCondition.IsSuccess && parsedNotes.IsSuccess
            ? Result.Success<Inspection, FulfillmentError>(new(parsedCondition.Value.Value, allReturned, parsedNotes.Value.Value))
            : Result.Failure<Inspection, FulfillmentError>(parsedCondition.IsFailure ? parsedCondition.Error : parsedNotes.Error);
    }
}

public abstract record FulfillmentState
{
    private FulfillmentState() { }
    public sealed record DeliveryRequested : FulfillmentState;
    public sealed record EquipmentPrepared : FulfillmentState;
    public sealed record Dispatched : FulfillmentState;
    public sealed record Delivered : FulfillmentState;
    public sealed record CollectionScheduled : FulfillmentState;
    public sealed record Collected : FulfillmentState;
    public sealed record Inspected : FulfillmentState;
    public sealed record Completed : FulfillmentState;
}

public sealed record EquipmentDelivery(
    string Id, string InvoiceId, string OrderId, string CustomerName, string CustomerEmail,
    string Address, DateOnly DeliveryDate, DateOnly CollectionDate, IReadOnlyList<(string Id, string Name, int Quantity)> Lines,
    FulfillmentState State, bool InvoicePaid, Inspection? ReturnInspection)
{
    public IReadOnlyList<IDomainEvent> Events { get; init; } = [];
    public static Result<EquipmentDelivery, FulfillmentError> Request(
        string invoiceId, string orderId, string customer, string email, string address,
        DateOnly delivery, DateOnly collection, IReadOnlyList<(string Id, string Name, int Quantity)> lines) =>
        string.IsNullOrWhiteSpace(invoiceId) || string.IsNullOrWhiteSpace(orderId) ||
        string.IsNullOrWhiteSpace(customer) || string.IsNullOrWhiteSpace(email) || !email.Contains('@') ||
        lines is null || lines.Count == 0 || lines.Any(x => x.Quantity <= 0)
            ? Result.Failure<EquipmentDelivery, FulfillmentError>(new FulfillmentError.InvalidInput("Delivery request information is invalid."))
            : CreateValidated(invoiceId, orderId, customer, email, address, delivery, collection, lines);

    private static Result<EquipmentDelivery, FulfillmentError> CreateValidated(
        string invoiceId, string orderId, string customer, string email, string address,
        DateOnly delivery, DateOnly collection, IReadOnlyList<(string Id, string Name, int Quantity)> lines)
    {
        var parsedAddress = global::EventRent.Fulfillment.Domain.DeliveryAddress.Create(address);
        var parsedDelivery = global::EventRent.Fulfillment.Domain.DeliveryDate.Create(delivery);
        var parsedCollection = global::EventRent.Fulfillment.Domain.CollectionDate.Create(collection, delivery);
        if (parsedAddress.IsFailure) return Result.Failure<EquipmentDelivery, FulfillmentError>(parsedAddress.Error);
        if (parsedDelivery.IsFailure) return Result.Failure<EquipmentDelivery, FulfillmentError>(parsedDelivery.Error);
        if (parsedCollection.IsFailure) return Result.Failure<EquipmentDelivery, FulfillmentError>(parsedCollection.Error);
        var deliveryId = Guid.NewGuid().ToString("N");
        return Result.Success<EquipmentDelivery, FulfillmentError>(new EquipmentDelivery(deliveryId, invoiceId, orderId, customer, email,
            parsedAddress.Value.Value, delivery, collection, lines, new FulfillmentState.DeliveryRequested(), false, null)
            { Events = [new DeliveryRequested(orderId, DateTimeOffset.UtcNow)] });
    }

    public Result<EquipmentDelivery, FulfillmentError> MarkPaid() =>
        Result.Success<EquipmentDelivery, FulfillmentError>(this with { InvoicePaid = true });
    public Result<EquipmentDelivery, FulfillmentError> Prepare() => Transition<FulfillmentState.DeliveryRequested, FulfillmentState.EquipmentPrepared>();
    public Result<EquipmentDelivery, FulfillmentError> Dispatch() => !InvoicePaid
        ? Result.Failure<EquipmentDelivery, FulfillmentError>(new FulfillmentError.PaymentRequired("The invoice must be fully paid before dispatch."))
        : Transition<FulfillmentState.EquipmentPrepared, FulfillmentState.Dispatched>();
    public Result<EquipmentDelivery, FulfillmentError> ConfirmDelivery() => Transition<FulfillmentState.Dispatched, FulfillmentState.Delivered>();
    public Result<EquipmentDelivery, FulfillmentError> ScheduleCollection() => Transition<FulfillmentState.Delivered, FulfillmentState.CollectionScheduled>();
    public Result<EquipmentDelivery, FulfillmentError> Collect() => Transition<FulfillmentState.CollectionScheduled, FulfillmentState.Collected>();
    public Result<EquipmentDelivery, FulfillmentError> Inspect(Inspection inspection) => State is FulfillmentState.Collected
        ? Result.Success<EquipmentDelivery, FulfillmentError>(this with
        {
            State = new FulfillmentState.Inspected(), ReturnInspection = inspection,
            Events = [new EquipmentInspected(Id, inspection.Condition, inspection.AllReturned, DateTimeOffset.UtcNow)]
        })
        : Invalid("Equipment can only be inspected after collection.");
    public Result<EquipmentDelivery, FulfillmentError> Complete() => Transition<FulfillmentState.Inspected, FulfillmentState.Completed>();

    private Result<EquipmentDelivery, FulfillmentError> Transition<TCurrent, TNext>() where TCurrent : FulfillmentState where TNext : FulfillmentState, new()
    {
        if (State is not TCurrent) return Invalid($"Operation is not allowed from {State.GetType().Name}.");
        var next = new TNext();
        return Result.Success<EquipmentDelivery, FulfillmentError>(this with
        {
            State = next,
            Events = [EventForState(next)]
        });
    }

    private IDomainEvent EventForState(FulfillmentState state)
    {
        var now = DateTimeOffset.UtcNow;
        return state switch
        {
            FulfillmentState.EquipmentPrepared => new EquipmentPrepared(Id, now),
            FulfillmentState.Dispatched => new EquipmentDispatched(Id, now),
            FulfillmentState.Delivered => new EquipmentDelivered(Id, now),
            FulfillmentState.CollectionScheduled => new CollectionScheduled(Id, CollectionDate, now),
            FulfillmentState.Collected => new EquipmentCollected(Id, now),
            FulfillmentState.Completed => new FulfillmentCompleted(Id, now),
            _ => new DeliveryRequested(OrderId, now)
        };
    }
    private static Result<EquipmentDelivery, FulfillmentError> Invalid(string message) =>
        Result.Failure<EquipmentDelivery, FulfillmentError>(new FulfillmentError.InvalidState(message));
}

public sealed record DeliveryRequested(string OrderId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record EquipmentPrepared(string DeliveryId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record EquipmentDispatched(string DeliveryId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record EquipmentDelivered(string DeliveryId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record CollectionScheduled(string DeliveryId, DateOnly CollectionDate, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record EquipmentCollected(string DeliveryId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record EquipmentInspected(string DeliveryId, string Condition, bool AllReturned, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record FulfillmentCompleted(string DeliveryId, DateTimeOffset OccurredAt) : IDomainEvent;
