var builder = DistributedApplication.CreateBuilder(args);

var sqlServer = builder.AddSqlServer("sql").WithDataVolume();
var database = sqlServer.AddDatabase("fitnessclub");
var rabbit = builder.AddRabbitMQ("rabbitmq").WithManagementPlugin().WithDataVolume();

var api = builder.AddProject<Projects.FitnessClub_Api>("fitnessclub-api")
    .WithReference(database)
    .WithReference(rabbit)
    .WaitFor(database)
    .WaitFor(rabbit)
    .WithHttpHealthCheck("/health")
    .WithUrlForEndpoint("http", url =>
    {
        url.DisplayText = "Scalar (OpenAPI UI)";
        url.Url = "/scalar";
    });

var generator = builder.AddProject<Projects.FitnessClub_Generator>("fitnessclub-generator")
    .WithReference(rabbit)
    .WaitFor(rabbit)
    .WaitFor(api);

foreach (var key in new[] { "Count", "ClientIds", "TrainerIds" })
{
    if (builder.Configuration[$"Generator:{key}"] is { } value)
        generator.WithEnvironment($"Generator__{key}", value);
}

builder.Build().Run();
