/// <summary>Optional AI-only release gate. Player release-to-fire behavior is unchanged.</summary>
public interface IAIWeaponControl
{
    bool CanReleaseShot { get; }
}
