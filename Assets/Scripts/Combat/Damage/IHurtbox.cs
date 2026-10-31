public interface IHurtbox
{
    Faction Faction { get; }
    bool IsVulnerable { get; }
    void TakeDamage(in Damage damage);
}
