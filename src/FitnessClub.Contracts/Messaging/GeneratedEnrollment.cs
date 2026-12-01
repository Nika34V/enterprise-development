using FitnessClub.Contracts.Dto;

namespace FitnessClub.Contracts.Messaging;

/// <summary>Сообщение о сгенерированной записи на персональное занятие.</summary>
/// <param name="MessageId">Ключ идемпотентности, сохраняемый при повторной отправке.</param>
/// <param name="Enrollment">Параметры записи на занятие.</param>
public sealed record GeneratedEnrollment(Guid MessageId, EnrollmentEditDto Enrollment)
{
    /// <summary>Очередь сообщений первой версии контракта.</summary>
    public const string QueueName = "fitnessclub.enrollments.v1";
}
