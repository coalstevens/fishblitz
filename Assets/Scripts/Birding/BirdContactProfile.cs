using System.Collections.Generic;
using UnityEngine;

/// <summary>Owns bird solid contacts only. Observation and hurtboxes never change layers.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
public class BirdContactProfile : MonoBehaviour
{
    public enum Bands { Grounded, LowFlight, Soaring, Perched, Sheltered }

    private CircleCollider2D _solid;
    private readonly List<Collider2D> _ignoredShelter = new();
    public Bands Band { get; private set; } = Bands.LowFlight;
    public Transform ShelterRoot { get; private set; }
    public LayerMask AvoidanceLayers { get; private set; }
    public Collider2D Solid => _solid;

    private void Awake() => _solid = GetComponent<CircleCollider2D>();

    public void Apply(Bands band, bool canSwim, Transform shelterRoot = null)
    {
        if (_solid == null) _solid = GetComponent<CircleCollider2D>();
        RestoreShelterContacts();
        Band = band;
        ShelterRoot = shelterRoot;
        gameObject.layer = LayerMask.NameToLayer(band switch
        {
            Bands.Grounded => "GroundedBird",
            Bands.Soaring => "SoaringBird",
            _ => "LowFlyingBird"
        });
        // Collider-local overrides cannot accidentally change hurtbox/observation contacts.
        _solid.includeLayers = 0;
        _solid.excludeLayers = band == Bands.Grounded && canSwim
            ? LayerMask.GetMask("Water") : 0;
        _solid.enabled = isActiveAndEnabled && band != Bands.Perched && band != Bands.Sheltered;
        AvoidanceLayers = LayerMask.GetMask("FlightAndShotBlocker");
        if (band == Bands.Grounded || band == Bands.LowFlight)
            AvoidanceLayers |= LayerMask.GetMask("LowFlightBlocker", "Characters");
        if (band == Bands.Grounded)
        {
            AvoidanceLayers |= LayerMask.GetMask("GroundBlocker");
            if (!canSwim) AvoidanceLayers |= LayerMask.GetMask("Water");
        }
        if (shelterRoot == null || !_solid.enabled) return;
        // Ignore only the destination shelter, not every obstacle of its height.
        foreach (var shape in shelterRoot.GetComponentsInChildren<Collider2D>())
        {
            if (shape == _solid || shape.isTrigger || Physics2D.GetIgnoreCollision(_solid, shape)) continue;
            Physics2D.IgnoreCollision(_solid, shape, true);
            _ignoredShelter.Add(shape);
        }
    }

    private void RestoreShelterContacts()
    {
        foreach (var shape in _ignoredShelter)
            if (shape != null && shape.isActiveAndEnabled && _solid != null && _solid.isActiveAndEnabled)
                Physics2D.IgnoreCollision(_solid, shape, false);
        _ignoredShelter.Clear();
        ShelterRoot = null;
    }

    private void OnDisable()
    {
        RestoreShelterContacts();
        if (_solid != null) _solid.enabled = false;
    }
}
