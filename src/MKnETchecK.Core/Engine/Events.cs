using MKnETchecK.Core.Models;

namespace MKnETchecK.Core.Engine;

/// <summary>Estado de ejecución de un chequeador (instantánea inmutable para la UI).</summary>
public sealed record CheckerSnapshot(
    string Id,
    CheckerState State,
    CheckerState? StableState,
    CheckResult? LastResult,
    int ConsecutiveFailures,
    double? LossPercent,
    DateTime? LastChangeUtc);

public sealed class CheckCompletedEventArgs : EventArgs
{
    public required CheckerConfig Config { get; init; }
    public required CheckResult Result { get; init; }
    public required CheckerSnapshot Snapshot { get; init; }
}

public sealed class StateChangedEventArgs : EventArgs
{
    public required CheckerConfig Config { get; init; }
    public required CheckerState OldState { get; init; }
    public required CheckerState NewState { get; init; }
    /// <summary>true cuando se pasa realmente de ACTIVO a INACTIVO o al revés (es lo que dispara sonidos y avisos).</summary>
    public required bool IsStableTransition { get; init; }
    /// <summary>true cuando es la primera determinación del estado (no hay estado anterior real: no suena).</summary>
    public required bool IsInitial { get; init; }
    public CheckResult? Result { get; init; }
    public required CheckerSnapshot Snapshot { get; init; }
}
