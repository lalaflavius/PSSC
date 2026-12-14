using EventRent.Billing.Application;
using EventRent.Billing.Domain;
using EventRent.BuildingBlocks.FunctionalExtensions;
using EventRent.Contracts;
using EventRent.Fulfillment.Application;
using EventRent.Fulfillment.Domain;
using EventRent.Orders.Application;
using EventRent.Orders.Domain;

namespace EventRent.Orchestration;

public sealed record WorkflowView(OrderView Order, InvoiceView Invoice, DeliveryView Delivery);
public sealed record WorkflowError(string Context, string Message);

public sealed class RentalWorkflow(OrdersService orders, BillingService billing, FulfillmentService fulfillment)
{
    public async Task<(WorkflowView? Value, WorkflowError? Error)> CreateRentalOrder(CreateOrderRequest request, CancellationToken ct)
    {
        var created = (await orders.Create(request, ct)).MapError(e => new WorkflowError("Orders", e.Message));
        if (created.IsFailure) return (null, new("Orders", created.Error.Message));
        var orderEvent = await orders.GetConfirmedContract(created.Value.Id, ct);
        if (orderEvent is null) return (null, new("Orders", "Only confirmed orders can be invoiced."));
        var invoice = (await billing.Issue(orderEvent, ct)).MapError(e => new WorkflowError("Billing", e.Message));
        if (invoice.IsFailure) return (null, new("Billing", invoice.Error.Message));
        var invoiceEvent = new RentalInvoiceIssuedIntegrationEvent(
            invoice.Value.Id, orderEvent.OrderId, orderEvent.CustomerName, orderEvent.CustomerEmail,
            orderEvent.DeliveryAddress, orderEvent.StartDate, orderEvent.EndDate, orderEvent.Lines);
        var delivery = (await fulfillment.Request(invoiceEvent, ct)).MapError(e => new WorkflowError("Fulfillment", e.Message));
        if (delivery.IsFailure) return (null, new("Fulfillment", delivery.Error.Message));
        return (new(created.Value, invoice.Value, delivery.Value), null);
    }

    public async Task<(InvoiceView? Value, WorkflowError? Error)> IssueInvoice(string orderId, CancellationToken ct)
    {
        var order = await orders.GetConfirmedContract(orderId, ct);
        if (order is null) return (null, new("Orders", "Confirmed order was not found."));
        var result = (await billing.Issue(order, ct)).MapError(e => new WorkflowError("Billing", e.Message));
        return result.Match<(InvoiceView?, WorkflowError?)>(x => (x, null), e => (null, new("Billing", e.Message)));
    }

    public async Task<(InvoiceView? Value, WorkflowError? Error)> RegisterPayment(string invoiceId, PaymentRequest request, CancellationToken ct)
    {
        var paid = (await billing.Pay(invoiceId, request, ct)).MapError(e => new WorkflowError("Billing", e.Message));
        if (paid.IsFailure) return (null, new("Billing", paid.Error.Message));
        if (paid.Value.PaidEvent is { } integrationEvent)
        {
            var authorization = await fulfillment.MarkPaid(integrationEvent, ct);
            if (authorization.IsFailure) return (null, new("Fulfillment", authorization.Error.Message));
        }
        return (paid.Value.Invoice, null);
    }

    public async Task<(DeliveryView? Value, WorkflowError? Error)> DeliveryAction(
        string id, string action, InspectionRequest? inspection, CancellationToken ct)
    {
        var result = action switch
        {
            "prepare" => await fulfillment.Prepare(id, ct),
            "dispatch" => await fulfillment.Dispatch(id, ct),
            "confirm-delivery" => await fulfillment.ConfirmDelivery(id, ct),
            "schedule-collection" => await fulfillment.ScheduleCollection(id, ct),
            "collect" => await fulfillment.Collect(id, ct),
            "inspect" when inspection is not null => await fulfillment.Inspect(id, inspection, ct),
            "complete" => await fulfillment.Complete(id, ct),
            _ => EventRent.BuildingBlocks.Results.Result<DeliveryView, FulfillmentError>.Failure(new FulfillmentError.InvalidInput("Unknown delivery action."))
        };
        return result.Match<(DeliveryView?, WorkflowError?)>(x => (x, null), e => (null, new("Fulfillment", e.Message)));
    }

    public Task<IReadOnlyList<EquipmentView>> Equipment(CancellationToken ct) => orders.Equipment(ct);
    public Task<IReadOnlyList<OrderView>> Orders(CancellationToken ct) => orders.List(ct);
    public Task<OrderView?> Order(string id, CancellationToken ct) => orders.Get(id, ct);
    public Task<IReadOnlyList<InvoiceView>> Invoices(CancellationToken ct) => billing.List(ct);
    public Task<InvoiceView?> Invoice(string id, CancellationToken ct) => billing.Get(id, ct);
    public Task<IReadOnlyList<DeliveryView>> Deliveries(CancellationToken ct) => fulfillment.List(ct);
    public Task<DeliveryView?> Delivery(string id, CancellationToken ct) => fulfillment.Get(id, ct);
}
