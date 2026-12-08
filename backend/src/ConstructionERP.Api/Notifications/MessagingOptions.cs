namespace ConstructionERP.Api.Notifications;

/// <summary>Bound from the <c>Messaging</c> configuration section.</summary>
public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    /// <summary>
    /// Publishes integration events through MassTransit to RabbitMQ and consumes them. Off by
    /// default so the API (and its tests) need nothing beyond PostgreSQL.
    /// </summary>
    public bool Enabled { get; set; }

    public string Host { get; set; } = "localhost";

    public ushort Port { get; set; } = 5672;

    public string VirtualHost { get; set; } = "/";

    /// <summary>Supplied through environment or user secrets; never committed.</summary>
    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// How long a posting waits for the broker before giving up on the notification. Bounds the
    /// extra latency of a post while RabbitMQ is down.
    /// </summary>
    public int PublishTimeoutSeconds { get; set; } = 2;

    /// <summary>Redeliveries of a failing message before it is moved to the error queue.</summary>
    public int RetryLimit { get; set; } = 5;
}
