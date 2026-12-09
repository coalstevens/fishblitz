using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

/// <summary>Scene-local, disposable combat practice. No scene reloads or campaign progression.</summary>
[DefaultExecutionOrder(-1000)]
public class TargetRangeSimulation : MonoBehaviour
{
    [Serializable]
    public struct Level
    {
        [Min(1)] public int Enemies;
        [Tooltip("Number of the total enemies that use the flanking prefab.")]
        [Min(0)] public int FlankEnemies;
        [Tooltip("Number of the total enemies that use the flying contact-chaser prefab.")]
        [Min(0)] public int ChaserEnemies;
        [Min(0)] public int Cover;
    }

    [SerializeField] private Tilemap _background;
    [SerializeField] private GameObject _enemyPrefab;
    [SerializeField] private GameObject _flankEnemyPrefab;
    [SerializeField] private GameObject _chaserEnemyPrefab;
    [SerializeField] private GameObject _coverPrefab;
    [SerializeField] private GameObject _dryLogPrefab;
    [SerializeField, Min(0)] private int _logsPerWave = 8;
    [SerializeField] private Inventory _inventory;
    [SerializeField] private WedgeBow _playerBow;
    [SerializeField] private WedgeBow _fastPlayerBow;
    [SerializeField] private WedgeBow _heavyPlayerBow;
    [SerializeField] private WedgeBow _linearPlayerBow;
    [SerializeField] private WedgeBow _linearFastPlayerBow;
    [SerializeField] private WedgeBow _linearHeavyPlayerBow;
    [SerializeField, Min(1f)] private float _playerHealth = 10f;
    [Header("Training carry override")]
    [SerializeField, Min(1)] private int _playerCarryCapacity = 3;
    [Tooltip("1 = normal strength-zero carrying penalties, 0 = none. One third gives 10% full-load slowdown with current movement tuning.")]
    [SerializeField, Range(0f, 1f)] private float _playerCarryingPenaltyScale = 1f / 3f;
    [SerializeField] private TMP_FontAsset _font;
    [SerializeField] private Vector2 _playerSpawn = new(-31f, 17f);
    [Tooltip("First level when entering Play Mode (1-based). Clamped to the configured levels; winning still loops to level 1.")]
    [SerializeField, Min(1)] private int _startLevel = 1;
    [SerializeField] private Level[] _levels =
    {
        new() { Enemies = 1, Cover = 12 },
        new() { Enemies = 2, Cover = 14 },
        new() { Enemies = 1, FlankEnemies = 1, Cover = 16 },
        new() { Enemies = 2, FlankEnemies = 1, Cover = 18 },
        new() { Enemies = 1, ChaserEnemies = 1, Cover = 20 }
    };

    public int CurrentLevel => _level + 1;
    public int EnemiesRemaining { get; private set; }
    private int _level;
    private int _seed;
    private bool _dead;
    private Bounds _arena;
    private Transform _wave;
    private Transform _walls;
    private readonly List<EnemyHealth> _enemies = new();
    private readonly List<Bounds> _occupied = new();
    private readonly HashSet<string> _logIds = new();
    private PlayerCarry _carry;
    private PlayerStrength _strength;
    private PlayerHealth _health;
    private PlayerMovement _movement;
    private PlayerInput _input;
    private WeaponWielder _weapon;
    private ReloadBar _reloadBar;
    private CombatHealthBar _playerHealthBar;
    private Rigidbody2D _body;
    private PhysicsMovementMotor2D _motor;
    private PlayerState _state;
    private Action _restoreInventory;
    private Action _restoreCarryOverride;
    private Canvas _canvas;
    private TMP_Text _hud;
    private TMP_Text _banner;
    private bool _controlsCaptured;
    private bool _movementWasEnabled;
    private bool _weaponWasEnabled;
    private bool _inputWasActive;

    private void Awake()
    {
        SceneSaveLoadManager.RegisterTransientScene(gameObject.scene);
        PlayerSceneData.HasPendingSpawn = false;
        Assert.IsNotNull(_background);
        Assert.IsNotNull(_enemyPrefab);
        Assert.IsNotNull(_flankEnemyPrefab);
        Assert.IsNotNull(_chaserEnemyPrefab);
        Assert.IsNotNull(_coverPrefab);
        Assert.IsNotNull(_dryLogPrefab);
        Assert.IsNotNull(_dryLogPrefab.GetComponent<GenericWeightyObject>());
        Assert.IsNotNull(_inventory);
        Assert.IsNotNull(_playerBow);
        Assert.IsNotNull(_fastPlayerBow);
        Assert.IsNotNull(_heavyPlayerBow);
        Assert.IsNotNull(_linearPlayerBow);
        Assert.IsNotNull(_linearFastPlayerBow);
        Assert.IsNotNull(_linearHeavyPlayerBow);
        Assert.IsNotNull(_font);
        Assert.IsTrue(_levels.Length > 0);
        Assert.IsTrue(_playerCarryCapacity > 0 && _playerCarryingPenaltyScale >= 0f && _playerCarryingPenaltyScale <= 1f);
        _level = Mathf.Clamp(_startLevel, 1, _levels.Length) - 1;
        foreach (Level level in _levels)
            Assert.IsTrue(level.Enemies > 0 && level.FlankEnemies >= 0 && level.ChaserEnemies >= 0
                && level.FlankEnemies + level.ChaserEnemies <= level.Enemies,
                "FlankEnemies + ChaserEnemies must not exceed the total Enemies count.");
        _background.CompressBounds();
        Bounds local = _background.localBounds;
        _arena = new Bounds(_background.transform.TransformPoint(local.center),
            Vector3.Scale(local.size, _background.transform.lossyScale));
        _seed = Environment.TickCount;
    }

    private IEnumerator Start()
    {
        // Bootstrapper creates the player in Awake; let its Start/spawn consumers finish first.
        yield return null;
        _movement = FindFirstObjectByType<PlayerMovement>();
        Assert.IsNotNull(_movement);
        _health = _movement.GetComponent<PlayerHealth>();
        _input = _movement.GetComponent<PlayerInput>();
        _weapon = _movement.GetComponentInChildren<WeaponWielder>(true);
        _body = _movement.GetComponent<Rigidbody2D>();
        _motor = _movement.GetComponent<PhysicsMovementMotor2D>();
        _state = _movement.GetComponent<PlayerState>();
        _carry = _movement.GetComponent<PlayerCarry>();
        _strength = _movement.GetComponent<PlayerStrength>();
        Assert.IsNotNull(_carry);
        Assert.IsNotNull(_health);
        Assert.IsNotNull(_input);
        Assert.IsNotNull(_weapon, "The player hierarchy must contain a WeaponWielder.");
        _reloadBar = _movement.GetComponentInChildren<ReloadBar>(true);
        Assert.IsNotNull(_reloadBar);
        Assert.IsNotNull(_reloadBar.ProgressSprite);
        _playerHealthBar = CombatHealthBar.Create(_movement.transform, _health.CurrentHealth,
            _playerHealth, _reloadBar.ProgressSprite, 2.4f);
        Assert.IsNotNull(_body);
        Assert.IsNotNull(_motor);
        Assert.IsNotNull(_state);
        _movementWasEnabled = _movement.enabled;
        _weaponWasEnabled = _weapon.enabled;
        _inputWasActive = _input.inputIsActive;
        _controlsCaptured = true;
        _health.DeathOverride = OnPlayerDied;
        CreateUI();
        CreateWalls();

        while (true)
        {
            LockPlayer();
            ClearWave();
            _restoreCarryOverride ??= _strength.BeginTemporaryCarryOverride(_playerCarryCapacity, _playerCarryingPenaltyScale);
            _dead = false;
            ResetPlayer();
            // Deferred destruction has completed before placement queries/new actors.
            yield return null;
            if (!SpawnWave())
            {
                _banner.text = "Arena setup failed — see Console";
                yield break;
            }
            _banner.text = $"Level {CurrentLevel} / {_levels.Length}";
            yield return new WaitForSecondsRealtime(1.25f);
            _banner.text = "";
            foreach (EnemyHealth enemy in _enemies)
                if (enemy != null) enemy.gameObject.SetActive(true);
            _health.IsInvulnerable.Value = false;
            UnlockPlayer();

            do
            {
                EnemiesRemaining = CountLivingEnemies();
                _hud.text = $"COMBAT SIMULATION  •  LEVEL {CurrentLevel}/{_levels.Length}\n"
                    + $"Enemies: {EnemiesRemaining}    Health: {_health.CurrentHealth.Value:0}\n"
                    + $"Bow: {_inventory.GetActiveItem()?.ItemLabel}    Ammo: {_weapon.WeaponData?.CurrentClipCount}\n"
                    + "1–3: Medium / Fast / Heavy    4–6: Linear twins    Bow: hold + release LMB\n"
                    + "Move: WASD / arrows    Cover: hold Left Shift";
                yield return null;
            } while (!_dead && CountLivingEnemies() > 0);

            // Death takes priority over a simultaneous last-enemy kill.
            LockPlayer();
            ClearWave();
            if (_dead)
                _banner.text = $"Down! Retrying level {CurrentLevel}";
            else
            {
                _level++;
                if (_level == _levels.Length)
                {
                    _banner.text = "You win!\nReturning to level 1";
                    _level = 0;
                    _seed = Environment.TickCount;
                }
                else
                    _banner.text = $"Level cleared!\nNext: level {CurrentLevel}";
            }
            yield return new WaitForSecondsRealtime(2f);
        }
    }

    private void OnPlayerDied() => _dead = true;

    private int CountLivingEnemies()
    {
        int count = 0;
        foreach (EnemyHealth enemy in _enemies)
            if (enemy != null && enemy.CurrentHealth.Value > 0f) count++;
        return count;
    }

    private void ResetPlayer()
    {
        _restoreInventory?.Invoke();
        _restoreInventory = _inventory.BeginTemporaryLoadout(_playerBow, _fastPlayerBow, _heavyPlayerBow,
            _linearPlayerBow, _linearFastPlayerBow, _linearHeavyPlayerBow);
        _health.ResetForEncounter(invulnerable: true, health: _playerHealth);
        _state.ResetPlayerState();
        _body.position = _playerSpawn;
        _movement.transform.position = _playerSpawn;
        _motor.HardStop();
        if (_movement.TryGetComponent<PlayerEnergyManager>(out var energy))
            energy.RecoverEnergy(energy.MaxEnergy);
    }

    private void LockPlayer()
    {
        _input.DeactivateInput();
        _weapon.CancelCharge();
        _weapon.enabled = false;
        _movement.enabled = false;
        _motor.HardStop();
        _health.IsInvulnerable.Value = true;
    }

    private void UnlockPlayer()
    {
        _movement.enabled = _movementWasEnabled;
        _weapon.enabled = _weaponWasEnabled;
        if (_inputWasActive) _input.ActivateInput();
    }

    private bool SpawnWave()
    {
        _wave = new GameObject($"Simulation — Level {CurrentLevel}").transform;
        _wave.SetParent(transform);
        _occupied.Clear();
        _occupied.Add(new Bounds(_playerSpawn, new Vector3(5f, 5f, 1f)));
        var random = new System.Random(unchecked(_seed + _level * 7919));
        Level level = _levels[_level];
        // Place opponents first so random cover cannot consume the enemy spawn zone.
        for (int i = 0; i < level.Enemies; i++)
        {
            GameObject prefab = GetEnemyPrefab(level, i);
            if (!TryPlace(prefab, random, rightSide: true, out var enemy)) return PlacementFailed();
            var health = enemy.GetComponent<EnemyHealth>();
            Assert.IsNotNull(health);
            _enemies.Add(health);
            CombatHealthBar.Create(enemy.transform, health.CurrentHealth, health.MaxHealth,
                _reloadBar.ProgressSprite, 1f);
            // Opponents wait through the level announcement rather than getting a free opening shot.
            enemy.SetActive(false);
        }
        for (int i = 0; i < level.Cover; i++)
            if (!TryPlace(_coverPrefab, random, rightSide: false, out _)) return PlacementFailed();
        for (int i = 0; i < _logsPerWave; i++)
        {
            if (!TryPlace(_dryLogPrefab, random, rightSide: false, out var log)) return PlacementFailed();
            // Preserve identity through pickup/putdown and hit drops outside the wave hierarchy.
            var weighty = log.GetComponent<GenericWeightyObject>();
            weighty.PersistentID = Guid.NewGuid().ToString();
            _logIds.Add(weighty.PersistentID);
        }
        Physics2D.SyncTransforms();
        EnemiesRemaining = level.Enemies;
        return true;
    }

    private GameObject GetEnemyPrefab(Level level, int index)
        => index < level.FlankEnemies ? _flankEnemyPrefab
            : index < level.FlankEnemies + level.ChaserEnemies ? _chaserEnemyPrefab : _enemyPrefab;

    private bool PlacementFailed()
    {
        Debug.LogError($"Cannot place level {CurrentLevel} safely. Reduce counts or enlarge the arena.", this);
        ClearWave();
        return false;
    }

    private bool TryPlace(GameObject prefab, System.Random random, bool rightSide, out GameObject instance)
    {
        var collider = prefab.GetComponent<Collider2D>();
        Assert.IsNotNull(collider);
        Vector2 localSize = collider switch
        {
            BoxCollider2D box => box.size,
            CircleCollider2D circle => Vector2.one * (circle.radius * 2f),
            _ => throw new InvalidOperationException($"Unsupported simulation footprint on {prefab.name}.")
        };
        Vector2 size = Vector2.Scale(localSize, prefab.transform.localScale);
        Vector2 offset = Vector2.Scale(collider.offset, prefab.transform.localScale);
        bool gridAligned = prefab.GetComponent<GenericWeightyObject>() != null;
        float minX = rightSide ? Mathf.Lerp(_arena.min.x, _arena.max.x, 0.66f) : _arena.min.x + 3f;
        float maxX = _arena.max.x - 2f;
        float minY = _arena.min.y + 2f;
        float maxY = _arena.max.y - 2f;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(LayerMask.GetMask("LowObstacle", "HighObstacle", "WorldBorder"));
        filter.useTriggers = false;
        var hits = new Collider2D[1];
        for (int attempt = 0; attempt < 2000; attempt++)
        {
            Vector2 center = new(Mathf.Lerp(minX, maxX, (float)random.NextDouble()),
                Mathf.Lerp(minY, maxY, (float)random.NextDouble()));
            Vector2 position = center - offset;
            if (gridAligned)
            {
                // Use the same authored spawn offset/grid convention as manual putdown.
                position = SceneSpawner.CalculateWorldPosition(_background, _background.WorldToCell(position), prefab);
                center = position + offset;
            }
            var footprint = new Bounds(center, size + Vector2.one * 2f);
            bool blocked = false;
            foreach (Bounds other in _occupied)
                if (footprint.Intersects(other)) { blocked = true; break; }
            if (blocked || !_arena.Contains(footprint.min) || !_arena.Contains(footprint.max)) continue;
            if (!_background.HasTile(_background.WorldToCell(footprint.min))
                || !_background.HasTile(_background.WorldToCell(footprint.max))) continue;
            if (gameObject.scene.GetPhysicsScene2D().OverlapBox(center, size + Vector2.one,
                0f, filter, hits) > 0) continue;
            instance = Instantiate(prefab, position, Quaternion.identity, _wave);
            _occupied.Add(footprint);
            return true;
        }
        instance = null;
        return false;
    }

    private void ClearWave()
    {
        if (_carry != null)
        {
            // Cancel delayed pickup pushes before removing the source logs.
            _carry.StopAllCoroutines();
            _carry.ResetState();
        }
        foreach (GenericWeightyObject log in FindObjectsByType<GenericWeightyObject>(FindObjectsSortMode.None))
        {
            if (log.gameObject.scene != gameObject.scene || !_logIds.Contains(log.PersistentID)) continue;
            log.gameObject.SetActive(false);
            Destroy(log.gameObject);
        }
        _logIds.Clear();
        foreach (Projectile projectile in FindObjectsByType<Projectile>(FindObjectsSortMode.None))
            if (projectile.gameObject.scene == gameObject.scene)
                projectile.FinishFlight(discardPayload: true);
        _enemies.Clear();
        if (_wave == null) return;
        _wave.gameObject.SetActive(false);
        Destroy(_wave.gameObject);
        _wave = null;
    }

    private void CreateWalls()
    {
        _walls = new GameObject("Simulation boundaries").transform;
        _walls.SetParent(transform);
        Vector2 center = _arena.center;
        Vector2 size = _arena.size;
        AddWall("West", new Vector2(_arena.min.x - 0.5f, center.y), new Vector2(1f, size.y + 2f));
        AddWall("East", new Vector2(_arena.max.x + 0.5f, center.y), new Vector2(1f, size.y + 2f));
        AddWall("South", new Vector2(center.x, _arena.min.y - 0.5f), new Vector2(size.x, 1f));
        AddWall("North", new Vector2(center.x, _arena.max.y + 0.5f), new Vector2(size.x, 1f));
    }

    private void AddWall(string label, Vector2 position, Vector2 size)
    {
        var wall = new GameObject(label);
        wall.layer = LayerMask.NameToLayer("WorldBorder");
        wall.transform.SetParent(_walls);
        wall.transform.position = position;
        wall.AddComponent<BoxCollider2D>().size = size;
    }

    private void CreateUI()
    {
        var root = new GameObject("Combat simulation HUD", typeof(Canvas), typeof(CanvasScaler));
        root.transform.SetParent(transform);
        _canvas = root.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 200;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        _hud = CreateText("Status", 22f, TextAlignmentOptions.TopLeft,
            new Vector2(0f, 1f), new Vector2(20f, -20f), new Vector2(1200f, 160f));
        _banner = CreateText("Announcement", 48f, TextAlignmentOptions.Center,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 200f));
    }

    private TMP_Text CreateText(string label, float size, TextAlignmentOptions alignment,
        Vector2 anchor, Vector2 position, Vector2 dimensions)
    {
        var go = new GameObject(label, typeof(RectTransform));
        go.SetActive(false);
        go.transform.SetParent(_canvas.transform, false);
        var text = go.AddComponent<TextMeshProUGUI>();
        text.font = _font;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = Color.white;
        text.raycastTarget = false;
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = dimensions;
        // TMP initializes its CanvasRenderer/material in Awake when activated.
        // Outline setters touch those references immediately, unlike basic text settings.
        go.SetActive(true);
        text.outlineWidth = 0.2f;
        text.outlineColor = Color.black;
        return text;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        ClearWave();
        _restoreInventory?.Invoke();
        _restoreInventory = null;
        _restoreCarryOverride?.Invoke();
        _restoreCarryOverride = null;
        if (_health != null)
        {
            _health.DeathOverride = null;
            _health.ResetForEncounter();
        }
        if (_controlsCaptured && _movement != null && _input != null && _weapon != null)
            UnlockPlayer();
        if (_playerHealthBar != null)
        {
            _playerHealthBar.gameObject.SetActive(false);
            Destroy(_playerHealthBar.gameObject);
        }
        if (_canvas != null) Destroy(_canvas.gameObject);
        if (_walls != null) Destroy(_walls.gameObject);
    }

    private void OnDestroy() => SceneSaveLoadManager.UnregisterTransientScene(gameObject.scene);
}
