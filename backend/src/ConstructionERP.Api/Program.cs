using System.Text.Json.Serialization;
using ConstructionERP.Api.Authentication;
using ConstructionERP.Api.Authorization;
using ConstructionERP.Api.BackgroundJobs;
using ConstructionERP.Api.Finance;
using ConstructionERP.Api.HealthChecks;
using ConstructionERP.Api.Inventory;
using ConstructionERP.Api.Notifications;
using ConstructionERP.Api.Observability;
using ConstructionERP.Api.Parties;
using ConstructionERP.Api.Projects;
using ConstructionERP.Api.Validation;
using ConstructionERP.Application;
using ConstructionERP.Application.Security;
using ConstructionERP.Infrastructure;
using ConstructionERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddStructuredLogging();
builder.AddTelemetry();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BusinessExceptionHandler>();

// Enums travel as their names. An integer would make the API unreadable and would silently
// change meaning if a member were ever reordered.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCookieAuthentication(builder.Environment);
builder.Services.AddPermissionPolicies();

builder.AddBackgroundJobs();
builder.AddNotifications();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

builder.Services.AddOpenApi("v1", options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "Construction ERP API";
        document.Info.Version = "v1";
        document.Info.Description =
            "HTTP API for the Construction ERP modular monolith.";

        return Task.CompletedTask;
    });
});

builder.Services
    .AddHealthChecks()
    .AddDbContextCheck<ConstructionErpDbContext>("database", tags: ["ready"]);

var app = builder.Build();

// HTTPS is terminated by Nginx in production. Development runs plain HTTP on
// http://localhost:5080, so no HTTPS redirection is configured here. The authentication and
// antiforgery cookies are Secure-only outside Development (see AuthenticationSetup).

// First, so the correlation id and the request log line also cover the exception handler and
// every later middleware. Unhandled exceptions are logged at Error by the exception handler
// middleware (structured, with the exception), and the request line then reports a 500.
app.UseStructuredRequestLogging();

// Business-rule and constraint failures become problem documents here. Anything this handler
// does not recognise is rethrown, so a genuine fault still reaches the developer exception
// page in Development and a 500 elsewhere.
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.UseAuthentication();
app.UseAuthorization();

// After authorization on purpose: an unauthenticated caller should see 401, not a token error.
app.UseAntiforgeryValidation();

app.UseBackgroundJobs();
app.MapNotifications();

app.MapAuthenticationEndpoints();
app.MapProjectEndpoints();
app.MapPartyEndpoints();
app.MapExpenseEndpoints();
app.MapFinancialAccountEndpoints();
app.MapSupplierPaymentEndpoints();
app.MapCustomerReceivableEndpoints();
app.MapCustomerCollectionEndpoints();
app.MapCustomerFinanceSummaryEndpoints();
app.MapFinancialOpeningEntryEndpoints();
app.MapProductEndpoints();
app.MapUnitOfMeasureEndpoints();
app.MapWarehouseEndpoints();
app.MapStockMovementEndpoints();
app.MapStockDocumentEndpoints();
app.MapStockValuationEndpoints();
app.MapGoodsReceiptEndpoints();
app.MapSupplierReturnEndpoints();
app.MapProjectMaterialIssueEndpoints();
app.MapProjectMaterialReturnEndpoints();
app.MapMaterialSaleEndpoints();
app.MapCustomerReturnEndpoints();
app.MapImportEndpoints();

// Liveness: the process is running and can serve requests. It deliberately runs no
// dependency checks so that a database outage never triggers a restart loop.
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
}).AllowAnonymous();

// Readiness: the application can reach PostgreSQL and is fit to receive traffic.
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready"),
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
}).AllowAnonymous();

app.Run();

/// <summary>
/// Exposed so that WebApplicationFactory&lt;Program&gt; can host the API in integration tests.
/// </summary>
public partial class Program;
