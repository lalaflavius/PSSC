using EventRent.BuildingBlocks.DomainEvents;
using EventRent.BuildingBlocks.Results;

namespace EventRent.Billing.Domain;

public abstract record BillingError
{
    private protected BillingError(string message) => Message = message;
    public string Message { get; }
    public sealed record InvalidInput(string Message) : BillingError(Message);
    public sealed record NotFound(string Message) : BillingError(Message);
    public sealed record InvalidState(string Message) : BillingError(Message);
    public sealed record InvalidPayment(string Message) : BillingError(Message);
}

public sealed record InvoiceId
{
    private InvoiceId(string value) => Value = value;
    public string Value { get; }
    public static Result<InvoiceId, BillingError> Create(string value) => !string.IsNullOrWhiteSpace(value)
        ? Result.Success<InvoiceId, BillingError>(new(value.Trim()))
        : Result.Failure<InvoiceId, BillingError>(new BillingError.InvalidInput("Invoice ID is required."));
}

public sealed record InvoiceNumber
{
    private InvoiceNumber(string value) => Value = value;
    public string Value { get; }
    public static Result<InvoiceNumber, BillingError> Create(string value) => !string.IsNullOrWhiteSpace(value)
        ? Result.Success<InvoiceNumber, BillingError>(new(value.Trim()))
        : Result.Failure<InvoiceNumber, BillingError>(new BillingError.InvalidInput("Invoice number is required."));
}

public sealed record Currency
{
    private Currency(string code) => Code = code;
    public string Code { get; }
    public static Result<Currency, BillingError> Create(string code) => code is { Length: 3 } && code.All(char.IsLetter)
        ? Result.Success<Currency, BillingError>(new(code.ToUpperInvariant()))
        : Result.Failure<Currency, BillingError>(new BillingError.InvalidInput("Currency must be a 3-letter ISO code."));
}

public sealed record PaymentAmount
{
    private PaymentAmount(decimal value) => Value = value;
    public decimal Value { get; }
    public static Result<PaymentAmount, BillingError> Create(decimal value) => value > 0
        ? Result.Success<PaymentAmount, BillingError>(new(value))
        : Result.Failure<PaymentAmount, BillingError>(new BillingError.InvalidPayment("Payment must be positive."));
}

public sealed record PaymentId
{
    private PaymentId(string value) => Value = value;
    public string Value { get; }
    public static Result<PaymentId, BillingError> Create(string value) => !string.IsNullOrWhiteSpace(value)
        ? Result.Success<PaymentId, BillingError>(new(value.Trim()))
        : Result.Failure<PaymentId, BillingError>(new BillingError.InvalidInput("Payment ID is required."));
}

public sealed record PaymentReference
{
    private PaymentReference(string value) => Value = value;
    public string Value { get; }
    public static Result<PaymentReference, BillingError> Create(string value) => !string.IsNullOrWhiteSpace(value)
        ? Result.Success<PaymentReference, BillingError>(new(value.Trim()))
        : Result.Failure<PaymentReference, BillingError>(new BillingError.InvalidInput("Payment reference is required."));
}

public sealed record Deposit
{
    private Deposit(decimal amount) => Amount = amount;
    public decimal Amount { get; }
    public static Result<Deposit, BillingError> Create(decimal amount) => amount >= 0
        ? Result.Success<Deposit, BillingError>(new(decimal.Round(amount, 2, MidpointRounding.AwayFromZero)))
        : Result.Failure<Deposit, BillingError>(new BillingError.InvalidInput("Deposit cannot be negative."));
}

public sealed record TaxRate
{
    private TaxRate(decimal value) => Value = value;
    public decimal Value { get; }
    public static Result<TaxRate, BillingError> Create(decimal value) => value is >= 0 and <= 1
        ? Result.Success<TaxRate, BillingError>(new(value))
        : Result.Failure<TaxRate, BillingError>(new BillingError.InvalidInput("Tax rate must be a percentage between 0 and 1."));
}

public sealed record Money
{
    private Money(decimal amount, string currency) { Amount = amount; Currency = currency; }
    public decimal Amount { get; }
    public string Currency { get; }
    public static Result<Money, BillingError> Create(decimal amount, string currency = "EUR")
    {
        var parsedCurrency = global::EventRent.Billing.Domain.Currency.Create(currency);
        return amount >= 0 && parsedCurrency.IsSuccess
            ? Result.Success<Money, BillingError>(new(decimal.Round(amount, 2, MidpointRounding.AwayFromZero), parsedCurrency.Value.Code))
            : Result.Failure<Money, BillingError>(new BillingError.InvalidInput("Money requires a non-negative amount and a 3-letter currency."));
    }
    public Result<Money, BillingError> Add(Money other) => Currency == other.Currency
        ? Create(Amount + other.Amount, Currency)
        : Result.Failure<Money, BillingError>(new BillingError.InvalidInput("Cannot add money with different currencies."));
}

public abstract record InvoiceState
{
    private InvoiceState() { }
    public sealed record Draft : InvoiceState;
    public sealed record Issued : InvoiceState;
    public sealed record PartiallyPaid : InvoiceState;
    public sealed record Paid : InvoiceState;
}

public sealed record InvoiceLine(string EquipmentId, string Description, int Quantity, decimal UnitPricePerDay);
public sealed record RentalInvoice(
    string Id, string Number, string OrderId, string CustomerName, string CustomerEmail,
    IReadOnlyList<InvoiceLine> Lines, int RentalDays, Money Subtotal, Money Deposit,
    Money TotalDue, Money AmountPaid, DateTimeOffset CreatedAt, DateTimeOffset? IssuedAt, InvoiceState State)
{
    public IReadOnlyList<IDomainEvent> Events { get; init; } = [];
    public decimal Balance => TotalDue.Amount - AmountPaid.Amount;
    public static Result<RentalInvoice, BillingError> Create(
        string orderId, string name, string email, IReadOnlyList<InvoiceLine> lines, int rentalDays, decimal depositPercent)
    {
        if (string.IsNullOrWhiteSpace(orderId) || string.IsNullOrWhiteSpace(name) || !email.Contains('@') ||
            lines is null || lines.Count == 0 || rentalDays <= 0 || depositPercent is < 0 or > 1 || lines.Any(x => x.Quantity <= 0 || x.UnitPricePerDay < 0))
            return Result.Failure<RentalInvoice, BillingError>(new BillingError.InvalidInput("Confirmed order data is invalid."));
        var subtotal = decimal.Round(lines.Sum(x => x.Quantity * x.UnitPricePerDay * rentalDays), 2);
        var deposit = decimal.Round(subtotal * depositPercent, 2);
        var invoice = new RentalInvoice(
            Guid.NewGuid().ToString("N"), $"ER-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..20],
            orderId, name, email, lines, rentalDays, Money.Create(subtotal).Value, Money.Create(deposit).Value,
            Money.Create(subtotal + deposit).Value, Money.Create(0).Value, DateTimeOffset.UtcNow, null, new InvoiceState.Draft())
        {
            Events = [new RentalInvoiceCreated(orderId, DateTimeOffset.UtcNow)]
        };
        return Result.Success<RentalInvoice, BillingError>(invoice);
    }

    public Result<RentalInvoice, BillingError> Issue() => State is InvoiceState.Draft
        ? Result.Success<RentalInvoice, BillingError>(this with
        {
            State = new InvoiceState.Issued(), IssuedAt = DateTimeOffset.UtcNow,
            Events = [new RentalInvoiceIssued(Id, OrderId, DateTimeOffset.UtcNow)]
        })
        : Result.Failure<RentalInvoice, BillingError>(new BillingError.InvalidState("Only draft invoices can be issued."));

    public Result<RentalInvoice, BillingError> RegisterPayment(decimal amount)
    {
        var paymentAmount = PaymentAmount.Create(amount);
        if (paymentAmount.IsFailure) return Result.Failure<RentalInvoice, BillingError>(paymentAmount.Error);
        if (State is InvoiceState.Draft or InvoiceState.Paid)
            return Result.Failure<RentalInvoice, BillingError>(new BillingError.InvalidState("Payment requires an issued invoice with an outstanding balance."));
        if (amount > Balance) return Result.Failure<RentalInvoice, BillingError>(new BillingError.InvalidPayment($"Payment exceeds outstanding balance of {Balance:0.00} {TotalDue.Currency}."));
        var paid = Money.Create(AmountPaid.Amount + amount, AmountPaid.Currency).Value;
        InvoiceState next = paid.Amount == TotalDue.Amount ? new InvoiceState.Paid() : new InvoiceState.PartiallyPaid();
        var now = DateTimeOffset.UtcNow;
        var emitted = next is InvoiceState.Paid
            ? new IDomainEvent[] { new PaymentRegistered(Id, amount, now), new RentalInvoicePaid(Id, now) }
            : new IDomainEvent[] { new PaymentRegistered(Id, amount, now), new RentalInvoicePartiallyPaid(Id, Balance - amount, now) };
        return Result.Success<RentalInvoice, BillingError>(this with { AmountPaid = paid, State = next, Events = emitted });
    }
}

public sealed record RentalInvoiceCreated(string OrderId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record RentalInvoiceIssued(string InvoiceId, string OrderId, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record PaymentRegistered(string InvoiceId, decimal Amount, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record RentalInvoicePartiallyPaid(string InvoiceId, decimal RemainingBalance, DateTimeOffset OccurredAt) : IDomainEvent;
public sealed record RentalInvoicePaid(string InvoiceId, DateTimeOffset OccurredAt) : IDomainEvent;
