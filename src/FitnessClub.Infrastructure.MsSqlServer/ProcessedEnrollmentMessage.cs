namespace FitnessClub.Infrastructure.MsSqlServer;

/// <summary>Ключ сообщения RabbitMQ, уже сохранённого в базе.</summary>
public sealed class ProcessedEnrollmentMessage
{
    /// <summary>Идентификатор сообщения, присвоенный генератором.</summary>
    public Guid Id { get; init; }
}
