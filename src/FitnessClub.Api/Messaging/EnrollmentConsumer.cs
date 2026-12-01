using System.Text.Json;
using FitnessClub.Contracts.Exceptions;
using FitnessClub.Contracts.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace FitnessClub.Api.Messaging;

internal sealed class EnrollmentConsumer(
    ConnectionFactory factory,
    IServiceScopeFactory scopeFactory,
    ILogger<EnrollmentConsumer> logger) : BackgroundService
{
    private const string DeadLetterQueue = GeneratedEnrollment.QueueName + ".failed";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var retryDelay = TimeSpan.FromSeconds(1);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                channel.ChannelShutdownAsync += (_, _) =>
                {
                    closed.TrySetResult();
                    return Task.CompletedTask;
                };

                await channel.QueueDeclareAsync(DeadLetterQueue, durable: true, exclusive: false,
                    autoDelete: false, cancellationToken: stoppingToken);
                await channel.QueueDeclareAsync(GeneratedEnrollment.QueueName, durable: true, exclusive: false,
                    autoDelete: false, arguments: new Dictionary<string, object?>
                    {
                        ["x-queue-type"] = "quorum",
                        ["x-single-active-consumer"] = true,
                        ["x-delivery-limit"] = 5,
                        ["x-dead-letter-exchange"] = "",
                        ["x-dead-letter-routing-key"] = DeadLetterQueue,
                        ["x-dead-letter-strategy"] = "at-least-once",
                        ["x-overflow"] = "reject-publish"
                    }, cancellationToken: stoppingToken);
                await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += (_, delivery) => ReceiveAsync(channel, delivery, stoppingToken);
                consumer.UnregisteredAsync += (_, _) =>
                {
                    closed.TrySetResult();
                    return Task.CompletedTask;
                };
                await channel.BasicConsumeAsync(GeneratedEnrollment.QueueName, autoAck: false, consumer, stoppingToken);
                retryDelay = TimeSpan.FromSeconds(1);
                logger.LogInformation("Consuming RabbitMQ queue {Queue}", GeneratedEnrollment.QueueName);
                await closed.Task.WaitAsync(stoppingToken);
                logger.LogWarning("RabbitMQ consumer stopped. Reconnecting");
            }
            catch (Exception exception) when (IsRetryable(exception) && !stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("RabbitMQ connection will be retried in {Delay}s ({Error})",
                    retryDelay.TotalSeconds, exception.GetType().Name);
            }

            await Task.Delay(retryDelay, stoppingToken);
            retryDelay = TimeSpan.FromSeconds(Math.Min(retryDelay.TotalSeconds * 2, 15));
        }
    }

    private async Task ReceiveAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken cancellationToken)
    {
        GeneratedEnrollment? message = null;
        int? enrollmentId;

        try
        {
            message = JsonSerializer.Deserialize<GeneratedEnrollment>(delivery.Body.Span);
            if (message is null || message.MessageId == Guid.Empty || message.Enrollment is null)
                throw new JsonException("Missing message ID or enrollment.");

            await using var scope = scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<GeneratedEnrollmentStore>();
            enrollmentId = await store.SaveAsync(message, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or InvalidRequestException)
        {
            logger.LogWarning(exception, "Sending invalid enrollment {MessageId} to {Queue}",
                message?.MessageId, DeadLetterQueue);
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, cancellationToken);
            return;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Could not save enrollment {MessageId}. Requesting redelivery", message?.MessageId);
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: true, cancellationToken);
            return;
        }

        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
        if (enrollmentId is int id)
            logger.LogInformation("Saved enrollment {EnrollmentId} from message {MessageId}", id, message.MessageId);
        else
            logger.LogInformation("Enrollment message {MessageId} was already processed", message.MessageId);
    }

    private static bool IsRetryable(Exception exception) => exception switch
    {
        OperationInterruptedException interrupted => interrupted.ShutdownReason?.ReplyCode is 320 or 541,
        BrokerUnreachableException or IOException or TimeoutException => true,
        _ => false
    };
}
