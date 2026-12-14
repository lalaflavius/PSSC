namespace EventRent.Contracts;

public sealed record RentalLineContract(string EquipmentId, string Name, int Quantity, decimal UnitPricePerDay);

public sealed record RentalOrderConfirmedIntegrationEvent(
    string OrderId,
    string CustomerName,
    string CustomerEmail,
    string EventName,
    string DeliveryAddress,
    DateOnly StartDate,
    DateOnly EndDate,
    IReadOnlyList<RentalLineContract> Lines);

public sealed record RentalInvoiceIssuedIntegrationEvent(
    string InvoiceId,
    string OrderId,
    string CustomerName,
    string CustomerEmail,
    string DeliveryAddress,
    DateOnly DeliveryDate,
    DateOnly CollectionDate,
    IReadOnlyList<RentalLineContract> Lines);

public sealed record InvoicePaidIntegrationEvent(string InvoiceId, string OrderId, DateTimeOffset PaidAt);
