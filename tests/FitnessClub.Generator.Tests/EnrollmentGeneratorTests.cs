using System.Text.Json;
using FitnessClub.Contracts.Messaging;
using FitnessClub.Generator;

namespace FitnessClub.Generator.Tests;

public sealed class EnrollmentGeneratorTests
{
    [Fact]
    public void Generate_ReturnsRequestedCountWithUniqueIdsAndValidTimeSlots()
    {
        int[] clientIds = [12, 21];
        int[] trainerIds = [15, 28];
        var firstDay = new DateOnly(2026, 12, 1);
        var generator = new EnrollmentGenerator(clientIds, trainerIds);

        var messages = generator.Generate(25, firstDay).ToArray();

        Assert.Equal(25, messages.Length);
        Assert.Equal(25, messages.Select(message => message.MessageId).Distinct().Count());
        Assert.Equal(firstDay, DateOnly.FromDateTime(messages[0].Enrollment.StartsAt));
        Assert.Equal(firstDay.AddDays(2), DateOnly.FromDateTime(messages[^1].Enrollment.StartsAt));

        Assert.All(messages, message =>
        {
            var enrollment = message.Enrollment;
            Assert.NotEqual(Guid.Empty, message.MessageId);
            Assert.Contains(enrollment.ClientId, clientIds);
            Assert.Contains(enrollment.TrainerId, trainerIds);
            Assert.True(Enum.IsDefined(enrollment.Hall));
            Assert.InRange(enrollment.EndsAt - enrollment.StartsAt,
                TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(45));
        });

        Assert.All(messages.Zip(messages.Skip(1)), pair =>
            Assert.True(pair.First.Enrollment.EndsAt <= pair.Second.Enrollment.StartsAt));
    }

    [Fact]
    public void GeneratedMessage_PreservesEnrollmentWhenSentAsJson()
    {
        var generator = new EnrollmentGenerator([12], [15]);
        var message = Assert.Single(generator.Generate(1, new DateOnly(2026, 12, 1)));

        var payload = JsonSerializer.SerializeToUtf8Bytes(message);
        var received = JsonSerializer.Deserialize<GeneratedEnrollment>(payload);

        Assert.NotNull(received);
        Assert.Equal(message.MessageId, received.MessageId);
        Assert.Equal(12, received.Enrollment.ClientId);
        Assert.Equal(15, received.Enrollment.TrainerId);
        Assert.Equal(message.Enrollment.StartsAt, received.Enrollment.StartsAt);
        Assert.Equal(message.Enrollment.EndsAt, received.Enrollment.EndsAt);
        Assert.Equal(message.Enrollment.Hall, received.Enrollment.Hall);
        Assert.Equal(message.Enrollment.IsTrial, received.Enrollment.IsTrial);
    }
}
