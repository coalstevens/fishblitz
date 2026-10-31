public interface IDamageable
{
    bool IsVulnerable { get; }
    void TakeDamage(in Damage damage);
}
