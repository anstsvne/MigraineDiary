using MigraineDiary.Api.Enums;

namespace MigraineDiary.Api.Entities;

public sealed class AttackMedication
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid MigraineAttackId { get; set; }

    public Guid MedicationId { get; set; }

    public string? Dosage { get; set; }

    // Null is retained only for old ambiguous records until they are edited.
    public DateOnly? TakenDate { get; set; }

    public DateTimeOffset? TakenAt { get; set; }

    public MedicationEffectiveness Effectiveness { get; set; }
        = MedicationEffectiveness.NotAssessed;

    public MigraineAttack MigraineAttack { get; set; } = null!;

    public Medication Medication { get; set; } = null!;
}
