using EventRent.Billing.Domain;
using EventRent.Contracts;
using EventRent.BuildingBlocks.Results;

namespace EventRent.Billing.Application;

public sealed record PaymentRequest(decimal Amount, string? Reference);
public sealed record InvoiceView(string Id, string Number, string OrderId, string CustomerName, string CustomerEmail,
    decimal Subtotal, decimal Deposit, decimal TotalDue, decimal AmountPaid, decimal Balance, string Currency, string State,
    IReadOnlyList<InvoiceLineView> Lines);
public sealed record InvoiceLineView(string EquipmentId, string Name, int Quantity, decimal UnitPricePerDay);

public interface IBillingRepository
{
    Task<RentalInvoice?> GetByOrder(string orderId, CancellationToken ct);
    Task<RentalInvoice?> Get(string id, CancellationToken ct);
    Task<IReadOnlyList<RentalInvoice>> List(CancellationToken ct);
    Task Add(RentalInvoice invoice, CancellationToken ct);
    Task RecordPayment(RentalInvoice invoice, decimal amount, string paymentId, string reference, CancellationToken ct);
}

public sealed class BillingService(IBillingRepository repository, IConfigurationOptions options)
{
    public async Task<Result<InvoiceView, BillingError>> Issue(RentalOrderConfirmedIntegrationEvent order, CancellationToken ct)
    {
        var existing = await repository.GetByOrder(order.OrderId, ct);
        if (existing is not null) return Result.Success<InvoiceView, BillingError>(View(existing));
        var period = order.EndDate.DayNumber - order.StartDate.DayNumber + 1;
        var created = RentalInvoice.Create(order.OrderId, order.CustomerName, order.CustomerEmail,
            order.Lines.Select(x => new InvoiceLine(x.EquipmentId, x.Name, x.Quantity, x.UnitPricePerDay)).ToArray(), period, options.DepositPercentage);
        if (created.IsFailure) return Result.Failure<InvoiceView, BillingError>(created.Error);
        var issued = created.Value.Issue();
        if (issued.IsFailure) return Result.Failure<InvoiceView, BillingError>(issued.Error);
        await repository.Add(issued.Value, ct);
        return Result.Success<InvoiceView, BillingError>(View(issued.Value));
    }

    public async Task<Result<(InvoiceView Invoice, InvoicePaidIntegrationEvent? PaidEvent), BillingError>> Pay(
        string id, PaymentRequest request, CancellationToken ct)
    {
        var invoice = await repository.Get(id, ct);
        if (invoice is null)
            return Result.Failure<(InvoiceView, InvoicePaidIntegrationEvent?), BillingError>(new BillingError.NotFound("Invoice was not found."));
        var paid = invoice.RegisterPayment(request.Amount);
        if (paid.IsFailure) return Result.Failure<(InvoiceView, InvoicePaidIntegrationEvent?), BillingError>(paid.Error);
        var paymentId = PaymentId.Create(Guid.NewGuid().ToString("N"));
        var reference = PaymentReference.Create(string.IsNullOrWhiteSpace(request.Reference) ? paymentId.Value.Value : request.Reference);
        if (paymentId.IsFailure) return Result.Failure<(InvoiceView, InvoicePaidIntegrationEvent?), BillingError>(paymentId.Error);
        if (reference.IsFailure) return Result.Failure<(InvoiceView, InvoicePaidIntegrationEvent?), BillingError>(reference.Error);
        await repository.RecordPayment(paid.Value, request.Amount, paymentId.Value.Value, reference.Value.Value, ct);
        var paidEvent = paid.Value.State is InvoiceState.Paid
            ? new InvoicePaidIntegrationEvent(paid.Value.Id, paid.Value.OrderId, DateTimeOffset.UtcNow)
            : null;
        return Result.Success<(InvoiceView, InvoicePaidIntegrationEvent?), BillingError>((View(paid.Value), paidEvent));
    }

    public async Task<IReadOnlyList<InvoiceView>> List(CancellationToken ct) =>
        (await repository.List(ct)).Select(View).ToArray();

    public async Task<InvoiceView?> Get(string id, CancellationToken ct) =>
        (await repository.Get(id, ct)) is { } invoice ? View(invoice) : null;

    private static InvoiceView View(RentalInvoice x) => new(x.Id, x.Number, x.OrderId, x.CustomerName, x.CustomerEmail,
        x.Subtotal.Amount, x.Deposit.Amount, x.TotalDue.Amount, x.AmountPaid.Amount, x.Balance, x.TotalDue.Currency,
        x.State.GetType().Name, x.Lines.Select(y => new InvoiceLineView(y.EquipmentId, y.Description, y.Quantity, y.UnitPricePerDay)).ToArray());
}

public interface IConfigurationOptions { decimal DepositPercentage { get; } }
public sealed class BillingOptions : IConfigurationOptions { public decimal DepositPercentage { get; set; } = 0.30m; }
