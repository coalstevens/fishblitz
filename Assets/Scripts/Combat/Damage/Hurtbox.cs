using UnityEngine;
using UnityEngine.Assertions;

/// <summary>
/// Generic defensive collider. Resolves the damageable and the owning faction
/// from its parents, so player, enemies and neutral scenery all use one script.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public class Hurtbox : MonoBehaviour, IHurtbox
{
    private IDamageable _damageable;
    private FactionMember _factionMember;

    public Faction Faction => _factionMember != null ? _factionMember.Faction : Faction.Neutral;
    public bool IsVulnerable => isActiveAndEnabled && _damageable != null && _damageable.IsVulnerable;

    private void Awake()
    {
        _damageable = GetComponentInParent<IDamageable>();
        _factionMember = GetComponentInParent<FactionMember>();
        Assert.IsNotNull(_damageable, $"{nameof(Hurtbox)} on {name} could not find a {nameof(IDamageable)} in its parents.");
    }

    public void TakeDamage(in Damage damage)
    {
        if (IsVulnerable)
            _damageable.TakeDamage(damage);
    }
}
