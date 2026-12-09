using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Reload progress while reloading; white remaining-arrow ticks otherwise.</summary>
public class ReloadBar : MonoBehaviour
{
    [SerializeField] private Color _reloadBarColor = Color.white;
    [SerializeField] private Reloader _reloader;
    private SpriteRenderer _progressBar;
    private Vector3 _fullScale;
    private Vector3 _fullPosition;
    private readonly List<SpriteRenderer> _ammoTicks = new();
    private SpriteRenderer _activeReloadZone;
    private SpriteRenderer _activeReloadMarker;
    private bool _showActiveReload;

    public SpriteRenderer ProgressSprite => _progressBar;

    private void Awake()
    {
        _progressBar = transform.GetChild(0).GetComponent<SpriteRenderer>();
        Assert.IsNotNull(_reloader);
        Assert.IsNotNull(_progressBar);
        _fullScale = _progressBar.transform.localScale;
        _fullPosition = _progressBar.transform.localPosition;
        _showActiveReload = _reloader.TryGetComponent<PlayerAimProvider>(out _);
        if (_showActiveReload)
        {
            _activeReloadZone = Instantiate(_progressBar, transform);
            _activeReloadZone.name = "Active reload zone";
            _activeReloadZone.sortingOrder = _progressBar.sortingOrder + 1;
            _activeReloadMarker = Instantiate(_progressBar, transform);
            _activeReloadMarker.name = "Active reload marker";
            _activeReloadMarker.sortingOrder = _progressBar.sortingOrder + 2;
        }
        HideAll();
    }

    private void LateUpdate()
    {
        var weapon = _reloader.ActiveWeapon.Value;
        var data = _reloader.ActiveWeaponData.Value;
        if (weapon == null || data == null)
        {
            HideAll();
            return;
        }

        bool reloading = data.IsReloading.Value;
        _progressBar.enabled = reloading;
        if (reloading)
        {
            float progress = Mathf.Clamp01(data.ReloadElapsed / Mathf.Max(0.0001f, weapon.ReloadTime));
            _progressBar.color = _reloadBarColor;
            _progressBar.transform.localScale = new Vector3(_fullScale.x * progress, _fullScale.y, _fullScale.z);
        }

        if (_showActiveReload)
        {
            _activeReloadZone.enabled = _activeReloadMarker.enabled = reloading;
            if (reloading)
            {
                Color color = data.ActiveReloadAttempted ? new Color(0.35f, 0.3f, 0.15f) : new Color(1f, 0.8f, 0.1f);
                _activeReloadZone.color = new Color(color.r, color.g, color.b, 0.65f);
                _activeReloadMarker.color = color;
                PlaceReloadTarget(_activeReloadZone, (weapon.ActiveReloadStart + weapon.ActiveReloadEnd) * 0.5f,
                    weapon.ActiveReloadEnd - weapon.ActiveReloadStart, 1.5f);
                PlaceReloadTarget(_activeReloadMarker, weapon.ActiveReloadTarget, 0.015f, 2.5f);
            }
        }

        // Clip counts are ordinary fields, not reactive: sample after weapon/reload updates.
        int capacity = Mathf.Max(1, weapon.ClipSize);
        int remaining = Mathf.Clamp(data.CurrentClipCount, 0, capacity);
        while (_ammoTicks.Count < capacity)
        {
            var tick = Instantiate(_progressBar, transform);
            tick.name = $"Ammo tick {_ammoTicks.Count + 1}";
            tick.color = Color.white;
            _ammoTicks.Add(tick);
        }
        Bounds bounds = _progressBar.sprite.bounds;
        float width = bounds.size.x * _fullScale.x;
        Vector3 tickScale = new(_fullScale.x / 13f, _fullScale.y * 2f, _fullScale.z);
        for (int i = 0; i < _ammoTicks.Count; i++)
        {
            var tick = _ammoTicks[i];
            tick.enabled = !reloading && i < remaining;
            if (!tick.enabled) continue;
            Vector3 center = _fullPosition + Vector3.Scale(bounds.center, _fullScale);
            center.x += width * ((i + 0.5f) / capacity - 0.5f);
            tick.transform.localScale = tickScale;
            tick.transform.localPosition = center - Vector3.Scale(bounds.center, tickScale);
        }
    }

    private void PlaceReloadTarget(SpriteRenderer renderer, float progress, float widthFraction, float heightMultiplier)
    {
        Bounds bounds = _progressBar.sprite.bounds;
        Vector3 scale = new(_fullScale.x * widthFraction, _fullScale.y * heightMultiplier, _fullScale.z);
        Vector3 center = _fullPosition + Vector3.Scale(bounds.center, _fullScale);
        center.x = _fullPosition.x + (bounds.min.x + bounds.size.x * progress) * _fullScale.x;
        renderer.transform.localScale = scale;
        renderer.transform.localPosition = center - Vector3.Scale(bounds.center, scale);
    }

    private void HideAll()
    {
        if (_activeReloadZone != null) _activeReloadZone.enabled = false;
        if (_activeReloadMarker != null) _activeReloadMarker.enabled = false;
        if (_progressBar != null) _progressBar.enabled = false;
        foreach (var tick in _ammoTicks)
            tick.enabled = false;
    }

    private void OnDisable() => HideAll();
}
