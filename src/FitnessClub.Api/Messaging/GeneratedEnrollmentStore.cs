using FitnessClub.Contracts.Interfaces;
using FitnessClub.Contracts.Messaging;
using FitnessClub.Infrastructure.MsSqlServer;
using Microsoft.EntityFrameworkCore;

namespace FitnessClub.Api.Messaging;

internal sealed class GeneratedEnrollmentStore(
    FitnessClubDbContext context,
    IEnrollmentService enrollments)
{
    public Task<int?> SaveAsync(GeneratedEnrollment message, CancellationToken cancellationToken) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync<int?>(async attemptToken =>
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(attemptToken);
            if (await context.ProcessedEnrollmentMessages.AnyAsync(row => row.Id == message.MessageId, attemptToken))
                return null;

            // Запись и ключ сообщения фиксируются в одной транзакции.
            var enrollment = await enrollments.CreateAsync(message.Enrollment);
            context.ProcessedEnrollmentMessages.Add(new ProcessedEnrollmentMessage { Id = message.MessageId });
            await context.SaveChangesAsync(attemptToken);
            await transaction.CommitAsync(attemptToken);
            return enrollment.Id;
        }, cancellationToken);
}
