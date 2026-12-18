using System;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using FireState = FireWorldObject.StateData;
using RackState = WoodRack.StateData;
using FireStatus = FireWorldObject.FireStatus;

public static class SceneCatchUpChecks
{
    [MenuItem("Tools/Persistence/Run Scene Catch-Up Checks")]
    public static void Run()
    {
        if (Application.isPlaying) { Debug.LogWarning("Run scene catch-up checks outside Play Mode."); return; }
        Verify();
        VerifyReturnMessage();
        Debug.Log("Scene catch-up checks passed: fuel/drying, final ember minute, live/replay/reload equivalence, ordinary scene JSON and one return-time completion message. No campaign saves touched.");
    }

    private sealed class Fire : GameClock.ITickable, IHeatSource
    {
        public FireState State = new() { State = FireStatus.Hot, HotDuration = 2, EmbersDuration = 1 };
        public Temperature Temperature
        {
            get => State.ProvidesHeat ? Temperature.Warm : Temperature.Freezing;
            set => throw new NotSupportedException();
        }
        public void OnGameMinuteTick() => State.AdvanceMinute();
    }
    private sealed class Rack : GameClock.ITickable
    {
        public RackState State = NewRack();
        public Fire Fire;
        public void OnGameMinuteTick() => State.AdvanceMinute(Fire.Temperature);
    }
    private static readonly MethodInfo Replay = typeof(SceneSaveLoadManager).GetMethod("ReplayMinutes", BindingFlags.NonPublic | BindingFlags.Static);
    private static void Advance(GameClock.ITickable rack, GameClock.ITickable fire, int minutes) =>
        Replay.Invoke(null, new object[] { new[] { rack }, new[] { fire }, minutes });

    // Pure checks execute against the actual compiled models and scene-load replay method.
    public static void Verify()
    {
        var fuel = new FireState { HotDuration = 2, EmbersDuration = 1 };
        Check(fuel.TryAddFuel() && fuel.State == FireStatus.Ready && !fuel.ProvidesHeat, "Dead -> Ready failed.");
        Check(!fuel.TryAddFuel() && fuel.TryIgnite() && !fuel.TryIgnite(), "Ready fuel/ignition failed.");
        fuel.AdvanceMinute(); fuel.AdvanceMinute();
        Check(fuel.State == FireStatus.Embers && fuel.ProvidesHeat, "Embers expired early.");
        Check(fuel.TryAddFuel() && fuel.State == FireStatus.Hot && fuel.RemainingMinutes == 3, "Refuel must reset, not add duration.");

        var fire = new Fire(); var rack = new Rack { Fire = fire };
        Advance(rack, fire, 3);
        Check(fire.State.State == FireStatus.Dead && rack.State.Logs[0].DryingMinutes == 36, "Final ember minute lost heat.");
        Advance(rack, fire, 1);
        Check(rack.State.Logs[0].DryingMinutes == 37, "Expired fire kept heating the rack.");
        Advance(rack, fire, -10);
        Check(rack.State.Logs[0].DryingMinutes == 37, "Negative elapsed time changed state.");

        var replayFire = new Fire(); var replayRack = new Rack { Fire = replayFire };
        Advance(replayRack, replayFire, 100);
        var liveFire = new Fire(); var liveRack = new Rack { Fire = liveFire };
        for (int i = 0; i < 100; i++) { liveRack.OnGameMinuteTick(); liveFire.OnGameMinuteTick(); }
        Check(Json(replayRack.State) == Json(liveRack.State) && Json(replayFire.State) == Json(liveFire.State), "Loaded and returned-scene updates diverged.");
        var resumedFire = new Fire(); var resumedRack = new Rack { Fire = resumedFire };
        Advance(resumedRack, resumedFire, 2);
        resumedFire.State = JsonConvert.DeserializeObject<FireState>(Json(resumedFire.State));
        resumedRack.State = JsonConvert.DeserializeObject<RackState>(Json(resumedRack.State));
        Advance(resumedRack, resumedFire, 98);
        Check(Json(resumedRack.State) == Json(replayRack.State) && Json(resumedFire.State) == Json(replayFire.State), "Save/reload changed catch-up.");

        var state = NewRack();
        state.AdvanceMinute(Temperature.Warm);
        Check(state.Logs[0].DryingMinutes == 12, "Heated drying must be 12x.");
        state.Logs[0].DryingMinutes = 2879;
        Check(state.AdvanceMinute(Temperature.Freezing) == 1 && state.Logs[0].Item.TypeName == "Dry Log"
            && state.Logs[0].Item.PrefabId == "Dry Log" && state.Logs[0].Item.PersistentID == "log"
            && state.Logs[0].Item.PositionX == -2, "Drying lost identity, type or position.");
        Check(state.AdvanceMinute(Temperature.Warm) == 0, "Dry log completed repeatedly.");
        Check(!state.TryStore(Item("other")) && !state.TryStore(Item("log")), "Capacity/duplicate accepted.");
        Check(!RackState.IsLog(new StoredWeightyObjectSaveData { TypeName = "Wet Log", PrefabId = "Dry Log", PersistentID = "bad" }), "Mismatched log accepted.");
        ExpectJsonFailure(() => JsonConvert.DeserializeObject<RackState>("{\"NumWetLogs\":1,\"LogTimers\":[100]}"), "Old rack format accepted.");
        ExpectJsonFailure(() => JsonConvert.DeserializeObject<FireState>("{\"State\":2}"), "Old fire format accepted.");

        var record = new SceneObjectRecord { PrefabId = "WoodRackSmall", PersistentID = "rack", Position = new Vector3(-2, 4, 0), StateJson = Json(state) };
        var settings = new JsonSerializerSettings { Converters = new List<JsonConverter> { new Vector3Converter() } };
        string json = JsonConvert.SerializeObject(record, settings);
        var restored = JsonConvert.DeserializeObject<SceneObjectRecord>(json, settings);
        Check(restored.StateJson == record.StateJson && restored.PersistentID == "rack" && restored.Position.x == -2, "Ordinary scene record round-trip failed.");
        Check(typeof(SceneObjectRecord).GetField("ObjectState") == null, "Parallel typed-state save path remains.");
        var global = typeof(SceneSaveLoadManager).GetNestedType("PlayerComponentsSaveData", BindingFlags.NonPublic);
        Check(global.GetField("SceneWrites") == null && global.GetField("PersistentStates") == null && global.GetField("GameMinute") != null,
            "Global object-state store remains, or clock time will be lost.");
    }

    private static void VerifyReturnMessage()
    {
        var root = new GameObject("Catch-up check") { hideFlags = HideFlags.HideAndDontSave }; root.SetActive(false);
        try
        {
            var rack = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("WorldObjects/WoodRackSmall"), root.transform).GetComponent<WoodRack>();
            typeof(WoodRack).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(rack, null);
            var state = NewRack(); state.Logs[0].DryingMinutes = 2868;
            rack.RestoreState(Json(state));
            var fire = new Fire();
            rack.GetComponent<HeatSensitive>().AddHeatSource(fire);
            Advance(rack, fire, 4);
            var pending = typeof(WoodRack).GetField("_pendingDryingMessage", BindingFlags.NonPublic | BindingFlags.Instance);
            Check((bool)pending.GetValue(rack) && rack.SavedState.Logs[0].Item.TypeName == "Dry Log", "Return catch-up did not queue completion.");
            rack.RestoreState(rack.CaptureState());
            Advance(rack, fire, 5);
            Check(!(bool)pending.GetValue(rack), "Already-dry restored rack repeated completion.");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
    private static RackState NewRack() => new() { Capacity = 1, Logs = new List<WoodRack.LogState> { new() { Item = Item("log") } } };
    private static StoredWeightyObjectSaveData Item(string id) => new() { TypeName = "Wet Log", PrefabId = "Wet Log", PersistentID = id, PositionX = -2 };
    private static string Json(object value) => JsonConvert.SerializeObject(value);
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void ExpectJsonFailure(Action action, string message)
    {
        bool failed = false; try { action(); } catch (JsonSerializationException) { failed = true; } Check(failed, message);
    }
}
