using UnityEngine;

/// <summary>Receives the rod clips' existing Aseprite events on the animated sprite root.</summary>
[RequireComponent(typeof(Animator))]
public sealed class RodTipAnimationEvents : MonoBehaviour
{
    public int AirbornePixels { get; private set; }

    private void OnEnable() => AirbornePixels = 0;
    private void OnDisable() => AirbornePixels = 0;
    private void OnGrounded() => AirbornePixels = 0;
    private void OnAirborne1px() => AirbornePixels = 1;
    private void OnAirborne2px() => AirbornePixels = 2;
}
