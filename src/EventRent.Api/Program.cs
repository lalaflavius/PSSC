using EventRent.Billing.Application;
using EventRent.Billing.Infrastructure;
using EventRent.Fulfillment.Application;
using EventRent.Fulfillment.Infrastructure;
using EventRent.Orders.Application;
using EventRent.Orders.Infrastructure;
using EventRent.Orchestration;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var dataDirectory = Path.Combine(builder.Environment.ContentRootPath, "data");
Directory.CreateDirectory(dataDirectory);
builder.Services.AddDbContext<OrdersDbContext>(options => options.UseSqlite($"Data Source={Path.Combine(dataDirectory, "eventrent-orders.db")}"));
builder.Services.AddDbContext<BillingDbContext>(options => options.UseSqlite($"Data Source={Path.Combine(dataDirectory, "eventrent-billing.db")}"));
builder.Services.AddDbContext<FulfillmentDbContext>(options => options.UseSqlite($"Data Source={Path.Combine(dataDirectory, "eventrent-fulfillment.db")}"));
builder.Services.AddSingleton(_ => new BillingOptions
{
    DepositPercentage = decimal.TryParse(
        builder.Configuration["Billing:DepositPercentage"],
        System.Globalization.NumberStyles.Number,
        System.Globalization.CultureInfo.InvariantCulture,
        out var configuredDeposit) && configuredDeposit is >= 0 and <= 1
            ? configuredDeposit
            : 0.30m
});
builder.Services.AddSingleton<IConfigurationOptions>(sp => sp.GetRequiredService<BillingOptions>());
builder.Services.AddScoped<OrdersService>();
builder.Services.AddScoped<EventRent.Orders.Application.IOrdersRepository, EventRent.Orders.Infrastructure.EfOrdersRepository>();
builder.Services.AddScoped<BillingService>();
builder.Services.AddScoped<EventRent.Billing.Application.IBillingRepository, EventRent.Billing.Infrastructure.EfBillingRepository>();
builder.Services.AddScoped<FulfillmentService>();
builder.Services.AddScoped<EventRent.Fulfillment.Application.IFulfillmentRepository, EventRent.Fulfillment.Infrastructure.EfFulfillmentRepository>();
builder.Services.AddScoped<RentalWorkflow>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = "EventRent API", Version = "v1", Description = "Gestionarea închirierii echipamentelor pentru evenimente." });
});

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    await services.GetRequiredService<OrdersDbContext>().Database.EnsureCreatedAsync();
    await services.GetRequiredService<BillingDbContext>().Database.EnsureCreatedAsync();
    await services.GetRequiredService<FulfillmentDbContext>().Database.EnsureCreatedAsync();
}

app.UseSwagger();
app.UseSwaggerUI();
app.MapGet("/", () => Results.Redirect("/swagger"));
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

var api = app.MapGroup("/api");
api.MapGet("/equipment", async (RentalWorkflow flow, CancellationToken ct) => Results.Ok(await flow.Equipment(ct)))
    .WithTags("Orders").WithSummary("Listă echipamente active din catalog");
api.MapGet("/equipment/availability", async (DateOnly startDate, DateOnly endDate, OrdersService service, CancellationToken ct) =>
{
    var result = await service.Availability(startDate, endDate, ct);
    return result.Match<IResult>(Results.Ok, e => ErrorResult(new WorkflowError("Orders", e.Message)));
}).WithTags("Orders").WithSummary("Verifică disponibilitatea în interval calendaristic inclusiv");
api.MapGet("/equipment/{id}", async (string id, OrdersService service, CancellationToken ct) =>
    await service.EquipmentById(id, ct) is { } item ? Results.Ok(item) : Results.NotFound(new { error = "Echipamentul nu a fost găsit." }))
    .WithTags("Orders");
api.MapPost("/orders", async (EventRent.Orders.Application.CreateOrderRequest request, RentalWorkflow flow, CancellationToken ct) =>
{
    var result = await flow.CreateRentalOrder(request, ct);
    return result.Error is null ? Results.Created($"/api/orders/{result.Value!.Order.Id}", result.Value) : ErrorResult(result.Error);
}).WithTags("Orders").WithSummary("Creează și confirmă comanda, emite factura și solicită livrarea");
api.MapGet("/orders", async (RentalWorkflow flow, CancellationToken ct) => Results.Ok(await flow.Orders(ct))).WithTags("Orders");
api.MapGet("/orders/{id}", async (string id, RentalWorkflow flow, CancellationToken ct) =>
    await flow.Order(id, ct) is { } order ? Results.Ok(order) : Results.NotFound(new { error = "Comanda nu a fost găsită." })).WithTags("Orders");
api.MapPost("/orders/{id}/cancel", async (string id, OrdersService service, CancellationToken ct) =>
{
    var result = await service.Cancel(id, ct);
    return result.Match<IResult>(x => Results.Ok(x), e => ErrorResult(new WorkflowError("Orders", e.Message)));
}).WithTags("Orders");

api.MapGet("/invoices", async (RentalWorkflow flow, CancellationToken ct) => Results.Ok(await flow.Invoices(ct))).WithTags("Billing");
api.MapGet("/invoices/{id}", async (string id, RentalWorkflow flow, CancellationToken ct) =>
    await flow.Invoice(id, ct) is { } invoice ? Results.Ok(invoice) : Results.NotFound(new { error = "Factura nu a fost găsită." })).WithTags("Billing");
api.MapPost("/orders/{id}/invoice", async (string id, RentalWorkflow flow, CancellationToken ct) =>
{
    var result = await flow.IssueInvoice(id, ct);
    return result.Error is null ? Results.Ok(result.Value) : ErrorResult(result.Error);
}).WithTags("Billing").WithSummary("Emite factura pentru o comandă confirmată");
api.MapPost("/invoices/{id}/payments", async (string id, PaymentRequest request, RentalWorkflow flow, CancellationToken ct) =>
{
    var result = await flow.RegisterPayment(id, request, ct);
    return result.Error is null ? Results.Ok(result.Value) : ErrorResult(result.Error);
}).WithTags("Billing").WithSummary("Înregistrează o plată simulată");

api.MapGet("/deliveries", async (RentalWorkflow flow, CancellationToken ct) => Results.Ok(await flow.Deliveries(ct))).WithTags("Fulfillment");
api.MapGet("/deliveries/{id}", async (string id, RentalWorkflow flow, CancellationToken ct) =>
    await flow.Delivery(id, ct) is { } delivery ? Results.Ok(delivery) : Results.NotFound(new { error = "Livrarea nu a fost găsită." })).WithTags("Fulfillment");
api.MapPost("/deliveries/{id}/prepare", (string id, RentalWorkflow flow, CancellationToken ct) => RunDeliveryAction(id, "prepare", null, flow, ct))
    .WithTags("Fulfillment");
api.MapPost("/deliveries/{id}/dispatch", (string id, RentalWorkflow flow, CancellationToken ct) => RunDeliveryAction(id, "dispatch", null, flow, ct))
    .WithTags("Fulfillment");
api.MapPost("/deliveries/{id}/confirm-delivery", (string id, RentalWorkflow flow, CancellationToken ct) => RunDeliveryAction(id, "confirm-delivery", null, flow, ct))
    .WithTags("Fulfillment");
api.MapPost("/deliveries/{id}/schedule-collection", (string id, RentalWorkflow flow, CancellationToken ct) => RunDeliveryAction(id, "schedule-collection", null, flow, ct))
    .WithTags("Fulfillment");
api.MapPost("/deliveries/{id}/collect", (string id, RentalWorkflow flow, CancellationToken ct) => RunDeliveryAction(id, "collect", null, flow, ct))
    .WithTags("Fulfillment");
api.MapPost("/deliveries/{id}/inspect", async (string id, InspectionRequest request, RentalWorkflow flow, CancellationToken ct) =>
    await RunDeliveryAction(id, "inspect", request, flow, ct)).WithTags("Fulfillment");
api.MapPost("/deliveries/{id}/complete", (string id, RentalWorkflow flow, CancellationToken ct) => RunDeliveryAction(id, "complete", null, flow, ct))
    .WithTags("Fulfillment");

app.Run();

static async Task<IResult> RunDeliveryAction(string id, string action, InspectionRequest? request, RentalWorkflow flow, CancellationToken ct)
{
    var result = await flow.DeliveryAction(id, action, request, ct);
    return result.Error is null ? Results.Ok(result.Value) : ErrorResult(result.Error);
}

static IResult ErrorResult(WorkflowError error)
{
    var status = error.Message.Contains("not found", StringComparison.OrdinalIgnoreCase) ? StatusCodes.Status404NotFound
        : error.Message.Contains("available", StringComparison.OrdinalIgnoreCase) || error.Message.Contains("state", StringComparison.OrdinalIgnoreCase) ||
          error.Message.Contains("paid", StringComparison.OrdinalIgnoreCase) || error.Message.Contains("exceeds", StringComparison.OrdinalIgnoreCase)
            ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest;
    return Results.Problem(statusCode: status, title: $"{error.Context} workflow failed", detail: error.Message);
}

public partial class Program { }
