using ConstructionERP.Api.Authentication;
using ConstructionERP.Api.HealthChecks;
using ConstructionERP.Application.Security;
using ConstructionERP.Infrastructure;
using ConstructionERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCookieAuthentication(builder.Environment);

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

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.UseAuthentication();
app.UseAuthorization();

// After authorization on purpose: an unauthenticated caller should see 401, not a token error.
app.UseAntiforgeryValidation();

app.MapAuthenticationEndpoints();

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
