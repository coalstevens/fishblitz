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

    [Header("Death Respawn")]
    [SerializeField, RequireSceneInBuild] private SceneReference _respawnScene;
    [SerializeField] private Vector3 _respawnPosition = Vector3.zero;

    [Header("Debug")]
    [SerializeField] private Logger _logger = new();

    private PlayerCarry _playerCarry;
    private PlayerWheelBarrow _playerWheelBarrow;
    private PlayerAnimatorController _animatorController;
    private bool _hasDied;
    private SpriteRenderer[] _flashingRenderers;
    private Color[] _preFlashColors;

    private static bool _restoreHealthOnRespawn;
    private static float _healthOnRespawn;

    public Reactive<float> CurrentHealth = new Reactive<float>(0f);
    public Reactive<bool> IsInvulnerable = new Reactive<bool>(false);

    public bool IsVulnerable => isActiveAndEnabled && !_hasDied && CurrentHealth.Value > 0f && !IsInvulnerable.Value;

    public SceneReference RespawnScene => _respawnScene;
    public Vector3 RespawnPosition => _respawnPosition;

    private void Awake()
    {
        _playerCarry = GetComponent<PlayerCarry>();
        _playerWheelBarrow = GetComponent<PlayerWheelBarrow>();
        _animatorController = GetComponentInChildren<PlayerAnimatorController>();
    }

    private void OnEnable()
    {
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
        StopAllCoroutines();
        IsInvulnerable.Value = false;
        RestoreFlashColors();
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

        // Claim the hit before drop/health notifications can trigger another hit.
        IsInvulnerable.Value = true;
        if (TryAbsorbDamageByDropping())
        {
            StartCoroutine(InvulnerabilityFrames());
            return;
        }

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
        IsInvulnerable.Value = false;
    }

    private IEnumerator FlashRedTwice()
    {
        // A short invulnerability duration can allow a new hit mid-flash.
        if (_flashingRenderers != null)
            yield break;

        _flashingRenderers = GetActiveSpriteRenderers();
        _preFlashColors = new Color[_flashingRenderers.Length];
        for (int i = 0; i < _flashingRenderers.Length; i++)
            _preFlashColors[i] = _flashingRenderers[i].color;

        for (int i = 0; i < 2; i++)
        {
            for (int j = 0; j < _flashingRenderers.Length; j++)
                if (_flashingRenderers[j] != null)
                    _flashingRenderers[j].color = Color.red;
            yield return new WaitForSeconds(_flashDuration);

            RestoreFlashColors(clear: false);
            yield return new WaitForSeconds(_flashDuration);
        }

        RestoreFlashColors();
    }

    private void RestoreFlashColors(bool clear = true)
    {
        if (_flashingRenderers == null)
            return;

        for (int i = 0; i < _flashingRenderers.Length; i++)
            if (_flashingRenderers[i] != null)
                _flashingRenderers[i].color = _preFlashColors[i];

        if (clear)
        {
            _flashingRenderers = null;
            _preFlashColors = null;
        }
    }

    private SpriteRenderer[] GetActiveSpriteRenderers()
    {
        if (_animatorController == null || _animatorController.ActiveSprite == null)
            return System.Array.Empty<SpriteRenderer>();

        return _animatorController.ActiveSprite.GetComponentsInChildren<SpriteRenderer>(true);
    }

    private void Die()
    {
        if (_hasDied)
            return;
        _hasDied = true;

        Narrator.Instance?.PostMessage("i'm hurt bad...");
        PlayerSceneData.PendingSpawnPosition = _respawnPosition;
        PlayerSceneData.HasPendingSpawn = true;
        LevelChanger.ChangeLevel(_respawnScene);
    }

    public void RespawnAtDeathPosition()
    {
        _restoreHealthOnRespawn = true;
        _healthOnRespawn = CurrentHealth.Value;
        PlayerSceneData.PendingSpawnPosition = _respawnPosition;
        PlayerSceneData.HasPendingSpawn = true;
        LevelChanger.ChangeLevel(_respawnScene);
    }
}
