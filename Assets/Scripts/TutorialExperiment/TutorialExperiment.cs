using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>Scene-local experiment and goal. All experiment components live on Place.</summary>
[DefaultExecutionOrder(-1000)]
[DisallowMultipleComponent]
[RequireComponent(typeof(TutorialExperimentResults))]
public class TutorialExperiment : MonoBehaviour
{
    [SerializeField] private Transform _log;
    [SerializeField] private Vector3 _playerStartPosition = new(-17.5f, 5.5f, 0f);

    private class Exposure
    {
        public string Lesson;
        public bool Shown;
        public double? FirstShownSeconds;
        public MovementTooltipLesson.Trigger MovementTrigger;
    }

    private class Report
    {
        public string LogId;
        public double ElapsedSeconds;
        public double? FirstMoveSeconds;
        public double? FirstPickupSeconds;
        public double? FirstPutdownSeconds;
        public int PickupCount;
        public int PutdownCount;
        public int InteractAttempts;
        public int FailedInteractAttempts;
        public int FailedPutdownAttempts;
        public List<Exposure> Tooltips = new();
    }

    private Report _report;
    private Scene _scene;
    private double _startedAt;
    private bool _running;
    private Vector2 _previousPosition;
    private PlayerMovement _movement;
    private PlayerCarry _carry;
    private PlayerInput _input;
    private PlayerTooltips _tooltips;
    private PlayerInteractionHighlight _highlight;
    private InteractInput _interact;
    private TooltipLesson[] _lessons;
    private TutorialExperimentResults _results;
    private readonly Dictionary<TooltipLesson, Exposure> _exposures = new();
    private Vector3Int _goalCell;
    private string _previousTooltipState;
    private string _previousCarryState;
    private bool _previousMovementEnabled;
    private bool _previousHighlightEnabled;
    private bool _previousTooltipsEnabled;
    private bool _previousInputActive;
    private PlayerStates _previousPlayerState;

    private double Elapsed => Time.realtimeSinceStartupAsDouble - _startedAt;

    private void Awake()
    {
        _scene = gameObject.scene;
        _startedAt = Time.realtimeSinceStartupAsDouble;
        _report = new Report();
        _results = GetComponent<TutorialExperimentResults>();
        Assert.IsNotNull(_log, "Assign the experiment's scene log on Place.");
        SceneSaveLoadManager.RegisterTransientScene(_scene);
        // Scene-authored spawn, not a pending transition from another scene.
        PlayerSceneData.HasPendingSpawn = false;
    }

    private void Start()
    {
        _movement = FindFirstObjectByType<PlayerMovement>();
        Assert.IsNotNull(_movement);
        _carry = _movement.GetComponent<PlayerCarry>();
        _input = _movement.GetComponent<PlayerInput>();
        _highlight = _movement.GetComponent<PlayerInteractionHighlight>();
        _interact = _movement.GetComponent<InteractInput>();
        _tooltips = _movement.GetComponentInChildren<PlayerTooltips>();
        Grid grid = GetComponentInParent<Grid>();
        IWeighty log = _log.GetComponent<IWeighty>();
        Assert.IsNotNull(_carry);
        Assert.IsNotNull(_input);
        Assert.IsNotNull(_highlight);
        Assert.IsNotNull(_interact);
        Assert.IsNotNull(_tooltips);
        Assert.IsNotNull(grid);
        Assert.IsNotNull(log);

        _previousTooltipState = _tooltips.CaptureState();
        _previousCarryState = _carry.CaptureState();
        _previousMovementEnabled = _movement.enabled;
        _previousHighlightEnabled = _highlight.enabled;
        _previousTooltipsEnabled = _tooltips.enabled;
        _previousInputActive = _input.inputIsActive;
        PlayerStateController state = _movement.GetComponent<PlayerStateController>();
        _previousPlayerState = state.PlayerState.Value;

        _movement.transform.position = _playerStartPosition;
        Rigidbody2D body = _movement.GetComponent<Rigidbody2D>();
        body.position = _playerStartPosition;
        _movement.StopMovement();
        _movement.GetComponent<PlayerSceneData>().SceneSpawnPosition = _playerStartPosition;
        _carry.ResetState();
        state.ResetPlayerState();
        _movement.enabled = true;
        _highlight.enabled = true;
        _tooltips.enabled = true;
        _input.ActivateInput();
        _tooltips.ResetAllTooltips();
        if (string.IsNullOrEmpty(log.PersistentID))
            log.PersistentID = Guid.NewGuid().ToString();
        _report.LogId = log.PersistentID;
        _goalCell = grid.WorldToCell(transform.position);
        _lessons = _tooltips.GetComponents<TooltipLesson>();
        foreach (TooltipLesson lesson in _lessons)
        {
            var exposure = new Exposure { Lesson = lesson.Id.ToString() };
            _exposures.Add(lesson, exposure);
            _report.Tooltips.Add(exposure);
            lesson.VisibilityChanged += OnVisibilityChanged;
        }
        _carry.ItemPickedUp += OnPickedUp;
        _carry.ItemPlaced += OnPlaced;
        _carry.PutDownAttempted += OnPutDownAttempted;
        _interact.InteractAttempted += OnInteractAttempted;
        _previousPosition = _movement.transform.position;
        _running = true;
    }

    private void Update()
    {
        if (!_running)
            return;
        Vector2 position = _movement.transform.position;
        // Count actual input-driven displacement, not a key press against a wall
        // or the initial experiment spawn. Keep the baseline current while paused.
        if (!_report.FirstMoveSeconds.HasValue && Time.deltaTime > 0f
            && _movement.CurrentMotion.sqrMagnitude > 0f
            && Vector2.Distance(position, _previousPosition) > 0.001f)
            _report.FirstMoveSeconds = Elapsed;
        _previousPosition = position;
    }

    private void OnVisibilityChanged(TooltipLesson lesson, bool visible)
    {
        if (!_running || !visible)
            return;
        Exposure exposure = _exposures[lesson];
        if (exposure.Shown)
            return;
        exposure.Shown = true;
        exposure.FirstShownSeconds = Elapsed;
        if (lesson is MovementTooltipLesson movement)
            exposure.MovementTrigger = movement.RequestTrigger;
    }

    private void OnPickedUp()
    {
        if (!_running)
            return;
        _report.PickupCount++;
        _report.FirstPickupSeconds ??= Elapsed;
    }

    private void OnInteractAttempted(string result)
    {
        if (!_running)
            return;
        _report.InteractAttempts++;
        if (result != "accepted")
            _report.FailedInteractAttempts++;
    }

    private void OnPutDownAttempted(string result)
    {
        if (!_running)
            return;
        if (result != "placed")
            _report.FailedPutdownAttempts++;
    }

    private void OnPlaced(StoredWeightyObject item, Vector3Int cell)
    {
        if (!_running)
            return;
        _report.PutdownCount++;
        _report.FirstPutdownSeconds ??= Elapsed;
        if (item.Record.PersistentID == _report.LogId && cell == _goalCell)
            Finish(true);
    }

    private void Finish(bool showResults)
    {
        if (!_running)
            return;
        _report.ElapsedSeconds = Elapsed;
        _running = false;

        if (showResults)
        {
            // Deactivating input alone does not clear cached movement or a charge.
            _input.DeactivateInput();
            if (_movement.TryGetComponent(out WeaponWielder weapon))
                weapon.AbortCharge();
            _movement.GetComponent<PlayerStateController>().TransitionTo(PlayerStates.Celebrating);
            _movement.StopMovement();
            _movement.enabled = false;
            _movement.GetComponent<Rigidbody2D>().angularVelocity = 0f;
            _highlight.enabled = false;
            _tooltips.enabled = false;
        }
        if (showResults)
            _results.Show(BuildSummary());
    }

    private static string TimeLabel(double? seconds) => seconds.HasValue ? $"{seconds.Value:F2}s" : "not observed";

    private static string HintStatus(Exposure exposure)
    {
        if (!exposure.Shown)
            return "NOT-SHOWN";
        if (exposure.Lesson != nameof(TooltipId.Movement))
            return "SHOWN";
        // Use arrow priority if both trigger conditions occurred on the same frame.
        return (exposure.MovementTrigger & MovementTooltipLesson.Trigger.ArrowKey) != 0
            ? "SHOWN-ARROWS"
            : "SHOWN-INACTIVITY";
    }

    private string BuildSummary()
    {
        var text = new StringBuilder();
        text.AppendLine("TUTORIAL EXPERIMENT — COMPLETE");
        text.AppendLine($"Task time: {_report.ElapsedSeconds:F2}s");
        text.AppendLine($"First move: {TimeLabel(_report.FirstMoveSeconds)}");
        text.AppendLine($"First pickup: {TimeLabel(_report.FirstPickupSeconds)}   |   First putdown: {TimeLabel(_report.FirstPutdownSeconds)}");
        text.AppendLine($"Pickups: {_report.PickupCount}   |   Putdowns: {_report.PutdownCount}");
        text.AppendLine($"Interact attempts: {_report.InteractAttempts} ({_report.FailedInteractAttempts} failed)   |   Failed putdowns: {_report.FailedPutdownAttempts}");
        text.AppendLine();
        foreach (Exposure exposure in _report.Tooltips)
        {
            if (exposure.Lesson == nameof(TooltipId.Putdown))
                continue;
            text.AppendLine($"{exposure.Lesson} hint: {HintStatus(exposure)}   |   First shown: {TimeLabel(exposure.FirstShownSeconds)}");
        }
        return text.ToString();
    }

    private void OnDisable()
    {
        Finish(false);
        if (_lessons != null)
            foreach (TooltipLesson lesson in _lessons)
            {
                if (lesson == null) continue;
                lesson.VisibilityChanged -= OnVisibilityChanged;
            }
        if (_carry != null)
        {
            _carry.ItemPickedUp -= OnPickedUp;
            _carry.ItemPlaced -= OnPlaced;
            _carry.PutDownAttempted -= OnPutDownAttempted;
        }
        if (_interact != null) _interact.InteractAttempted -= OnInteractAttempted;

        // Persistent player objects must not carry experiment progress/locks into
        // the next scene. Disk saves were never touched.
        if (_previousTooltipState != null && _tooltips != null)
        {
            _tooltips.RestoreState(_previousTooltipState);
            _tooltips.enabled = _previousTooltipsEnabled;
        }
        if (_previousCarryState != null && _carry != null)
            _carry.RestoreState(_previousCarryState);
        if (_previousCarryState != null && _movement != null)
        {
            _movement.enabled = _previousMovementEnabled;
            if (_movement.TryGetComponent(out PlayerStateController state))
                state.TransitionTo(_previousPlayerState);
            if (_highlight != null) _highlight.enabled = _previousHighlightEnabled;
            if (_input != null)
            {
                if (_previousInputActive) _input.ActivateInput();
                else _input.DeactivateInput();
            }
        }
    }

    private void OnDestroy() => SceneSaveLoadManager.UnregisterTransientScene(_scene);
}
