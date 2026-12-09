using System.Collections;
using ReactiveUnity;
using UnityEngine;
using UnityEngine.Assertions;

[RequireComponent(typeof(PlayerCarry), typeof(PlayerWheelBarrow))]
public class PlayerHealth : MonoBehaviour, IDamageable
{
    [SerializeField] private float _maxHealth = 5f;
    [SerializeField] private float _invulnerabilityDuration = 1.5f;
    [SerializeField] private float _flashDuration = 0.1f;
    [SerializeField] private Color _invulnerabilityTint = new(0.65f, 0.95f, 1f, 1f);

    [Tooltip("Opacity multiplier while crouched in cover from all visible targeting archers.")]
    [SerializeField, Range(0f, 1f)] private float _coverOpacity = 0.75f;

    [Header("Death Respawn")]
    [SerializeField, RequireSceneInBuild] private SceneReference _respawnScene;
    [SerializeField] private Vector3 _respawnPosition = Vector3.zero;

    [Header("Debug")]
    [SerializeField] private Logger _logger = new();

    private PlayerCarry _playerCarry;
    private PlayerWheelBarrow _playerWheelBarrow;
    private PlayerAnimatorController _animatorController;
    private PlayerCrouch _crouch;
    private PlayerMovement _movement;
    private bool _hasDied;
    private bool _processingHit;
    private SpriteRenderer[] _tintedRenderers;
    private Color[] _preTintColors;
    private GameObject _tintedSprite;
    private bool _hitInvulnerability;
    private bool _isFlashing;
    private bool _damageFlashRed;

    private static bool _restoreHealthOnRespawn;
    private static float _healthOnRespawn;

    public Reactive<float> CurrentHealth = new Reactive<float>(0f);
    public Reactive<bool> IsInvulnerable = new Reactive<bool>(false);

    public bool IsVulnerable => isActiveAndEnabled && !_hasDied && !_processingHit
        && CurrentHealth.Value > 0f && !IsInvulnerable.Value && !(_movement != null && _movement.IsDiving);

    /// <summary>Scene-owned death replacement; null preserves normal campaign respawn.</summary>
    public System.Action DeathOverride { get; set; }

    public void ResetForEncounter(bool invulnerable = false, float? health = null)
    {
        if (_movement != null) _movement.ResetDive();
        StopAllCoroutines();
        ResetDamageVisuals();
        _hasDied = false;
        CurrentHealth.Value = health ?? _maxHealth;
        IsInvulnerable.Value = invulnerable;
    }

    public SceneReference RespawnScene => _respawnScene;
    public Vector3 RespawnPosition => _respawnPosition;

    private void Awake()
    {
        _playerCarry = GetComponent<PlayerCarry>();
        _playerWheelBarrow = GetComponent<PlayerWheelBarrow>();
        _animatorController = GetComponentInChildren<PlayerAnimatorController>();
        TryGetComponent(out _crouch);
        TryGetComponent(out _movement);
    }

    private void OnEnable()
    {
        ResetDamageVisuals();
        _hasDied = false;
        IsInvulnerable.Value = false;
        if (_restoreHealthOnRespawn)
        {
            _restoreHealthOnRespawn = false;
            CurrentHealth.Value = _healthOnRespawn;
            _logger.Info($"Player health restored to {CurrentHealth.Value}");
        }
        else
        {
            CurrentHealth.Value = _maxHealth;
            _logger.Info($"Player health set to max: {CurrentHealth.Value}");
        }
    }

    private void OnDisable()
    {
        if (_movement != null) _movement.ResetDive();
        StopAllCoroutines();
        IsInvulnerable.Value = false;
        ResetDamageVisuals();
    }

    public void TakeDamage(in Damage damage)
    {
        TakeDamage(damage.Amount);
    }

    public void TakeDamage(float damage)
    {
        if (!IsVulnerable)
            return;

        Assert.IsTrue(damage > 0);
        if (!(damage > 0f)) return;

        // Prevent reentrant drop notifications, without granting post-hit protection.
        _processingHit = true;
        try
        {
            if (TryAbsorbDamageByDropping())
                return;
        }
        finally
        {
            _processingHit = false;
        }

        // Only health-loss hits earn invulnerability and its visual cue.
        IsInvulnerable.Value = true;
        _hitInvulnerability = true;
        _logger.Info($"Player took {damage} damage, health now {CurrentHealth.Value - damage}");
        CurrentHealth.Value = Mathf.Max(0f, CurrentHealth.Value - damage);
        if (CurrentHealth.Value <= 0)
        {
            Die();
            return;
        }

        StartCoroutine(InvulnerabilityFrames());
        StartCoroutine(FlashRedTwice());
    }

    private bool TryAbsorbDamageByDropping()
    {
        if (_playerCarry.IsCarrying.Value)
            return _playerCarry.DropCarriedItemOnHit();

        if (_playerWheelBarrow.IsHoldingWheelBarrow.Value && !_playerWheelBarrow.WheelBarrowStack.IsEmpty())
            return _playerCarry.DropStackItemOnHit(_playerWheelBarrow.WheelBarrowStack);

        return false;
    }

    private IEnumerator InvulnerabilityFrames()
    {
        IsInvulnerable.Value = true;
        yield return new WaitForSeconds(_invulnerabilityDuration);
        _hitInvulnerability = false;
        IsInvulnerable.Value = false;
    }

    private IEnumerator FlashRedTwice()
    {
        // A short invulnerability duration can allow a new hit mid-flash.
        if (_isFlashing)
            yield break;

        _isFlashing = true;
        for (int i = 0; i < 2; i++)
        {
            _damageFlashRed = true;
            yield return new WaitForSeconds(_flashDuration);
            _damageFlashRed = false;
            yield return new WaitForSeconds(_flashDuration);
        }
        _isFlashing = false;
    }

    private void LateUpdate()
    {
        // Dive and hit-earned protection share cyan; arena announcements stay untinted.
        bool showTint = !_hasDied && ((_hitInvulnerability && IsInvulnerable.Value)
            || (_movement != null && _movement.IsDiving));
        bool showCover = !_hasDied && _crouch != null && _crouch.HasCoverProtection;
        GameObject sprite = (showTint || showCover) && _animatorController != null
            ? _animatorController.ActiveSprite : null;
        if (sprite != _tintedSprite)
            RestoreSpriteColors();
        if (sprite == null)
            return;

        if (_tintedRenderers == null)
        {
            _tintedSprite = sprite;
            _tintedRenderers = sprite.GetComponentsInChildren<SpriteRenderer>(true);
            _preTintColors = new Color[_tintedRenderers.Length];
            for (int i = 0; i < _tintedRenderers.Length; i++)
                _preTintColors[i] = _tintedRenderers[i].color;
        }

        Color tint = showTint ? (_damageFlashRed ? Color.red : _invulnerabilityTint) : Color.white;
        if (showCover)
            tint.a *= _coverOpacity;
        for (int i = 0; i < _tintedRenderers.Length; i++)
            if (_tintedRenderers[i] != null)
                _tintedRenderers[i].color = _preTintColors[i] * tint;
    }

    private void ResetDamageVisuals()
    {
        _hitInvulnerability = false;
        _isFlashing = false;
        _damageFlashRed = false;
        RestoreSpriteColors();
    }

    private void RestoreSpriteColors()
    {
        if (_tintedRenderers != null)
            for (int i = 0; i < _tintedRenderers.Length; i++)
                if (_tintedRenderers[i] != null)
                    _tintedRenderers[i].color = _preTintColors[i];
        _tintedSprite = null;
        _tintedRenderers = null;
        _preTintColors = null;
    }

    private void Die()
    {
        if (_hasDied)
            return;
        _hasDied = true;
        if (_movement != null) _movement.ResetDive();
        if (DeathOverride != null)
        {
            DeathOverride();
            return;
        }

        if (Bootstrapper.IsStandaloneScene)
        {
            ResetForEncounter();
            return;
        }

        Narrator.Instance?.PostMessage("i'm hurt bad...");
        PlayerSceneData.PendingSpawnPosition = _respawnPosition;
        PlayerSceneData.HasPendingSpawn = true;
        LevelChanger.ChangeLevel(_respawnScene);
    }

    public void RespawnAtDeathPosition()
    {
        if (Bootstrapper.IsStandaloneScene)
        {
            ResetForEncounter();
            return;
        }

        _restoreHealthOnRespawn = true;
        _healthOnRespawn = CurrentHealth.Value;
        PlayerSceneData.PendingSpawnPosition = _respawnPosition;
        PlayerSceneData.HasPendingSpawn = true;
        LevelChanger.ChangeLevel(_respawnScene);
    }
}
