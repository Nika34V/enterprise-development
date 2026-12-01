using FitnessClub.Generator;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;

var builder = Host.CreateApplicationBuilder(args);

var broker = builder.Configuration.GetConnectionString("rabbitmq")
    ?? throw new InvalidOperationException("Set ConnectionStrings__rabbitmq.");
var count = builder.Configuration.GetValue("Generator:Count", 10);
ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 1000);

builder.Services.AddSingleton(new ConnectionFactory
{
    Uri = new Uri(broker),
    AutomaticRecoveryEnabled = false
});
builder.Services.AddSingleton(new EnrollmentGenerator(ReadIds("ClientIds"), ReadIds("TrainerIds")));
builder.Services.AddSingleton(new GenerationSettings(count));
builder.Services.AddHostedService<EnrollmentPublisher>();

await builder.Build().RunAsync();

int[] ReadIds(string key)
{
    var rawIds = builder.Configuration[$"Generator:{key}"];
    if (rawIds is null)
        return Enumerable.Range(1, 10).ToArray();

    var ids = rawIds.Split(',', StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
    if (ids.Any(id => id <= 0))
        throw new InvalidOperationException($"Generator:{key} must contain positive IDs.");

    return ids;
}
