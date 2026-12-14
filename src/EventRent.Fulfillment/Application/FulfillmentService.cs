using EventRent.BuildingBlocks.Results;
using EventRent.Contracts;
using EventRent.Fulfillment.Domain;

namespace EventRent.Fulfillment.Application;

public sealed record InspectionRequest(string Condition, bool AllReturned, string Notes);
public sealed record DeliveryView(string Id, string InvoiceId, string OrderId, string CustomerName, string Address,
    DateOnly DeliveryDate, DateOnly CollectionDate, string State, bool InvoicePaid, string? InspectionCondition,
    bool? AllReturned, string? InspectionNotes, IReadOnlyList<(string EquipmentId, string Name, int Quantity)> Lines);

public interface IFulfillmentRepository
{
    Task<EquipmentDelivery?> GetByInvoice(string invoiceId, CancellationToken ct);
    Task<EquipmentDelivery?> Get(string idOrOrderId, CancellationToken ct);
    Task<IReadOnlyList<EquipmentDelivery>> List(CancellationToken ct);
    Task Add(EquipmentDelivery delivery, CancellationToken ct);
    Task Save(EquipmentDelivery delivery, CancellationToken ct);
}

public sealed class FulfillmentService(IFulfillmentRepository repository)
{
    public async Task<Result<DeliveryView, FulfillmentError>> Request(RentalInvoiceIssuedIntegrationEvent input, CancellationToken ct)
    {
        var existing = await repository.GetByInvoice(input.InvoiceId, ct);
        if (existing is not null) return Result.Success<DeliveryView, FulfillmentError>(View(existing));
        var requested = EquipmentDelivery.Request(input.InvoiceId, input.OrderId, input.CustomerName, input.CustomerEmail,
            input.DeliveryAddress, input.DeliveryDate, input.CollectionDate,
            input.Lines.Select(x => (x.EquipmentId, x.Name, x.Quantity)).ToArray());
        if (requested.IsFailure) return Result.Failure<DeliveryView, FulfillmentError>(requested.Error);
        await repository.Add(requested.Value, ct);
        return Result.Success<DeliveryView, FulfillmentError>(View(requested.Value));
    }

    public Task<Result<DeliveryView, FulfillmentError>> MarkPaid(InvoicePaidIntegrationEvent input, CancellationToken ct) =>
        Change(input.OrderId, d => d.InvoiceId == input.InvoiceId ? d.MarkPaid() :
            Result.Failure<EquipmentDelivery, FulfillmentError>(new FulfillmentError.NotFound("Payment does not match the delivery invoice.")), ct);

    public Task<Result<DeliveryView, FulfillmentError>> Prepare(string id, CancellationToken ct) => Change(id, x => x.Prepare(), ct);
    public Task<Result<DeliveryView, FulfillmentError>> Dispatch(string id, CancellationToken ct) => Change(id, x => x.Dispatch(), ct);
    public Task<Result<DeliveryView, FulfillmentError>> ConfirmDelivery(string id, CancellationToken ct) => Change(id, x => x.ConfirmDelivery(), ct);
    public Task<Result<DeliveryView, FulfillmentError>> ScheduleCollection(string id, CancellationToken ct) => Change(id, x => x.ScheduleCollection(), ct);
    public Task<Result<DeliveryView, FulfillmentError>> Collect(string id, CancellationToken ct) => Change(id, x => x.Collect(), ct);
    public Task<Result<DeliveryView, FulfillmentError>> Complete(string id, CancellationToken ct) => Change(id, x => x.Complete(), ct);

    public Task<Result<DeliveryView, FulfillmentError>> Inspect(string id, InspectionRequest request, CancellationToken ct)
    {
        if (request is null)
            return Task.FromResult(Result.Failure<DeliveryView, FulfillmentError>(
                new FulfillmentError.InvalidInput("Inspection details are required.")));
        var inspection = Inspection.Create(request.Condition, request.AllReturned, request.Notes);
        return inspection.IsFailure
            ? Task.FromResult(Result.Failure<DeliveryView, FulfillmentError>(inspection.Error))
            : Change(id, x => x.Inspect(inspection.Value), ct);
    }

    public async Task<IReadOnlyList<DeliveryView>> List(CancellationToken ct) =>
        (await repository.List(ct)).Select(View).ToArray();

    public async Task<DeliveryView?> Get(string id, CancellationToken ct) =>
        (await repository.Get(id, ct)) is { } delivery ? View(delivery) : null;

    private async Task<Result<DeliveryView, FulfillmentError>> Change(
        string id, Func<EquipmentDelivery, Result<EquipmentDelivery, FulfillmentError>> operation, CancellationToken ct)
    {
        var delivery = await repository.Get(id, ct);
        if (delivery is null) return Result.Failure<DeliveryView, FulfillmentError>(new FulfillmentError.NotFound("Delivery was not found."));
        var changed = operation(delivery);
        if (changed.IsFailure) return Result.Failure<DeliveryView, FulfillmentError>(changed.Error);
        await repository.Save(changed.Value, ct);
        return Result.Success<DeliveryView, FulfillmentError>(View(changed.Value));
    }

    private static DeliveryView View(EquipmentDelivery x) => new(x.Id, x.InvoiceId, x.OrderId, x.CustomerName, x.Address,
        x.DeliveryDate, x.CollectionDate, x.State.GetType().Name, x.InvoicePaid, x.ReturnInspection?.Condition,
        x.ReturnInspection?.AllReturned, x.ReturnInspection?.Notes,
        x.Lines.Select(y => (y.Id, y.Name, y.Quantity)).ToArray());
}
