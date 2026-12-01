using System.Text.Json;
using FitnessClub.Contracts.Messaging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace FitnessClub.Generator;

internal sealed record GenerationSettings(int Count);

internal sealed class EnrollmentPublisher(
    ConnectionFactory factory,
    EnrollmentGenerator generator,
    GenerationSettings settings,
    IHostApplicationLifetime lifetime,
    ILogger<EnrollmentPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var firstDay = DateOnly.FromDateTime(DateTime.Today).AddDays(1);
        var messages = generator.Generate(settings.Count, firstDay).ToArray();
        var next = 0;
        var retryDelay = TimeSpan.FromSeconds(1);

        while (next < messages.Length && !stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                var options = new CreateChannelOptions(
                    publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true);
                await using var channel = await connection.CreateChannelAsync(options, stoppingToken);

                // Очередь и её параметры принадлежат принимающей стороне.
                await channel.QueueDeclarePassiveAsync(GeneratedEnrollment.QueueName, stoppingToken);

                while (next < messages.Length)
                {
                    var message = messages[next];
                    var properties = new BasicProperties
                    {
                        Persistent = true,
                        ContentType = "application/json",
                        MessageId = message.MessageId.ToString("D")
                    };

                    await channel.BasicPublishAsync(
                        exchange: "", routingKey: GeneratedEnrollment.QueueName, mandatory: true,
                        basicProperties: properties, body: JsonSerializer.SerializeToUtf8Bytes(message),
                        cancellationToken: stoppingToken);

                    next++;
                    retryDelay = TimeSpan.FromSeconds(1);
                    logger.LogInformation("RabbitMQ confirmed enrollment {MessageId} ({Sent}/{Total})",
                        message.MessageId, next, messages.Length);
                }
            }
            catch (Exception exception) when (IsRetryable(exception) && !stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("RabbitMQ publish will be retried in {Delay}s ({Error})",
                    retryDelay.TotalSeconds, exception.GetType().Name);
                await Task.Delay(retryDelay, stoppingToken);
                retryDelay = TimeSpan.FromSeconds(Math.Min(retryDelay.TotalSeconds * 2, 15));
            }
        }

        logger.LogInformation("Generation finished: {Count} enrollments confirmed by RabbitMQ", next);
        lifetime.StopApplication();
    }

    private static bool IsRetryable(Exception exception) => exception switch
    {
        OperationInterruptedException interrupted => interrupted.ShutdownReason?.ReplyCode is 404 or 320 or 541,
        BrokerUnreachableException or PublishException or IOException or TimeoutException => true,
        _ => false
    };
}
