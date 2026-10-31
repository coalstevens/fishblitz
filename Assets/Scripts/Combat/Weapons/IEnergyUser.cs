/// <summary>
/// Implemented by anything that can pay a weapon's energy cost.
/// Enemies simply don't implement it; weapons don't care.
/// </summary>
public interface IEnergyUser
{
    bool CanSpend(int amount);
    void Spend(int amount);
}
