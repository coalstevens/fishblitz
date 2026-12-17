using System;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

public static class WoodRackHeavyObjectChecks
{
    private sealed class TestHeat : IHeatSource
    {
        public Temperature Temperature { get; set; }
    }

    [MenuItem("Tools/World Objects/Run Heavy Woodrack Checks")]
    public static void Run()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("Run heavy woodrack checks outside Play Mode.");
            return;
        }
        var root = new GameObject("Heavy woodrack checks") { hideFlags = HideFlags.HideAndDontSave };
        var inactive = new GameObject("Inactive fixtures");
        inactive.transform.SetParent(root.transform, false);
        inactive.SetActive(false);
        var narratorField = typeof(Narrator).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static);
        var stateField = typeof(PlayerState).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static);
        var previousNarrator = narratorField.GetValue(null);
        var previousState = stateField.GetValue(null);
        try
        {
            // Capture feedback in an inactive local queue; never touch scene UI or save files.
            var narratorObject = new GameObject("Test Narrator");
            narratorObject.transform.SetParent(inactive.transform, false);
            narratorField.SetValue(null, narratorObject.AddComponent<Narrator>());
            var player = new GameObject("Test carry");
            player.transform.SetParent(inactive.transform, false);
            var carry = player.AddComponent<PlayerCarry>();
            var strength = player.GetComponent<PlayerStrength>();
            var strengthData = new SerializedObject(strength);
            strengthData.FindProperty("_strengthData").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<StrengthData>("Assets/Core/Player/StrengthData.asset");
            strengthData.ApplyModifiedPropertiesWithoutUndo();
            typeof(PlayerCarry).GetField("_playerStrength", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(carry, strength);
            stateField.SetValue(null, player.AddComponent<PlayerState>());

            foreach (string size in new[] { "Small", "Medium" })
            {
                var prefab = Resources.Load<GameObject>("WorldObjects/WoodRack" + size);
                Check(prefab != null, size + " rack missing.");
                Check(prefab.GetComponent<IWeightyObjectReceiver>() != null && prefab.GetComponent<IWeightyObjectSource>() != null
                    && prefab.GetComponent<UseItemInput.IUsableTarget>() != null, "Rack heavy transfer contracts missing.");
                Check(prefab.GetComponent<IWeightyObjectContainer>() == null, "Rack must not expose an unrestricted stack.");
                var instance = UnityEngine.Object.Instantiate(prefab, inactive.transform);
                if (instance.TryGetComponent<OccupyWorldObjectSpace>(out var occupancy)) occupancy.enabled = false;
                var rack = instance.GetComponent<WoodRack>();
                var data = new SerializedObject(rack);
                int starting = data.FindProperty("_startingWetLogs").intValue + data.FindProperty("_startingDryLogs").intValue;
                int capacity = data.FindProperty("_rackLogCapacity").intValue;
                Check(rack.LogCount == starting, "Starting contents not initialized once.");
                string initial = rack.CaptureState();
                instance.transform.SetParent(root.transform, false);
                instance.SetActive(false);
                instance.SetActive(true);
                Check(rack.CaptureState() == initial, "Enable cycle duplicated contents or changed identity.");
                rack.RestoreState("{\"Logs\":[]}");
                Check(rack.LogCount == 0, "Empty new save incorrectly seeded starting logs.");

                var wet = LogHeavyObjects.CreateStored(true, new Vector3(-2, 4, 0));
                string id = wet.Record.PersistentID;
                Check(rack.TryAddItem(wet), "Wet heavy log rejected.");
                Check(!rack.TryAddItem(wet), "Duplicate identity accepted.");
                Check(!rack.TryAddItem(null) && !rack.TryAddItem(FirewoodHeavyObjects.CreateStored(Vector3.zero)), "Invalid/non-log deposit accepted.");
                var mismatched = LogHeavyObjects.CreateStored(true, Vector3.zero);
                mismatched.Record.PrefabId = LogHeavyObjects.DryPrefabId;
                Check(!rack.TryAddItem(mismatched), "Mismatched log type/prefab accepted.");
                for (int minute = 0; minute < 100; minute++) rack.OnGameMinuteTick();
                string halfway = rack.CaptureState();
                rack.RestoreState(halfway);
                Check(rack.CaptureState() == halfway, "Save round-trip changed records or per-log progress.");
                Check(!rack.TryTakeDryLog(carry), "Wet-only rack dispensed a dry log.");
                for (int minute = 0; minute < 2779; minute++) rack.OnGameMinuteTick();
                Check((string)Logs(rack)[0]["Item"]["TypeName"] == "Wet Log", "Unheated log dried too early.");
                rack.OnGameMinuteTick();
                var dried = Logs(rack)[0]["Item"];
                Check((string)dried["TypeName"] == "Dry Log" && (string)dried["PrefabId"] == "Dry Log"
                    && (string)dried["PersistentID"] == id, "Drying lost identity or failed type/prefab conversion.");
                Check((float)dried["PositionX"] == -2f && (float)dried["PositionY"] == 4f, "Drying lost record position.");

                carry.CarriedStack.Capacity = 0;
                string fullHands = rack.CaptureState();
                Check(!rack.TryTakeDryLog(carry) && rack.CaptureState() == fullHands, "Full hands consumed a log.");
                var restoreStrength = strength.BeginTemporaryCarryOverride(2, 1f);
                try
                {
                    Check(rack.TryTakeDryLog(carry) && rack.LogCount == 0, "Dry-log source transfer failed.");
                    Check(carry.Peek().Record.PersistentID == id && carry.CarriedStack.CurrentWeight == LogHeavyObjects.DryType.Weight,
                        "Source transfer lost identity or weight.");
                    Check(rack.TryAddItem(carry.Peek()), "Carried dry-log deposit rejected.");
                    carry.Pop(); // Existing carried-use caller's commit step.
                    Check(rack.LogCount == 1 && carry.CarriedCount == 0, "Deposit failed exactly-once ownership transfer.");
                }
                finally
                {
                    carry.CarriedStack.Clear();
                    carry.IsCarrying.Value = false;
                    restoreStrength();
                }
                rack.RestoreState("{\"Logs\":[]}");
                for (int i = 0; i < capacity; i++) Check(rack.TryAddItem(LogHeavyObjects.CreateStored(false, Vector3.zero)), "Capacity too small.");
                string fullRack = rack.CaptureState();
                Check(!rack.TryAddItem(LogHeavyObjects.CreateStored(true, Vector3.zero)) && rack.CaptureState() == fullRack,
                    "Full rack mutated contents.");
                instance.SetActive(false);
                Check(!rack.TryAddItem(LogHeavyObjects.CreateStored(false, Vector3.zero)), "Disabled rack accepted a log.");
                instance.SetActive(true);
                Check(rack.CaptureState() == fullRack, "Re-enable duplicated full rack.");

                rack.RestoreState("{\"NumWetLogs\":2,\"NumDryLogs\":1,\"LogTimers\":[100,200]}");
                var migrated = Logs(rack);
                Check(migrated.Count == 3 && (float)migrated[0]["DryingMinutes"] == 100f
                    && (float)migrated[1]["DryingMinutes"] == 200f, "Legacy counts/timers did not migrate.");
                string migratedSave = rack.CaptureState();
                rack.RestoreState(migratedSave);
                Check(rack.CaptureState() == migratedSave, "Migrated IDs changed on new-format restore.");
                rack.RestoreState("{\"NumWetLogs\":0,\"NumDryLogs\":" + (capacity + 1) + ",\"LogTimers\":[]}");
                Check(rack.LogCount == capacity + 1, "Migration silently discarded over-capacity legacy contents.");

                rack.RestoreState("{\"NumWetLogs\":1,\"NumDryLogs\":0,\"LogTimers\":[2868]}");
                var heat = new TestHeat { Temperature = Temperature.Warm };
                instance.GetComponent<HeatSensitive>().AddHeatSource(heat);
                rack.OnGameMinuteTick();
                Check((string)Logs(rack)[0]["Item"]["TypeName"] == "Dry Log", "Warm drying must advance 12 game minutes per tick.");
                instance.GetComponent<HeatSensitive>().RemoveHeatSource(heat);
            }

            var record = new SceneObjectRecord { PrefabId = "WoodRack", Position = new Vector3(3, 4, 0) };
            var legacyRack = record.Instantiate(inactive.transform);
            Check(legacyRack != null && legacyRack.GetComponent<WoodRack>().PrefabId == "WoodRack"
                && legacyRack.transform.position == record.Position, "Legacy Medium rack save ID failed to resolve.");
            Debug.Log("Heavy woodrack checks passed: both assets, initial/empty contents, identity/timer round-trips, wet/dry conversion, warm drying, transfer/capacity rejection, exactly-once ownership, enable cycles and legacy save migration. Play-test input, sounds/animation and offline scene drying.");
        }
        finally
        {
            narratorField.SetValue(null, previousNarrator);
            stateField.SetValue(null, previousState);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static JArray Logs(WoodRack rack) => (JArray)JObject.Parse(rack.CaptureState())["Logs"];
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
