using UnityEngine;

[CreateAssetMenu(fileName = "NewAxe", menuName = "Items/Axe")]
public class Axe : Inventory.Item, PlayerEnergyManager.IEnergyDepleting
{
    [SerializeField] private int _energyCost = 2;
    public interface IUseableWithAxe : UseItemInput.IUsableTarget
    {
        void OnUseAxe();
    }

    [SerializeField] private SoundData _chopSound;

    // S_Chop: final frame starts at 480 ms; the seven-frame clip ends at 550 ms.
    public const float ImpactTime = 0.480f;
    public const float SwingDuration = 0.550f;
    public int EnergyCost => _energyCost;

    public void PlayHitSound()
    {
        AudioManager.PlaySFX(AudioManager.Instance.GetComponent<AudioSource>(), _chopSound);
    }
}
