using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Read-only prefab checks and disposable binding fixtures; no campaign saves or asset writes.</summary>
public static class PlayerUIChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Player/Run Player UI Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run outside Play Mode.");
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Core/Player/Player.prefab");
        var uiPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Core/PlayerUI.prefab");
        var config = AssetDatabase.LoadAssetAtPath<BootstrapperConfig>("Assets/Core/BootConfig.asset");
        Require(playerPrefab != null && uiPrefab != null && config != null, "Missing player/UI/bootstrap assets.");
        Require(playerPrefab.transform.Find("PlayerUI") == null, "Screen UI must not be parented to the player.");
        Require(playerPrefab.GetComponentInChildren<EnergyBar>(true) == null
            && playerPrefab.GetComponentInChildren<Narrator>(true) == null,
            "Energy HUD/Narrator must belong to the separate UI.");
        Require(playerPrefab.GetComponentInChildren<FishingGame>(true) != null
            && playerPrefab.GetComponentInChildren<BirdingGame>(true) != null
            && playerPrefab.GetComponentInChildren<PlayerDialogue>(true) != null,
            "Character-attached visuals must stay with the player.");
        var fishing = playerPrefab.GetComponentInChildren<FishingGame>(true);
        foreach (string field in new[] { "_powerView", "_driftView", "_tickerView", "_catchView" })
            Require((Component)Get(fishing, field) != null, "Nested fishing prefab reference lost: " + field);
        Require(!uiPrefab.activeSelf && config.PlayerUIPrefab == uiPrefab.GetComponent<PlayerUI>(),
            "Bootstrapper must reference the inactive PlayerUI prefab.");
        foreach (var prefab in config.AllScenePrefabs)
            Require(prefab != uiPrefab, "Do not also spawn UI through AllScenePrefabs.");
        foreach (var canvas in uiPrefab.GetComponentsInChildren<Canvas>(true))
            Require(canvas.renderMode == RenderMode.ScreenSpaceOverlay, "PlayerUI must contain only screen-space canvases.");

        var scene = EditorSceneManager.NewPreviewScene();
        GameObject holder = null;
        try
        {
            holder = new GameObject("Inactive Player UI fixtures");
            holder.SetActive(false);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(holder, scene);
            var first = Object.Instantiate(playerPrefab, holder.transform).GetComponent<ToggleMenuInput>();
            var second = Object.Instantiate(playerPrefab, holder.transform).GetComponent<ToggleMenuInput>();
            var ui = Object.Instantiate(uiPrefab, holder.transform).GetComponent<PlayerUI>();
            var menu = (GameObject)Get(ui, "_gameMenu");
            var dev = (DevMenu)Get(ui, "_devMenu");
            var bar = (EnergyBar)Get(ui, "_energyBar");
            var journal = (Journal)Get(ui, "_journal");
            Invoke(first, "Awake");
            Invoke(second, "Awake");

            ui.Bind(first);
            Require(Get(first, "_gameMenu") == menu && !menu.activeSelf, "Binding must start with the menu closed.");
            Require(Get(dev, "_toggleMenuInput") == first && Get(dev, "_health") == first.GetComponent<PlayerHealth>(),
                "Developer commands must target the bound player.");
            Require(Get(journal, "_captureLogs") == first.GetComponent<PlayerCaptureLogs>(), "Journal must use the bound logs.");
            var firstEnergy = first.GetComponent<PlayerEnergyManager>();
            var secondEnergy = second.GetComponent<PlayerEnergyManager>();
            Invoke(bar, "OnEnable");
            firstEnergy.CurrentEnergy.Value = firstEnergy.MaxEnergy;
            float width = bar.GetComponent<Image>().rectTransform.sizeDelta.x;
            Require(width > 0f, "Full energy width must be positive.");
            firstEnergy.CurrentEnergy.Value = firstEnergy.MaxEnergy / 2;
            Require(bar.GetComponent<Image>().rectTransform.sizeDelta.x < width, "Energy changes must update the bound bar.");
            Invoke(bar, "OnDisable");
            Invoke(bar, "OnEnable");
            firstEnergy.CurrentEnergy.Value = firstEnergy.MaxEnergy;
            Require(Mathf.Approximately(bar.GetComponent<Image>().rectTransform.sizeDelta.x, width),
                "Re-enabling must not shrink the stored full bar width.");

            Invoke(first, "OnToggleMenu");
            Require(menu.activeSelf, "Menu input must open the separate menu.");
            ui.Bind(second);
            Require(!menu.activeSelf && Get(first, "_gameMenu") == null && !(bool)Get(first, "_isMenuOpen"),
                "Rebinding must close and disconnect the old player's menu.");
            Require(Get(dev, "_health") == second.GetComponent<PlayerHealth>()
                && Get(journal, "_captureLogs") == second.GetComponent<PlayerCaptureLogs>(),
                "Rebinding must replace all actor-specific dependencies.");
            Invoke(bar, "OnEnable");
            secondEnergy.CurrentEnergy.Value = secondEnergy.MaxEnergy;
            firstEnergy.CurrentEnergy.Value = 0;
            Require(Mathf.Approximately(bar.GetComponent<Image>().rectTransform.sizeDelta.x, width),
                "Old player energy must no longer affect the UI.");
            Invoke(second, "OnToggleMenu");
            Invoke(ui, "OnDisable");
            Require(Get(second, "_gameMenu") == null && !menu.activeSelf
                && Get(bar, "_energyManager") == null && Get(bar, "_unsubscribe") == null
                && Get(journal, "_captureLogs") == null && Get(dev, "_health") == null,
                "UI disable/unload must release player references and energy subscriptions.");
            ui.Unbind(); // Idempotent cleanup.
        }
        finally
        {
            if (holder != null) Object.DestroyImmediate(holder);
            EditorSceneManager.ClosePreviewScene(scene);
        }
        Debug.Log("Player UI checks passed: prefab separation, bootstrap wiring, menu ownership, energy updates/re-enable, rebind and cleanup. Play Mode still required for input-map switching and scene transitions.");
    }

    private static object Get(object owner, string field) => owner.GetType().GetField(field, Private).GetValue(owner);
    private static void Invoke(object owner, string method) => owner.GetType().GetMethod(method, Private).Invoke(owner, null);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
