namespace Content.Server._Asbestos.Chat;

/// <summary>
/// Broadcast after someone used the subtle channel.
/// </summary>
/// <param name="Source">Who used it.</param>
/// <param name="Listeners">Everyone else who got the message.</param>
[ByRefEvent]
public readonly record struct SubtleSentEvent(EntityUid Source, IReadOnlyList<EntityUid> Listeners);
