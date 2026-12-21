using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Assertions;

// Imported clips are sub-assets; resolve their actual local IDs on editor load/import.
[InitializeOnLoad]
public class RodAnimationSetup : AssetPostprocessor
{
    private const string RodPath = "Assets/Art/Characters/Main Character/Rod_Main.aseprite";
    private const string ControllerPath = "Assets/Art/Characters/Main Character/Main_Flat.controller";
    private static readonly string[] StateNames = { "S_Idle_Rod", "S_Running_Rod", "S_Cast", "S_Casting", "S_Fishing" };

    static RodAnimationSetup()
    {
        EditorApplication.delayCall += EnsureRodStates;
    }

    private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
        string[] movedAssets, string[] movedFromAssetPaths)
    {
        if (importedAssets.Contains(RodPath) || importedAssets.Contains(ControllerPath))
            EditorApplication.delayCall += EnsureRodStates;
    }

    private static void EnsureRodStates()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null) return;

        var clips = AssetDatabase.LoadAllAssetsAtPath(RodPath).OfType<AnimationClip>().ToArray();
        var machine = controller.layers[0].stateMachine;
        bool changed = false;
        for (int i = 0; i < StateNames.Length; i++)
        {
            string stateName = StateNames[i];
            var clip = clips.FirstOrDefault(candidate => candidate.name == stateName);
            if (clip == null) continue;
            var state = machine.states.Select(child => child.state)
                .FirstOrDefault(candidate => candidate.name == stateName);
            if (state != null && state.motion == clip) continue;
            if (state == null) state = machine.AddState(stateName, new Vector3(980, 60 + i * 80));
            state.motion = clip;
            EditorUtility.SetDirty(state);
            changed = true;
        }

        if (!changed) return;
        EditorUtility.SetDirty(machine);
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssetIfDirty(controller);
    }

    private static void VerifyCastHandoff()
    {
        var root = PrefabUtility.LoadPrefabContents("Assets/Core/Player/Player.prefab");
        try
        {
            var game = root.GetComponentInChildren<FishingGame>(true);
            var presentation = root.GetComponentInChildren<PlayerAnimatorController>(true);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            void Set(object owner, string name, object value) => owner.GetType().GetField(name, flags).SetValue(owner, value);
            void Call(string name, params object[] args) => typeof(FishingGame).GetMethod(name, flags).Invoke(game, args);
            Set(presentation, "_fishingGame", game);
            var castClip = AssetDatabase.LoadAllAssetsAtPath(RodPath).OfType<AnimationClip>()
                .First(clip => clip.name == "S_Cast");
            Set(presentation, "_castAnimationDuration", castClip.length);
            Assert.IsTrue(Mathf.Abs(presentation.CastReleaseTime - 0.595f) < 0.001f,
                "Flight must start at the shortened S_Cast clip's end (595ms).");
            Set(presentation, "_castAnimationDuration", castClip.length + 0.085f);
            Assert.IsTrue(Mathf.Abs(presentation.CastReleaseTime - 0.68f) < 0.001f,
                "Release timing must follow the full clip duration, without subtracting 85ms.");
            Set(presentation, "_castAnimationDuration", castClip.length);
            Set(game, "_presentation", presentation);
            Set(game, "_castPhase", new CastPhase());
            Set(game, "_castOrigin", root.transform.position);
            Set(game, "_castDirection", Vector3.right);
            var drift = root.GetComponentInChildren<FishingDriftView>(true);
            Call("BeginWindup");
            Assert.IsTrue(game.IsCasting);
            Assert.AreEqual(FishingGame.RodPose.Cast, game.CurrentRodPose);
            Assert.IsFalse(drift.gameObject.activeSelf, "Hand-animated cast must not show the gameplay bobber.");
            Call("LaunchCast");
            Assert.AreEqual(FishingGame.RodPose.Casting, game.CurrentRodPose);
            Assert.IsTrue(drift.gameObject.activeSelf);
            Assert.AreEqual(presentation.CastBobberReleasePosition,
                (Vector3)typeof(FishingGame).GetField("_castStart", flags).GetValue(game));
            var sprite = (GameObject)typeof(PlayerAnimatorController).GetField("_DefaultSprite", flags).GetValue(presentation);
            Assert.IsTrue(Vector3.Distance(sprite.transform.InverseTransformPoint(presentation.CastBobberReleasePosition),
                new Vector3(0.765625f, 3.109375f)) < 0.001f,
                "Launch must retain the deleted frame's release position, not the new last frame's position.");
            foreach (var pose in new[] { FishingGame.RodPose.Casting, FishingGame.RodPose.Fishing })
            {
                Call("SetRodPose", pose);
                Vector3 tip = presentation.FishingRodTipPosition;
                Vector3 local = sprite.transform.InverseTransformPoint(tip);
                Assert.IsTrue(local.x > 0f && local.y > 1f, "Held rod tip must be above/in front of the player.");
                if (pose == FishingGame.RodPose.Fishing)
                    Assert.IsTrue(Vector2.Distance(local, new Vector2(0.796875f, 1.890625f)) < 0.001f,
                        "S_Fishing tip must match the updated artwork (canvas pixel 73,51 at 32 PPU).");
                Vector3 velocity = presentation.CastBobberReleaseVelocity;
                Assert.IsTrue(Mathf.Abs(Mathf.Abs(velocity.x) - 32f / (32f * 0.085f)) < 0.001f
                    && Mathf.Abs(velocity.y - 18f / (32f * 0.085f)) < 0.001f,
                    "Release velocity must use final-frame pixel travel / 85ms, not charge power.");
                Vector3 scale = presentation.transform.localScale;
                presentation.transform.localScale = new Vector3(-scale.x, scale.y, scale.z);
                Vector3 mirrored = presentation.FishingRodTipPosition;
                Vector3 mirroredVelocity = presentation.CastBobberReleaseVelocity;
                Assert.IsTrue(Mathf.Abs(velocity.x + mirroredVelocity.x) < 0.001f
                    && Mathf.Abs(velocity.y - mirroredVelocity.y) < 0.001f);
                Assert.IsTrue(Mathf.Abs((tip.x + mirrored.x) * 0.5f - presentation.transform.position.x) < 0.001f);
                Assert.IsTrue(Mathf.Abs(tip.y - mirrored.y) < 0.001f);
                presentation.transform.localScale = scale;
            }
            Set(game, "_state", root.GetComponent<PlayerState>());
            Set(game, "_reelingInSound", null);
            Call("BeginTickerPhase");
            Assert.AreEqual(FishingGame.RodPose.Fishing, game.CurrentRodPose,
                "Hooking into Ticker must retain S_Fishing.");
            Assert.IsFalse(((SpriteRenderer)new SerializedObject(drift).FindProperty("_bobber").objectReferenceValue).enabled,
                "Hooking hides the water bobber while retaining the frozen fish.");
            var ticker = (FishingTickerView)typeof(FishingGame).GetField("_tickerView", flags).GetValue(game);
            var phase = (TickerPhase)typeof(FishingGame).GetField("_tickerPhase", flags).GetValue(game);
            Assert.IsFalse(ticker.IsReady, "Hook must start with the intro, not gameplay.");
            Call("OnClickStarted", default(UnityEngine.InputSystem.InputAction.CallbackContext));
            Assert.IsFalse((bool)typeof(FishingGame).GetField("_clickQueued", flags).GetValue(game),
                "Intro input must not buffer a future click.");
            Call("ProcessClick");
            Assert.IsFalse(phase.IsFinished, "Intro clicks must be discarded, not miss.");
            Assert.AreEqual(0, phase.Hits);
            Call("AdvanceTicker", 0.1f);
            Assert.AreEqual(1f, phase.RemainingFraction, "HOOK! must not consume timer.");
            Set(game, "_clickQueued", true);
            Call("AdvanceTicker", 20f);
            Assert.IsFalse((bool)typeof(FishingGame).GetField("_clickQueued", flags).GetValue(game),
                "Timeout must discard that frame's queued click.");
            Assert.IsTrue(phase.HasTimedOut, "Intro plus 10 seconds must fail the attempt.");
            Assert.IsFalse((bool)typeof(FishingGame).GetField("_isTicking", flags).GetValue(game));
            Assert.IsFalse(ticker.gameObject.activeSelf, "Timeout must hide the HUD and callout.");
            Assert.IsFalse(drift.gameObject.activeSelf, "Timeout must hide the held fish.");
            Assert.AreEqual(FishingGame.RodPose.None, game.CurrentRodPose);
            Call("BeginTickerPhase");
            Assert.IsFalse(ticker.IsReady, "The next attempt must replay HOOK!.");
            Call("CancelGame");
            Assert.IsFalse(ticker.gameObject.activeSelf, "Cancellation during HOOK! must hide its view.");
            Assert.AreEqual(FishingGame.RodPose.None, game.CurrentRodPose);
            Assert.IsFalse(game.IsCasting);
            Assert.IsNull(typeof(FishingGame).GetField("_castFlight", flags).GetValue(game));
            Assert.IsFalse(drift.gameObject.activeSelf);
            Call("BeginWindup");
            Call("CancelGame");
            Assert.IsFalse(game.IsCasting, "Cancel must clear the windup too.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    [MenuItem("Tools/Player/Run Rod Animation Checks")]
    private static void RunChecks()
    {
        EnsureRodStates();
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        Assert.IsNotNull(controller);
        foreach (string stateName in StateNames)
        {
            var state = controller.layers[0].stateMachine.states.Select(child => child.state)
                .FirstOrDefault(candidate => candidate.name == stateName);
            Assert.IsNotNull(state, $"{stateName} must exist in Main_Flat.");
            var clip = state.motion as AnimationClip;
            Assert.IsNotNull(clip, $"{stateName} must reference the imported rod clip.");
            Assert.AreEqual(RodPath, AssetDatabase.GetAssetPath(clip));
            Assert.AreEqual(stateName, clip.name);
            Assert.AreEqual(stateName != "S_Cast", clip.isLooping,
                $"{stateName}: cast must play once; idle/run/held poses must loop.");
            if (stateName == "S_Cast")
                Assert.IsTrue(Mathf.Abs(clip.length - 0.595f) < 0.001f,
                    "S_Cast timing changed; verify bobber release handoff against the artwork.");
        }
        var rod = AssetDatabase.LoadAssetAtPath<Rod>("Assets/Resources/Items/Rod.asset");
        Assert.IsNotNull(rod);
        Assert.AreEqual("Fishing Rod", rod.ItemLabel, "Rod animation selection uses the item's label.");
        VerifyCastHandoff();
        Debug.Log("Rod animation checks passed: clip bindings, one-shot timing, held poses, windup/flight/cancel, mirrored attachments, item label.");
    }
}
