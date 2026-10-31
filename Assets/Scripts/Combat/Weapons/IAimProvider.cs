using UnityEngine;

/// <summary>
/// The only player-vs-AI seam in the weapon runtime.
/// </summary>
public interface IAimProvider
{
    /// <summary>World-space point the weapon should point at.</summary>
    bool TryGetAimPoint(out Vector2 worldPoint);

    /// <summary>Player: attack button held. AI: a valid target is being engaged.</summary>
    bool WantsToAttack { get; }

    /// <summary>Used to choose the focused (narrow) or movement (wider) cone.</summary>
    bool IsStationary { get; }

    /// <summary>Player: can act / not carrying / pointer not over UI. AI: target valid.</summary>
    bool CanUseWeapon { get; }
}
