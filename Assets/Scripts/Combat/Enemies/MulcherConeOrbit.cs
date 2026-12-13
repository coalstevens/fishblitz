using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Cosmetic ammo display. WeaponWielder/Reloader remain the ammo and timing authority.</summary>
[RequireComponent(typeof(WeaponWielder))]
[DisallowMultipleComponent]
public class MulcherConeOrbit : MonoBehaviour
{
    [SerializeField] private Transform _orbitCenter;
    [SerializeField] private Transform[] _cones;
    [SerializeField, Min(0f)] private float _radius = 0.8f;
    [SerializeField] private float _degreesPerSecond = 90f;

    private WeaponWielder _wielder;
    private Vector3[] _fullScales;
    private float _angle;

    private void Awake()
    {
        _wielder = GetComponent<WeaponWielder>();
        Assert.IsNotNull(_orbitCenter);
        Assert.IsNotNull(_cones);
        Assert.AreEqual(3, _cones.Length);
        _fullScales = new Vector3[_cones.Length];
        for (int i = 0; i < _cones.Length; i++)
        {
            Assert.IsNotNull(_cones[i]);
            _fullScales[i] = _cones[i].localScale;
        }
    }

    private void OnEnable()
    {
        _wielder.ShotFired += Refresh;
        // Other components may not have equipped the default weapon until their Awake.
        Refresh();
    }

    private void OnDisable() => _wielder.ShotFired -= Refresh;

    private void LateUpdate()
    {
        _angle = Mathf.Repeat(_angle + _degreesPerSecond * Time.deltaTime, 360f);
        Refresh();
    }

    private void Refresh()
    {
        var weapon = _wielder.Weapon;
        var data = _wielder.WeaponData;
        bool hasWeapon = weapon != null && data != null;
        bool reloading = hasWeapon && data.IsReloading.Value;
        float progress = reloading
            ? Mathf.Clamp01(data.ReloadElapsed / Mathf.Max(0.0001f, weapon.ReloadTime)) : 1f;
        float expansion = Mathf.SmoothStep(0f, 1f, progress);
        int remaining = hasWeapon ? Mathf.Clamp(data.CurrentClipCount, 0, _cones.Length) : 0;
        Vector3 center = _orbitCenter.position;
        float radius = _radius * expansion;

        for (int i = 0; i < _cones.Length; i++)
        {
            Transform cone = _cones[i];
            // At zero progress the third shot leaves all cones disabled. The next reload
            // tick regrows the same children; no Instantiate/Destroy or second ammo counter.
            bool visible = reloading ? progress > 0f : i < remaining;
            if (!visible)
            {
                if (cone.gameObject.activeSelf) cone.gameObject.SetActive(false);
                continue;
            }

            float radians = (_angle + i * 360f / _cones.Length) * Mathf.Deg2Rad;
            Vector3 offset = new Vector3(Mathf.Cos(radians), Mathf.Sin(radians), 0f);
            cone.position = center + offset * radius;
            Vector3 scale = _fullScales[i] * expansion;
            if (cone.localScale != scale) cone.localScale = scale;
            if (cone.rotation != Quaternion.identity) cone.rotation = Quaternion.identity;
            // Restore the slot before OnEnable updates the visual motion and sorting.
            if (!cone.gameObject.activeSelf) cone.gameObject.SetActive(true);
        }
    }
}
