using System;
using UnityEngine;

/// <summary>Explicit bird hit policy. Does not register birds as AI acquisition targets.</summary>
[RequireComponent(typeof(BirdContactProfile))]
public class BirdHitEligibility : MonoBehaviour, IHurtboxEligibility
{
    [Flags]
    public enum HitStates { Grounded = 1, LowFlight = 2, Soaring = 4, Perched = 8, Sheltered = 16 }

    [Tooltip("Grounded/low flight are enabled. Soaring, perched and sheltered remain opt-in design decisions.")]
    [SerializeField] private HitStates _hittableStates = HitStates.Grounded | HitStates.LowFlight;
    private BirdContactProfile _contacts;
    private BirdBrain _bird;
    private void Awake()
    {
        _contacts = GetComponent<BirdContactProfile>();
        _bird = GetComponent<BirdBrain>();
    }
    public bool CanReceiveHits => isActiveAndEnabled && _bird != null && _bird.isActiveAndEnabled && _contacts != null
        && (_hittableStates & StateFor(_contacts.Band)) != 0;

    public static HitStates StateFor(BirdContactProfile.Bands band) => band switch
    {
        BirdContactProfile.Bands.Grounded => HitStates.Grounded,
        BirdContactProfile.Bands.LowFlight => HitStates.LowFlight,
        BirdContactProfile.Bands.Soaring => HitStates.Soaring,
        BirdContactProfile.Bands.Perched => HitStates.Perched,
        _ => HitStates.Sheltered
    };
}
