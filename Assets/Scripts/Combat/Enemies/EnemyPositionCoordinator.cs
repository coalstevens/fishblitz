using System.Collections.Generic;
using UnityEngine;

/// <summary>Scene/target-scoped soft coordination. No squad authority and no player knowledge.</summary>
public static class EnemyPositionCoordinator
{
    private static readonly HashSet<WedgeBowEnemyController> Active = new();
    public static void Register(WedgeBowEnemyController enemy) => Active.Add(enemy);
    public static void Unregister(WedgeBowEnemyController enemy) => Active.Remove(enemy);

    public static bool CanFlank(WedgeBowEnemyController self, int limit)
    {
        int moving = 0;
        foreach (WedgeBowEnemyController other in Active)
            if (SharesEncounter(self, other) && other.IsFlanking)
                moving++;
        return moving < limit;
    }

    public static float PositionPenalty(WedgeBowEnemyController self, Vector2 position, Vector2 target,
        float separation, float preferredAngle)
    {
        float penalty = 0f;
        foreach (WedgeBowEnemyController other in Active)
        {
            if (!SharesEncounter(self, other))
                continue;
            Vector2 occupied = other.ReservedPosition;
            if (Vector2.Distance(position, occupied) < separation)
                penalty += 15f;
            float angle = Vector2.Angle(position - target, occupied - target);
            penalty += Mathf.Max(0f, preferredAngle - angle) / Mathf.Max(1f, preferredAngle) * 3f;
        }
        return penalty;
    }

    private static bool SharesEncounter(WedgeBowEnemyController self, WedgeBowEnemyController other)
    {
        return other != null && other != self && other.isActiveAndEnabled
            && other.gameObject.scene == self.gameObject.scene && other.Faction == self.Faction
            && self.Target != null && other.Target == self.Target;
    }
}
