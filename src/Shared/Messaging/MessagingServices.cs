using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace HelloWorld.Messaging;

public static class MessagingServices
{
    public static IServiceCollection AddEventPublisher(this IServiceCollection services, string bootstrapServers)
    {
        AddProducer(services, bootstrapServers);
        services.TryAddSingleton<IEventPublisher, EventPublisher>();

        return services;
    }

    public static IServiceCollection AddEventConsumer<THandler>(this IServiceCollection services, ConsumerOptions options)
        where THandler : class, IMessageHandler
    {
        AddProducer(services, options.BootstrapServers);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<THandler>();
        services.AddSingleton<IHostedService>(provider => ActivatorUtilities.CreateInstance<EventConsumer<THandler>>(provider, options));

        return services;
    }

    // One producer per process: it is thread-safe and batches messages from all callers.
    private static void AddProducer(IServiceCollection services, string bootstrapServers) =>
        services.TryAddSingleton(_ => new ProducerBuilder<byte[]?, byte[]?>(new ProducerConfig
        {
            BootstrapServers = bootstrapServers,

            // Wait for all in-sync replicas, and stop the producer's own retries from duplicating or reordering.
            Acks = Acks.All,
            EnableIdempotence = true,

            // The default is five minutes, which is far too long for a caller to wait.
            MessageTimeoutMs = 5000,

            // Choose partitions as Java clients do, so every producer sends a key to the same place.
            Partitioner = Partitioner.Murmur2Random,
        }).Build());
}
