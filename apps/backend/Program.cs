using System.Text.Json.Serialization;
using OrderTracker.Contracts.Health;
using OrderTracker.Endpoints.Orders;
using OrderTracker.Endpoints.WebSockets;
using OrderTracker.Interfaces.Orders;
using OrderTracker.OpenApi;
using OrderTracker.Services.Orders;
using OrderTracker.Services.WebSockets;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<IOrderStore, InMemoryOrderStore>();
builder.Services.AddSingleton<WebSocketSubscriptionRegistry>();
builder.Services.AddSingleton<WebSocketConnectionHandler>();
builder.Services.AddOpenApi(options =>
    options.AddOperationTransformer<ResponseExampleTransformer>());
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

if (app.Environment.IsDevelopment() || app.Environment.IsStaging())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.RoutePrefix = "swagger";
        options.SwaggerEndpoint("/openapi/v1.json", "Order Tracker v1");
    });
}

app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(30),
    KeepAliveTimeout = TimeSpan.FromSeconds(15)
});

app.MapGet("/health", () => TypedResults.Ok(new HealthResponse("Healthy")))
    .WithName("GetHealth")
    .WithSummary("Check API health")
    .WithDescription("Returns a small response when the API is ready to accept requests.")
    .WithTags("Health")
    .Produces<HealthResponse>(StatusCodes.Status200OK);

app.MapCreateOrderEndpoint();
app.MapGetOrderEndpoint();
app.MapAdvanceOrderEndpoint();
app.MapOrderSocketEndpoint();

app.Run();

public partial class Program;
