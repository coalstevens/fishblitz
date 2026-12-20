using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Isolated focused-action interruption checks. No campaign saves or Play Mode needed.</summary>
public static class PlayerFocusChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Player/Run Focus Interruption Checks")]
    public static void Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run outside Play Mode.");
        var root = PrefabUtility.LoadPrefabContents("Assets/Core/Player/Player.prefab");
        try
        {
            var state = root.GetComponent<PlayerState>();
            foreach (var focused in new[] { PlayerStates.Fishing, PlayerStates.Catching, PlayerStates.Birding,
                PlayerStates.BowCharging, PlayerStates.ThrowCharging })
            {
                // Do not involve a live weapon or the global player state in this state-only check.
                state.TransitionTo(focused);
                state.InterruptOnHit();
                Check(state.Current.Value == PlayerStates.Idle, focused + " survived a hit.");
            }
            foreach (var preserved in new[] { PlayerStates.Crouched, PlayerStates.Diving })
            {
                state.TransitionTo(preserved);
                state.InterruptOnHit();
                Check(state.Current.Value == preserved, "Hit unexpectedly changed " + preserved);
            }
            state.TransitionTo(PlayerStates.Idle);
            VerifyAcceptedHit(root, state);
            VerifyFishingCancellation(root, state);
            VerifyBirdingCancellation(root, state);
            VerifyAimCancellation(root);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        Debug.Log("Focus interruption checks passed: accepted/invulnerable/reentrant hits, focused states, fishing cleanup, binocular HUD, bow cancellation and release latch.");
    }

    private static void VerifyAcceptedHit(GameObject root, PlayerState state)
    {
        var health = root.GetComponent<PlayerHealth>();
        Set(health, "_state", state);
        Set(health, "_playerCarry", root.GetComponent<PlayerCarry>());
        Set(health, "_playerWheelBarrow", root.GetComponent<PlayerWheelBarrow>());
        health.CurrentHealth.Value = 5f;
        health.IsInvulnerable.Value = false;
        health.DeathOverride = () => { }; // Lethal fixture avoids starting Edit Mode coroutines/respawns.
        int hits = 0;
        health.HitTaken += () => { hits++; health.TakeDamage(1f); };
        state.TransitionTo(PlayerStates.Birding);
        health.IsInvulnerable.Value = true;
        health.TakeDamage(5f);
        Check(hits == 0 && state.Current.Value == PlayerStates.Birding, "Invulnerable hit interrupted an action.");
        health.IsInvulnerable.Value = false;
        health.TakeDamage(5f);
        Check(hits == 1 && health.CurrentHealth.Value == 0f && state.Current.Value == PlayerStates.Idle,
            "Accepted hit failed to interrupt, or reentrant hit escaped the guard.");
    }

    private static void VerifyFishingCancellation(GameObject root, PlayerState state)
    {
        var game = root.GetComponentInChildren<FishingGame>(true);
        Set(game, "_state", state);
        Set(game, "_input", root.GetComponent<PlayerInput>());
        Invoke(game, "OnEnable");
        try
        {
            foreach (string phase in new[] { "_isCharging", "_isCasting", "_isDrifting", "_isTicking", "_landing" })
            {
                state.TransitionTo(PlayerStates.Catching);
                Set(game, phase, true);
                state.InterruptOnHit();
                Check(!(bool)Get(game, phase), "Fishing phase survived interruption: " + phase);
                foreach (var view in new[] { "_powerView", "_driftView", "_tickerView", "_catchView" })
                    Check(!((Component)Get(game, view)).gameObject.activeSelf, "Fishing view stayed visible: " + view);
            }
        }
        finally { Invoke(game, "OnDisable"); }
    }

    private static void VerifyBirdingCancellation(GameObject root, PlayerState state)
    {
        var game = root.GetComponentInChildren<BirdingGame>(true);
        Check(game != null, "Missing binocular HUD.");
        Set(game, "_state", state);
        state.TransitionTo(PlayerStates.Birding);
        game.gameObject.SetActive(true);
        Invoke(game, "OnEnable");
        try
        {
            state.InterruptOnHit();
            Check(!game.gameObject.activeSelf, "Binocular HUD stayed active after interruption.");
        }
        finally { Invoke(game, "OnDisable"); }
    }

    private static void VerifyAimCancellation(GameObject root)
    {
        var aim = root.GetComponentInChildren<PlayerAimProvider>(true);
        var wielder = aim.GetComponent<WeaponWielder>();
        Set(aim, "_wielder", wielder);
        // Both movement-enabled (Idle) and stationary bows must cancel, without relying on state.
        Set(wielder, "_controlsPlayerState", false);
        var health = root.GetComponent<PlayerHealth>();
        Set(health, "_hasDied", false);
        health.CurrentHealth.Value = 5f;
        health.IsInvulnerable.Value = false;
        Set(aim, "_health", health);
        Invoke(aim, "OnEnable");
        try
        {
            Set(wielder, "_isCharging", true);
            health.TakeDamage(5f);
            Check(!(bool)Get(wielder, "_isCharging") && (bool)Get(aim, "_requiresRelease"),
                "Hit failed to cancel aiming or reserve the held press.");
            typeof(PlayerAimProvider).GetMethod("OnUseCanceled", Private).Invoke(aim, new object[] { default(InputAction.CallbackContext) });
            Check(!(bool)Get(aim, "_requiresRelease"), "Release did not rearm aiming.");
        }
        finally { Invoke(aim, "OnDisable"); }
    }

    private static object Get(object owner, string field) => owner.GetType().GetField(field, Private).GetValue(owner);
    private static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Private).SetValue(owner, value);
    private static void Invoke(object owner, string method) => owner.GetType().GetMethod(method, Private).Invoke(owner, null);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
