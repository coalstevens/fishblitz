using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Single source of truth for who owns a thing. Lives on the root of an actor
/// (player, enemy, trap) rather than on hitboxes/hurtboxes/projectiles.
/// </summary>
[DisallowMultipleComponent]
public class FactionMember : MonoBehaviour
{
    [SerializeField] private Faction _faction = Faction.Enemy;
    public Faction Faction
    {
        get => _faction;
        set => _faction = value;
    }

    private static readonly List<FactionMember> _all = new();
    public static IReadOnlyList<FactionMember> All => _all;

    private void OnEnable()
    {
        if (!_all.Contains(this))
            _all.Add(this);
    }

    private void OnDisable()
    {
        _all.Remove(this);
    }

    public bool IsHostileTo(Faction other) => Factions.AreHostile(_faction, other);

    public static FactionMember FindClosestHostile(Vector2 position, Faction faction, float maxRange)
    {
        FactionMember closest = null;
        float bestDistanceSqr = maxRange * maxRange;

        for (int i = _all.Count - 1; i >= 0; i--)
        {
            FactionMember member = _all[i];
            if (member == null)
            {
                _all.RemoveAt(i);
                continue;
            }

            if (!member.isActiveAndEnabled)
                continue;

            if (!Factions.AreHostile(faction, member._faction))
                continue;

            float distanceSqr = ((Vector2)member.transform.position - position).sqrMagnitude;
            if (distanceSqr > bestDistanceSqr)
                continue;

            bestDistanceSqr = distanceSqr;
            closest = member;
        }

        return closest;
    }
}
