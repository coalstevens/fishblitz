using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Checks authored prefab wiring and public presentation APIs in isolated preview scenes.</summary>
public static class FishingViewChecks
{
    private const string PlayerPath = "Assets/Core/Player/Player.prefab";

    [MenuItem("Tools/Fishing/Run View Checks")]
    public static void Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run view checks outside Play Mode.");
        var root = PrefabUtility.LoadPrefabContents(PlayerPath);
        try
        {
            var game = root.GetComponentInChildren<FishingGame>(true);
            VerifyWiring(game);
            VerifyPresentation(root, game);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }

        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/WheelBarrow_Test.unity");
        try
        {
            int count = 0;
            foreach (var sceneRoot in scene.GetRootGameObjects())
                foreach (var game in sceneRoot.GetComponentsInChildren<FishingGame>(true))
                {
                    VerifyWiring(game);
                    count++;
                }
            Check(count == 1, "Standalone WheelBarrow_Test player must own one fishing game.");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
        Debug.Log("Fishing child-view checks passed: prefab bindings, permanent children, palettes, native art, water sorting, fade, line attachment, world positions, mirroring, cancellation and reusable catch view.");
    }

    private static T Ref<T>(UnityEngine.Object owner, string field) where T : UnityEngine.Object
    {
        var value = new SerializedObject(owner).FindProperty(field)?.objectReferenceValue as T;
        Check(value != null, owner.name + " missing " + field);
        return value;
    }

    private static void VerifyWiring(FishingGame game)
    {
        Check(game != null, "Missing FishingGame.");
        var views = new Component[] { Ref<FishingPowerView>(game, "_powerView"), Ref<FishingDriftView>(game, "_driftView"),
            Ref<FishingTickerView>(game, "_tickerView"), Ref<FishingCatchView>(game, "_catchView") };
        var names = new[] { "PowerView", "DriftView", "TickerView", "CatchView" };
        var player = game.GetComponentInParent<PlayerCarry>();
        Check(player != null && game.transform.parent == player.transform, "Fishing must be a direct player child.");
        Check(game.transform.localPosition == Vector3.zero && game.transform.localScale == Vector3.one,
            "Fishing root must have an identity transform.");
        Check(game.GetComponent<SpriteRenderer>() == null && game.transform.childCount == 5,
            "Legacy HUD objects/renderers remain on Fishing (expected species + four views).");
        var mirror = player.GetComponentInChildren<PlayerAnimatorController>(true);
        Check(mirror != null && !game.transform.IsChildOf(mirror.transform), "Fishing must not inherit character-art mirroring.");
        for (int i = 0; i < views.Length; i++)
        {
            var view = views[i];
            Check(view.transform.parent == game.transform && !view.gameObject.activeSelf,
                "Views must be permanent, initially inactive children: " + view.name);
            Check(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(view.gameObject)
                == "Assets/Core/Player/Fishing/" + names[i] + ".prefab", "Wrong nested view prefab: " + view.name);
        }
        foreach (var t in game.GetComponentsInChildren<Transform>(true))
            Check(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0, "Missing fishing script: " + t.name);
        foreach (var renderer in game.GetComponentsInChildren<SpriteRenderer>(true))
            Check(renderer.sharedMaterial != null && renderer.sharedMaterial.shader.name == "Universal Render Pipeline/2D/Sprite-Unlit-Default",
                "Fishing sprites must use an authored unlit material: " + renderer.name);
        var settings = new SerializedObject(game);
        Near(settings.FindProperty("_bobberSpeed").floatValue, 1.75f, "Bobber top speed changed.");
        Near(settings.FindProperty("_bobberAcceleration").floatValue, 5f, "Bobber acceleration changed.");
        Check(settings.FindProperty("_fishSpawnInterval").vector2Value == new Vector2(10f, 18f), "Wrong spawn delay.");
        Check(settings.FindProperty("_barSprite") == null, "Retired HUD fields remain on the controller.");
    }

    private static void VerifyPresentation(GameObject root, FishingGame game)
    {
        var power = Ref<FishingPowerView>(game, "_powerView");
        var drift = Ref<FishingDriftView>(game, "_driftView");
        var tickerView = Ref<FishingTickerView>(game, "_tickerView");
        var catchView = Ref<FishingCatchView>(game, "_catchView");
        int objectCount = root.GetComponentsInChildren<Transform>(true).Length;
        var fill = Ref<SpriteRenderer>(power, "_fill");
        power.SetVisible(true);
        foreach (float value in new[] { 0f, 0.5f, 1f })
        {
            power.Render(value);
            Near(fill.transform.localScale.y, 0.75f * value, "Charge fill height wrong.");
            Near(fill.transform.localPosition.y - fill.transform.localScale.y * 0.5f, -0.375f, "Charge fill must be bottom anchored.");
            Check(fill.color == Color.white && fill.enabled == (value > 0f), "Charge fill color/visibility wrong.");
        }
        Near(power.transform.localPosition.x, 0.5f, "Power X offset changed.");
        Near(power.transform.localPosition.y, 1f, "Power Y offset changed.");

        var frame = Ref<SpriteRenderer>(tickerView, "_frame");
        var cursor = Ref<SpriteRenderer>(tickerView, "_cursor");
        var target = Ref<SpriteRenderer>(tickerView, "_fill");
        var left = Ref<SpriteRenderer>(tickerView, "_leftCap");
        var right = Ref<SpriteRenderer>(tickerView, "_rightCap");
        var sprites = new[] { cursor.sprite, Ref<Sprite>(tickerView, "_armedCap"), Ref<Sprite>(tickerView, "_armedFill"),
            Ref<Sprite>(tickerView, "_disabledCap"), Ref<Sprite>(tickerView, "_disabledFill"), frame.sprite };
        for (int i = 0; i < sprites.Length; i++)
        {
            Check(sprites[i].name == "TickerHUD_" + i, "Wrong Ticker art binding.");
            Near(sprites[i].pixelsPerUnit, 32f, "Wrong Ticker PPU.");
        }
        Check(frame.transform.localScale == Vector3.one && cursor.transform.localScale == Vector3.one,
            "Frame/cursor must stay native size.");
        Check(!left.flipX && right.flipX && cursor.sortingOrder > target.sortingOrder && target.sortingOrder > frame.sortingOrder,
            "Ticker cap mirroring/sorting wrong.");
        Near(frame.sprite.rect.width / 32f, 5f, "Frame width changed.");
        Near(frame.sprite.rect.height / 32f, 17f / 32f, "Frame height changed.");
        var ticker = new TickerPhase(5f, 2f, new[] { 0.9f, 0.6f, 0.3f });
        float travel = 149f / 32f;
        Near(cursor.transform.localPosition.x, -travel * 0.5f, "Authored cursor preview must match the initial model.");
        Near(target.transform.localScale.x / 32f, 0.9f * travel / 5f - 2f / 32f,
            "Authored target preview must match the first hit region.");
        tickerView.SetVisible(true);
        void Region()
        {
            tickerView.Render(ticker, 5f);
            Check(target.sprite == sprites[ticker.IsArmed ? 2 : 4] && left.sprite == sprites[ticker.IsArmed ? 1 : 3]
                && right.sprite == left.sprite, "Target palette wrong.");
            float capWidth = left.sprite.rect.width / 32f;
            float width = ticker.TargetWidth * travel / 5f;
            Near(left.transform.localPosition.x - capWidth * 0.5f, -width * 0.5f, "Left hit edge wrong.");
            Near(right.transform.localPosition.x + capWidth * 0.5f, width * 0.5f, "Right hit edge wrong.");
            Near(target.transform.localScale.x * target.sprite.rect.width / 32f, width - 2f * capWidth, "Filler gap/overlap.");
            Near(cursor.transform.localPosition.x, ticker.CursorX * travel / 5f, "Cursor model mapping wrong.");
            Check(left.transform.localScale == Vector3.one && right.transform.localScale == Vector3.one,
                "Target caps must stay native size.");
        }
        Region();
        Near(cursor.transform.localPosition.x, -travel * 0.5f, "Left cursor endpoint wrong.");
        ticker.Advance(2.5f); Region();
        Near(cursor.transform.localPosition.x, travel * 0.5f, "Right cursor endpoint wrong.");
        ticker.Advance(1.25f);
        for (int hit = 0; hit < 2; hit++)
        {
            Check(ticker.Click() == TickerPhase.ClickResult.Hit, "Ticker fixture missed centre."); Region();
            ticker.Advance(0.5f); Region();
            Check(ticker.IsArmed, "Target did not rearm.");
            ticker.Advance(2f);
        }
        Region();

        var bobber = Ref<SpriteRenderer>(drift, "_bobber");
        var water = Ref<SpriteRenderer>(drift, "_water");
        Check(bobber.sprite.name == "Bobber" && water.sprite.name == "Water", "Bobber must use separate body/water layer sprites.");
        Check(water.transform.parent == bobber.transform && water.transform.localPosition == Vector3.zero,
            "Water must share the bobber's authored canvas origin.");
        Check(!water.enabled, "Water overlay must start hidden.");
        var silhouette = Ref<SpriteRenderer>(drift, "_silhouette");
        var line = Ref<FishingLineView>(drift, "_line");
        Check(AssetDatabase.GetAssetPath(drift.BobberSprite) == "Assets/Art/UI/Fishing/Bobber.aseprite", "Wrong bobber sprite.");
        Check(bobber.color == Color.white && bobber.sortingLayerName == "UI", "Bobber must remain untinted above water.");
        Check(silhouette.sortingLayerName == "Background" && silhouette.sortingOrder == short.MaxValue, "Fish must enter water distortion capture.");
        Near(drift.SilhouetteSize.x, 0.5f, "Silhouette length changed.");
        Near(drift.SilhouetteSize.y, 0.2f, "Silhouette width changed.");
        Check(!line.Renderer.enabled, "Authored string must start hidden.");
        drift.SetVisible(true);
        Vector3 position = root.transform.position + new Vector3(3f, 4f, 0f);
        Vector3 start = root.transform.position + Vector3.up * 0.75f;
        drift.RenderBobber(position, 2.5f / 32f, start, onWater: false);
        Check(!water.enabled, "Cast flight must hide the water layer.");
        drift.RenderBobber(position, 2.5f / 32f, start, onWater: true);
        Check(water.enabled, "Landing must show the water layer.");
        Near(water.bounds.min.y, bobber.bounds.min.y, "Water overlay canvas/pivot misaligned.");
        Near(water.bounds.size.x, bobber.bounds.size.x, "Water overlay must scale with bobber.");
        Near(bobber.bounds.center.x, position.x, "Bobber pivot X wrong.");
        Near(bobber.bounds.center.y, position.y, "Bobber pivot Y wrong.");
        Near(bobber.bounds.size.x, 5f / 32f, "Bobber width wrong.");
        Near(bobber.bounds.size.y, 6f / 32f, "Bobber height wrong.");
        Check(line.Renderer.enabled && line.Renderer.sharedMaterial != null, "String missing authored material/visibility.");
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        Vector3 end = (Vector3)typeof(FishingLineView).GetField("_lastEnd", flags).GetValue(line);
        Near(end.x, position.x, "Line attachment X wrong.");
        Near(end.y, bobber.bounds.max.y - 0.5f / 32f, "Line must meet bobber top pixel.");
        foreach (bool horizontal in new[] { false, true })
        {
            drift.RenderFish(true, position, horizontal, 0.5f);
            Near(silhouette.color.a, 0.425f, "Fish fade must use authored opacity.");
            Check(silhouette.transform.position == position, "Fish world position wrong.");
        }
        drift.RenderFish(true, position, true, 1f);
        Near(silhouette.color.a, 0.85f, "Fish alpha did not restore on a new pass.");
        drift.SetFishDirection(false);
        Check(silhouette.flipX, "Reverse pass must flip fish.");
        root.transform.position += new Vector3(1f, 2f, 0f);
        drift.RenderBobber(position, 2.5f / 32f, root.transform.position + Vector3.up * 0.75f);
        Near(bobber.bounds.center.x, position.x, "Moving player dragged world-space bobber.");
        var mirroredArt = root.GetComponentInChildren<PlayerAnimatorController>(true).transform;
        mirroredArt.localScale = new Vector3(-1f, 1f, 1f);
        Near(power.transform.lossyScale.x, 1f, "Player facing mirrored charge view.");
        Near(tickerView.transform.lossyScale.x, 1f, "Player facing mirrored Ticker view.");

        var flying = Ref<SpriteRenderer>(catchView, "_fish");
        catchView.Show(root.GetComponentInChildren<FishType>(true).CaughtObject.NSCarry, position);
        Check(catchView.gameObject.activeSelf && flying.sprite != null, "Reusable catch view failed to show.");
        catchView.Hide();
        Check(!catchView.gameObject.activeSelf && flying.sprite == null, "Catch view did not reset.");
        catchView.Show(drift.BobberSprite, position); // Reusing the same authored object, not spawning another.

        typeof(FishingGame).GetField("_isDrifting", flags).SetValue(game, true);
        typeof(FishingGame).GetField("_driftPhase", flags).SetValue(game, new DriftPhase(0f, 4f, 0.1f, 2f, 0.5f, 0.2f));
        typeof(FishingGame).GetMethod("ProcessClick", flags).Invoke(game, null);
        Check(!power.gameObject.activeSelf && !tickerView.gameObject.activeSelf && !drift.gameObject.activeSelf
            && !catchView.gameObject.activeSelf && !line.Renderer.enabled && !water.enabled, "Cancel must hide all child views and water layer.");
        Check(root.GetComponentsInChildren<Transform>(true).Length == objectCount, "Fishing created/destroyed view objects at runtime.");
    }

    private static void Near(float actual, float expected, string message) => Check(Mathf.Abs(actual - expected) < 0.0001f, message);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
