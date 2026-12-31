using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>Paint the logical Tilemap once. Rendered maps are derived; state is shared only within this scene.</summary>
[ExecuteAlways, DefaultExecutionOrder(-150)]
[RequireComponent(typeof(Tilemap), typeof(TilemapRenderer))]
public class RiverBankController : MonoBehaviour
{
    [SerializeField] private RiverBankRuleTile _rules;
    [SerializeField] private Tilemap _ground;
    [SerializeField] private Tilemap _water;
    [SerializeField] private RiverBankState _state = RiverBankState.GrassWater;
    private Tilemap _source;
    private TilemapRenderer _sourceRenderer;
    private bool _refreshPending;
    private bool _rebuilding;

    public RiverBankState State => _state;
    public RiverBankRuleTile Rules => _rules;
    public Tilemap Source => _source != null ? _source : (_source = GetComponent<Tilemap>());
    public Tilemap Ground => _ground;
    public Tilemap Water => _water;
    public bool IsConfigured => _rules != null && _ground != null && _water != null;
    public static event Action<Scene, RiverBankState> SceneStateChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetEvents() => SceneStateChanged = null;

    private void Awake() { _source = GetComponent<Tilemap>(); _sourceRenderer = GetComponent<TilemapRenderer>(); }
    private void OnEnable() => RequestRefresh();
    private void OnValidate() => RequestRefresh();
    private void LateUpdate()
    {
        if (!_refreshPending || !gameObject.scene.IsValid() || !gameObject.scene.isLoaded) return;
        if (IsConfigured) Rebuild();
        else
        {
            // Missing output bindings must not make the authoritative painting disappear in the editor.
            if (_sourceRenderer == null) _sourceRenderer = GetComponent<TilemapRenderer>();
            _sourceRenderer.enabled = true;
            _refreshPending = false;
        }
    }

    public void Configure(RiverBankRuleTile rules, Tilemap ground, Tilemap water)
    {
        Assert.IsNotNull(rules);
        Assert.IsNotNull(ground);
        Assert.IsNotNull(water);
        if (ground == Source || water == Source || ground == water)
            throw new ArgumentException("RiverBank needs three distinct Tilemaps.");
        _rules = rules;
        _ground = ground;
        _water = water;
        Rebuild();
    }

    public void RequestRefresh() => _refreshPending = true;

    /// <summary>Applies to all RiverBank controllers in this scene, never other scenes.</summary>
    public void SetState(RiverBankState state) => SetSceneState(gameObject.scene, state);

    public bool ReplaceState(RiverBankState from, RiverBankState to)
    {
        ValidateState(from);
        ValidateState(to);
        if (_state != from) return false;
        SetState(to);
        return true;
    }

    public void SetCell(Vector3Int cell, bool occupied)
    {
        if (_rules == null) throw new InvalidOperationException("Assign RiverBank rules before painting.");
        Source.SetTile(cell, occupied ? _rules : null);
        Source.RefreshAllTiles();
        Rebuild();
        RefreshOccupancy(gameObject.scene);
    }

    public void Rebuild()
    {
        if (_rebuilding || !gameObject.scene.IsValid() || !gameObject.scene.isLoaded) return;
        // Consume even failed requests; retry after an explicit refresh/edit, not every frame.
        _refreshPending = false;
        if (!IsConfigured) throw new InvalidOperationException("RiverBank requires rules and ground/water Tilemaps.");
        ValidateState(_state);
        if (_sourceRenderer == null) _sourceRenderer = GetComponent<TilemapRenderer>();
        var groundRenderer = _ground.GetComponent<TilemapRenderer>();
        var waterRenderer = _water.GetComponent<TilemapRenderer>();
        var groundCollider = _ground.GetComponent<TilemapCollider2D>();
        var waterCollider = _water.GetComponent<TilemapCollider2D>();
        Assert.IsNotNull(groundRenderer);
        Assert.IsNotNull(waterRenderer);
        Assert.IsNotNull(groundCollider);
        Assert.IsNotNull(waterCollider);
        if (_ground.transform.parent != transform.parent || _water.transform.parent != transform.parent)
            throw new InvalidOperationException("RiverBank outputs must be siblings of the logical Tilemap.");
        _rebuilding = true;
        try
        {
            Source.RefreshAllTiles();
            var cells = new List<Vector3Int>();
            var groundTiles = new List<TileBase>();
            var waterTiles = new List<TileBase>();
            bool wet = _state == RiverBankState.GrassWater || _state == RiverBankState.DirtWater;
            bool grass = _state == RiverBankState.GrassWater || _state == RiverBankState.Grass;
            foreach (var cell in Source.cellBounds.allPositionsWithin)
            {
                var tile = Source.GetTile(cell);
                if (tile == null) continue;
                if (tile != _rules) throw new InvalidOperationException("Logical RiverBank map contains a different tile at " + cell);
                var variant = _rules.Resolve(Source.GetSprite(cell));
                cells.Add(cell);
                groundTiles.Add(grass ? variant.Grass : variant.Dirt);
                waterTiles.Add(wet ? variant.Water : null);
            }
            var outputs = new[] {_ground, _water};
            foreach (var output in outputs)
            {
                output.transform.localPosition = transform.localPosition;
                output.transform.localRotation = transform.localRotation;
                output.transform.localScale = transform.localScale;
                output.tileAnchor = Source.tileAnchor;
                output.color = Source.color;
                output.orientation = Source.orientation;
                output.orientationMatrix = Source.orientationMatrix;
                output.ClearAllTiles();
            }
            _ground.SetTiles(cells.ToArray(), groundTiles.ToArray());
            _water.SetTiles(cells.ToArray(), waterTiles.ToArray());
            // Interior RuleTiles resolve against the complete derived footprint, with their own variations.
            _ground.RefreshAllTiles();
            foreach (var cell in cells)
            {
                var matrix = Source.GetTransformMatrix(cell);
                var color = Source.GetColor(cell);
                foreach (var output in outputs)
                {
                    if (!output.HasTile(cell)) continue;
                    // Keep each output's native transform (RuleTile variation or sprite-pivot alignment).
                    var outputMatrix = matrix * output.GetTransformMatrix(cell);
                    output.SetTileFlags(cell, TileFlags.None);
                    output.SetTransformMatrix(cell, outputMatrix);
                    output.SetColor(cell, color);
                    output.SetTileFlags(cell, TileFlags.LockAll);
                }
            }
            // Keep both objects active so terrain-query caches include water even when initially dry.
            _sourceRenderer.enabled = false;
            groundRenderer.enabled = true;
            groundCollider.enabled = true;
            waterRenderer.enabled = wet;
            waterCollider.enabled = wet;
            if (groundCollider.isActiveAndEnabled) groundCollider.ProcessTilemapChanges();
            if (wet && waterCollider.isActiveAndEnabled) waterCollider.ProcessTilemapChanges();
            Physics2D.SyncTransforms();
            _refreshPending = false;
        }
        finally { _rebuilding = false; }
    }

    public static RiverBankState? CaptureSceneState(Scene scene)
    {
        RiverBankState? state = null;
        foreach (var controller in InScene(scene))
        {
            ValidateState(controller._state);
            if (state.HasValue && state.Value != controller._state)
                throw new InvalidOperationException("All RiverBank maps in a scene must share one state.");
            state = controller._state;
        }
        return state;
    }

    public static void RestoreSceneState(Scene scene, RiverBankState? savedState)
    {
        // Missing field in older saves preserves the authored initial scene state.
        var state = savedState ?? CaptureSceneState(scene);
        if (state.HasValue) ApplySceneState(scene, state.Value, false);
    }

    public static void SetSceneState(Scene scene, RiverBankState state) => ApplySceneState(scene, state, true);

    private static void ApplySceneState(Scene scene, RiverBankState state, bool notify)
    {
        ValidateState(state);
        if (!scene.IsValid() || !scene.isLoaded) throw new ArgumentException("A loaded scene is required.");
        var controllers = InScene(scene);
        foreach (var controller in controllers)
            if (!controller.IsConfigured) throw new InvalidOperationException("Unconfigured RiverBank map in " + scene.name);
        foreach (var controller in controllers) controller._state = state;
        foreach (var controller in controllers) controller.Rebuild();
        if (notify)
        {
            RefreshOccupancy(scene);
            SceneStateChanged?.Invoke(scene, state);
        }
    }

    private static List<RiverBankController> InScene(Scene scene)
    {
        var result = new List<RiverBankController>();
        foreach (var root in scene.GetRootGameObjects()) result.AddRange(root.GetComponentsInChildren<RiverBankController>(true));
        return result;
    }

    private static void RefreshOccupancy(Scene scene)
    {
        if (!Application.isPlaying) return;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var occupancy in root.GetComponentsInChildren<OccupancyMap>(true))
                if (occupancy.isActiveAndEnabled && occupancy.IsTerrainInitialized) occupancy.RebuildTerrainOccupancy();
    }

    private static void ValidateState(RiverBankState state)
    {
        if (!Enum.IsDefined(typeof(RiverBankState), state)) throw new ArgumentOutOfRangeException(nameof(state));
    }
}
