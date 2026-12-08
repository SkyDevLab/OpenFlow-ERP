using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenFlowErp.Core.Events;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Infrastructure.Outbox;

public sealed record OutboxSchemaRegistration(string Schema, Type ContextType);

public sealed record OutboxEventTypeRegistration(string EventType, Type ClrType);

public static class OutboxServiceCollectionExtensions
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public static IServiceCollection AddOutboxInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<OutboxOptions>()
            .Bind(configuration.GetSection(OutboxOptions.SectionName));

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<OutboxDispatcher>();
        services.AddHostedService(sp => sp.GetRequiredService<OutboxDispatcher>());

        return services;
    }

    public static IServiceCollection AddModuleOutbox<TContext>(
        this IServiceCollection services,
        string schema)
        where TContext : ModuleDbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        if (!services.Any(d => d.ServiceType == typeof(OutboxSchemaRegistration)
                && d.ImplementationInstance is OutboxSchemaRegistration r
                && string.Equals(r.Schema, schema, StringComparison.OrdinalIgnoreCase)))
        {
            services.AddSingleton(new OutboxSchemaRegistration(schema, typeof(TContext)));
        }

        return services;
    }

    public static IServiceCollection AddIntegrationEventHandler<TEvent, THandler>(this IServiceCollection services)
        where TEvent : class, IIntegrationEvent
        where THandler : class, IIntegrationEventHandler<TEvent>
    {
        ArgumentNullException.ThrowIfNull(services);

        var eventTypeName = typeof(TEvent).FullName ?? typeof(TEvent).Name;
        if (!services.Any(d => d.ServiceType == typeof(OutboxEventTypeRegistration)
                && d.ImplementationInstance is OutboxEventTypeRegistration r
                && string.Equals(r.EventType, eventTypeName, StringComparison.Ordinal)))
        {
            services.AddSingleton(new OutboxEventTypeRegistration(eventTypeName, typeof(TEvent)));
        }

        services.AddScoped<IIntegrationEventHandler<TEvent>, THandler>();
        return services;
    }

    public static OutboxMessage CreateOutboxMessage<TEvent>(TEvent integrationEvent)
        where TEvent : class, IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        return new OutboxMessage(
            integrationEvent.EventId,
            integrationEvent.EventType,
            JsonSerializer.Serialize(integrationEvent, SerializerOptions),
            integrationEvent.OccurredAtUtc);
    }
}
