using System.Text.Json.Serialization;
using FitnessClub.Api.ExceptionHandling;
using FitnessClub.Api.Messaging;
using FitnessClub.Application.DependencyInjection;
using FitnessClub.Infrastructure.MsSqlServer.DependencyInjection;
using Scalar.AspNetCore;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplicationServices();
builder.AddMsSqlServerPersistence("fitnessclub");
builder.AddServiceDefaults();

if (builder.Configuration.GetConnectionString("rabbitmq") is { } rabbitConnection)
{
    builder.Services.AddSingleton(new ConnectionFactory
    {
        Uri = new Uri(rabbitConnection),
        AutomaticRecoveryEnabled = false
    });
    builder.Services.AddScoped<GeneratedEnrollmentStore>();
    builder.Services.AddHostedService<EnrollmentConsumer>();
}

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddOpenApi();

var app = builder.Build();
await app.Services.ApplyMigrationsAsync();

app.UseExceptionHandler();
app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();
