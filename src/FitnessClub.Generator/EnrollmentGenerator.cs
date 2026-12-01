using Bogus;
using FitnessClub.Contracts.Dto;
using FitnessClub.Contracts.Messaging;
using FitnessClub.Shared.Enums;

namespace FitnessClub.Generator;

public sealed class EnrollmentGenerator(IReadOnlyList<int> clientIds, IReadOnlyList<int> trainerIds)
{
    private readonly Faker faker = new();

    public IEnumerable<GeneratedEnrollment> Generate(int count, DateOnly firstDay)
    {
        for (var index = 0; index < count; index++)
        {
            var day = firstDay.AddDays(index / 10);
            var hour = 9 + index % 10;
            var startsAt = day.ToDateTime(new TimeOnly(hour, faker.PickRandom(0, 15)));

            yield return new GeneratedEnrollment(Guid.NewGuid(), new EnrollmentEditDto
            {
                ClientId = faker.PickRandom<int>(clientIds),
                TrainerId = faker.PickRandom<int>(trainerIds),
                Hall = faker.PickRandom<Hall>(),
                StartsAt = startsAt,
                EndsAt = startsAt.AddMinutes(faker.PickRandom(30, 45)),
                IsTrial = faker.Random.Bool(0.2f)
            });
        }
    }
}
