using ConstructionERP.Application.Inventory;
using MassTransit;
using Microsoft.Extensions.Options;

namespace ConstructionERP.Api.Notifications;

/// <summary>SignalR hub always; MassTransit/RabbitMQ only when <c>Messaging:Enabled</c>.</summary>
public static class NotificationSetup
{
    public static void AddNotifications(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddSignalR();
        builder.Services.AddSingleton<ProcessedEventStore>();
        builder.Services.Configure<MessagingOptions>(
            builder.Configuration.GetSection(MessagingOptions.SectionName));

        var options = builder.Configuration.GetSection(MessagingOptions.SectionName)
            .Get<MessagingOptions>() ?? new MessagingOptions();
        if (!options.Enabled) return;

        builder.Services.AddMassTransit(bus =>
        {
            bus.AddConsumer<GoodsReceiptPostedConsumer>();

            bus.UsingRabbitMq((context, rabbit) =>
            {
                // Read from the bound options at bus-creation time (not captured above) so a
                // host that overrides configuration is honoured.
                var messaging = context.GetRequiredService<IOptions<MessagingOptions>>().Value;

                rabbit.Host(messaging.Host, messaging.Port, messaging.VirtualHost, host =>
                {
                    host.Username(messaging.Username);
                    host.Password(messaging.Password);
                });

                rabbit.UseMessageRetry(retry => retry.Exponential(
                    messaging.RetryLimit,
                    TimeSpan.FromSeconds(1),
                    TimeSpan.FromSeconds(30),
                    TimeSpan.FromSeconds(2)));

                rabbit.ConfigureEndpoints(context);
            });
        });

        // Replaces the no-op registered by AddApplication.
        builder.Services.AddScoped<IGoodsReceiptEventPublisher, MassTransitGoodsReceiptEventPublisher>();
    }

    public static void MapNotifications(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapHub<NotificationHub>(NotificationHub.Path);
    }
}
