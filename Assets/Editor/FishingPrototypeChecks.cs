using System;
using System.Reflection;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

public static class FishingPrototypeChecks
{
    [MenuItem("Tools/Fishing/Run Prototype Checks")]
    public static void Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run fishing checks outside Play Mode.");
        VerifyTickerPhase();
        VerifyDriftPhase();
        VerifyCastPhase();
        VerifyAssets();
        VerifyPrototypeView();
        VerifyFishingLine();
        VerifyFishableWater();
        VerifyColliderWater();
        VerifyFishlessCast();
        VerifyCarryPresentation();
        VerifyLob();
        Debug.Log("Fishing prototype checks passed: linear bounce, shrinking targets, leave-region lockout, misses, three-hit catch, heavy fish assets/save identity, one-second 1–8-unit cast power, exact landings/range-clipped Drift, white bottom-up power bar, axis-locked bobber bounds, perpendicular fish passes/hooking, no-snap water clearance, unlit views, hidden carry presentation and lob endpoints. No campaign saves touched.");
    }

    // No Unity objects or native calls: also runnable in a standalone .NET test harness.
    public static void VerifyTickerPhase()
    {
        var game = NewGame();
        Near(game.CursorX, -1.5f, "Cursor must start at left edge.");
        game.Advance(0.25f);
        Near(game.CursorX, -1f, "Cursor must move linearly.");
        game.Advance(0.5f);
        Near(game.CursorX, 0f, "Cursor must cross center.");
        Check(game.Click() == TickerPhase.ClickResult.Hit && game.Hits == 1, "First hit failed.");
        Near(game.TargetWidth, 0.6f, "First hit must shrink target.");
        Check(game.Click() == TickerPhase.ClickResult.Ignored, "Repeated clicks won without leaving.");
        game.Advance(0.1f);
        Check(!game.IsArmed && game.Click() == TickerPhase.ClickResult.Ignored, "Cursor rearmed inside hit region.");
        game.Advance(0.15f);
        Check(game.IsArmed, "Cursor did not rearm after leaving.");
        game.Advance(0.5f);
        Near(game.CursorX, 1.5f, "Cursor did not reach right edge.");
        game.Advance(0.75f);
        Near(game.CursorX, 0f, "Cursor did not bounce back at equal speed.");
        Check(game.Click() == TickerPhase.ClickResult.Hit && game.Hits == 2, "Second hit failed.");
        Near(game.TargetWidth, 0.3f, "Second hit must shrink target.");
        game.Advance(1.5f);
        Near(game.CursorX, 0f, "Cursor must bounce off left edge.");
        Check(game.Click() == TickerPhase.ClickResult.Caught && game.Hits == 3 && game.IsFinished, "Third hit must catch.");
        game.Advance(2f);
        Near(game.CursorX, 0f, "Completed game kept moving.");
        Check(game.Click() == TickerPhase.ClickResult.Ignored && game.Hits == 3, "Catch repeated.");

        game = NewGame();
        Check(game.Click() == TickerPhase.ClickResult.Missed && game.IsFinished, "Outside click must end game.");
        Check(game.Click() == TickerPhase.ClickResult.Ignored, "Missed game accepted another click.");
        game = NewGame();
        game.Advance(0.95f); // x=0.4: in first target, outside the shrunken target.
        Check(game.Click() == TickerPhase.ClickResult.Hit && !game.IsArmed, "Edge hit failed.");
        Check(game.Click() == TickerPhase.ClickResult.Missed, "Lockout swallowed an outside miss.");

        game = NewGame();
        game.Advance(0.75f);
        game.Click();
        game.Advance(3f); // A whole round trip still leaves the region, even within one frame.
        Check(game.IsArmed && game.Click() == TickerPhase.ClickResult.Hit, "Large delta lost leave-region crossing.");
        var single = NewGame(30f);
        var split = NewGame(30f);
        single.Advance(12f);
        for (int i = 0; i < 1200; i++) split.Advance(0.01f);
        Near(single.CursorX, split.CursorX, "Bounce depends on frame partition.");
        game = NewGame();
        game.Advance(0f); game.Advance(-1f); game.Advance(float.NaN); game.Advance(float.PositiveInfinity);
        Near(game.CursorX, -1.5f, "Invalid/paused time moved cursor.");
        var boundary = new TickerPhase(4f, 1f, new[] { 1f, 0.5f, 0.25f });
        boundary.Advance(1.5f);
        Check(boundary.Click() == TickerPhase.ClickResult.Hit, "Target boundary should count as inside.");
        Invalid(() => new TickerPhase(0f, 2f, new[] { 0.5f }));
        Invalid(() => new TickerPhase(3f, float.NaN, new[] { 0.5f }));
        Invalid(() => new TickerPhase(3f, 2f, new[] { 0.5f, 0.6f }));
        Invalid(() => new TickerPhase(3f, 2f, new[] { 3f }));
        Invalid(() => new TickerPhase(3f, 2f, Array.Empty<float>()));
        Invalid(() => new TickerPhase(3f, 2f, new[] { 0.5f }, 0f));
        Invalid(() => new TickerPhase(3f, 2f, new[] { 0.5f }, float.PositiveInfinity));
        Invalid(() => new TickerPhase(3f, 2f, new[] { 0.5f }, float.NaN));

        game = NewGame();
        Near(game.RemainingFraction, 1f, "Timer must start full.");
        game.Advance(0.75f);
        game.Click();
        Near(game.RemainingFraction, 0.925f, "Hits must not refill the timer.");
        game.Advance(4.25f);
        Near(game.RemainingFraction, 0.5f, "Timer must drain linearly.");
        game.Advance(5f);
        Check(game.HasTimedOut && game.IsFinished && game.RemainingFraction == 0f, "Ten seconds must fail the round.");
        Check(game.Click() == TickerPhase.ClickResult.Ignored, "An already expired ticker must reject UseItem.");
        game.Advance(100f);
        Near(game.RemainingFraction, 0f, "Expired timer must remain empty.");
        game = NewGame();
        game.Advance(100f);
        Check(game.HasTimedOut && game.RemainingFraction == 0f, "Large delta must clamp the timer.");
        game = NewGame();
        game.Advance(0f); game.Advance(-1f); game.Advance(float.NaN); game.Advance(float.PositiveInfinity);
        Near(game.RemainingFraction, 1f, "Invalid/paused deltas must not drain timer.");

        // Runtime resolves UseItem against the displayed model BEFORE advancing the next frame.
        game = NewGame();
        game.Advance(0.95f); // Displayed x=0.4, inside the first target.
        Check(game.Click() == TickerPhase.ClickResult.Hit, "Displayed in-target press was lost.");
        game.Advance(0.2f); // A hitch now moves x to 0.8, outside even the old target.
        Near(game.CursorX, 0.8f, "Post-input ticker advance changed speed.");
        Check(game.Hits == 1 && !game.IsFinished, "Post-input motion invalidated an accepted hit.");
    }

    // Pure bobber/pass rules: same model drives the runtime Drift phase.
    public static void VerifyDriftPhase()
    {
        var search = new DriftPhase(0f, 4f, 0.1f, 2f, 0.7f, 0.3f);
        Near(search.Bobber, 2f, "Bobber must land at water midpoint.");
        Check(!search.CanHook(), "Empty water must not hook a fish.");
        search.Advance(-1f, 10f);
        Near(search.Bobber, 0.1f, "Bobber left bound failed.");
        search.Advance(1f, 10f);
        Near(search.Bobber, 3.9f, "Bobber right bound failed.");
        search.Advance(-1f, 0.95f);
        Near(search.Bobber, 2f, "Bobber velocity is not linear.");
        Check(search.TrySpawnFish(2f, -2f, 2f, 1f), "Fish should cross from one side to the other.");
        Check(!search.CanHook() && !search.TrySpawnFish(2f, -2f, 2f, 1f), "Far fish hooked or multiple fish spawned.");
        search.Advance(0f, 2f);
        Near(search.FishAcross, 0f, "Fish should reach control line.");
        Near(search.FishAlong, 2f, "Fish moved parallel instead of perpendicular.");
        Check(search.CanHook(), "Overlapping fish did not hook.");
        search.Advance(1f, 0.5f);
        Check(!search.CanHook(), "Misaligned bobber hooked fish.");
        search.Advance(0f, 2f);
        Check(!search.HasFish && !search.CanHook(), "Escaped fish remains hookable.");
        Check(!search.TrySpawnFish(2f, 1f, 2f, 1f), "Fish path must cross the control line.");
        Check(search.TrySpawnFish(search.Bobber, 2f, -2f, 1f), "Reverse fish pass failed.");
        search.Advance(0f, 2f);
        Check(search.CanHook(), "Reverse crossing did not hook.");
        float before = search.Bobber;
        search.Advance(1f, 0f);
        search.Advance(1f, float.NaN);
        Near(search.Bobber, before, "Invalid/paused time moved bobber.");
        Invalid(() => new DriftPhase(0f, 0.1f, 0.1f, 2f, 0.7f, 0.3f));
        Invalid(() => new DriftPhase(0f, 4f, 0.1f, 0f, 0.7f, 0.3f));

        var accelerated = new DriftPhase(-10f, 10f, 0.1f, 1.25f, 0.5f, 0.2f, bobberAcceleration: 5f);
        accelerated.Advance(1f, 0.125f);
        Near(accelerated.BobberVelocity, 0.625f, "Bobber must accelerate toward top speed.");
        Near(accelerated.Bobber, 0.0390625f, "Bobber acceleration distance incorrect.");
        accelerated.Advance(1f, 0.125f);
        Near(accelerated.BobberVelocity, 1.25f, "Bobber must reach top speed in 0.25 seconds.");
        accelerated.Advance(0f, 0.25f);
        Near(accelerated.BobberVelocity, 0f, "Bobber must brake on release.");
        Near(accelerated.Bobber, 0.3125f, "Bobber braking distance incorrect.");
        var singleRamp = new DriftPhase(-10f, 10f, 0.1f, 1.25f, 0.5f, 0.2f, bobberAcceleration: 5f);
        var splitRamp = new DriftPhase(-10f, 10f, 0.1f, 1.25f, 0.5f, 0.2f, bobberAcceleration: 5f);
        singleRamp.Advance(1f, 1f);
        for (int i = 0; i < 100; i++) splitRamp.Advance(1f, 0.01f);
        Near(singleRamp.Bobber, splitRamp.Bobber, "Acceleration depends on frame partition.");
        singleRamp.Advance(-1f, 0.5f);
        Near(singleRamp.BobberVelocity, -1.25f, "Bobber must accelerate through a reversal.");
        singleRamp.Advance(-1f, 100f);
        Near(singleRamp.Bobber, singleRamp.Minimum, "Accelerated bobber crossed its bank.");
        Near(singleRamp.BobberVelocity, 0f, "Bank must clear outward velocity.");
        Invalid(() => new DriftPhase(0f, 4f, 0.1f, 1.25f, 0.5f, 0.2f, bobberAcceleration: -1f));

        foreach (float direction in new[] { -1f, 1f })
        {
            var fade = new DriftPhase(0f, 4f, 0.1f, 2f, 0.7f, 0.3f);
            Near(fade.GetFishOpacity(0.5f), 0f, "Absent fish must be transparent.");
            Check(fade.TrySpawnFish(2f, -direction, direction, 1f), "Fade pass failed.");
            Near(fade.GetFishOpacity(0.5f), 0f, "Fish must spawn transparent.");
            fade.Advance(0f, 0.25f);
            Near(fade.GetFishOpacity(0.5f), 0.5f, "Fish must fade in smoothly in either direction.");
            fade.Advance(0f, 0.75f);
            Near(fade.GetFishOpacity(0.5f), 1f, "Mid-pass fish must reach full opacity.");
            fade.Advance(0f, 0.75f);
            Near(fade.GetFishOpacity(0.5f), 0.5f, "Fish must fade out before reaching the bank.");
            fade.Advance(0f, 0.25f);
            Near(fade.GetFishOpacity(0.5f), 0f, "Fish must be transparent at the exit.");
            fade.Advance(0f, 1f);
            Near(fade.GetFishOpacity(0.5f), 0f, "Escaped fish must remain transparent.");
        }
    }

    public static void VerifyCastPhase()
    {
        var cast = new CastPhase();
        Near(cast.Distance, 1f, "A tap must cast one world unit.");
        cast.SetHeldTime(0.5f);
        Near(cast.Power, 0.5f, "Half-second charge must be half full.");
        Near(cast.Distance, 4.5f, "Half power must cast 4.5 world units.");
        cast.SetHeldTime(1f);
        Near(cast.Distance, 8f, "One-second charge must cast eight world units.");
        cast.SetHeldTime(10f);
        Near(cast.Power, 1f, "Holding past full power must saturate, not loop.");
        Near(cast.Distance, 8f, "Holding longer must not exceed maximum range.");
        cast.SetHeldTime(float.NaN);
        Near(cast.Distance, 8f, "Invalid charge time changed cast distance.");
        cast.SetHeldTime(-1f);
        Near(cast.Distance, 1f, "Negative charge time must remain minimum power.");
        Check(cast.TryLimitSpan(12f, 20f, 13f, 40f, out float lo, out float hi), "Exact maximum landing rejected.");
        Near(lo, 13f, "Range clipping extended through the near water bank.");
        Near(hi, 20f, "Drift extended beyond eight units from the original player position.");
        Check(cast.TryLimitSpan(12f, 4f, -40f, 11f, out lo, out hi), "Negative-axis maximum landing rejected.");
        Near(lo, 4f, "Negative-axis drift exceeded maximum range.");
        Near(hi, 11f, "Negative-axis water bank was ignored.");
        Check(!cast.TryLimitSpan(0f, 8.01f, 1f, 20f, out _, out _), "Out-of-range landing was snapped into range.");
        Check(!cast.TryLimitSpan(0f, 3f, 4f, 7f, out _, out _), "Dry landing was snapped into water.");
        var drift = new DriftPhase(2f, 8f, 0.1f, 2f, 0.7f, 0.3f, 0f, 7.25f);
        Near(drift.Bobber, 7.25f, "Drift replaced the actual landing with the water midpoint.");
        drift.Advance(1f, 100f);
        Near(drift.Bobber, 8f, "Bobber crossed the range-clipped maximum.");
        drift.Advance(-1f, 100f);
        Near(drift.Bobber, 2f, "Bobber crossed its near water bank.");
    }

    private static void VerifyAssets()
    {
        var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Core/Player/Player.prefab");
        var fishing = player.GetComponentInChildren<FishingGame>(true);
        Check(fishing != null, "Player prefab has no fishing game.");
        var settings = new SerializedObject(fishing);
        var material = fishing.GetComponentInChildren<FishingDriftView>(true)
            .GetComponentInChildren<SpriteRenderer>(true).sharedMaterial;
        Check(material != null && material.shader != null
            && material.shader.name == "Universal Render Pipeline/2D/Sprite-Unlit-Default",
            "Fishing HUD must explicitly use the URP unlit sprite material.");
        Check(settings.FindProperty("_bobberSpeed").floatValue > 0f
            && settings.FindProperty("_fishSwimSpeed").floatValue > 0f, "Bobber/fish speeds must be positive.");
        Near(settings.FindProperty("_castChargeDuration").floatValue, 1f, "Wrong cast charge duration.");
        Near(settings.FindProperty("_minimumCastDistance").floatValue, 1f, "Wrong minimum cast range.");
        Near(settings.FindProperty("_maximumCastDistance").floatValue, 8f, "Wrong maximum cast range.");
        Near(settings.FindProperty("_barLength").floatValue, 5f, "Wrong bar length.");
        Near(fishing.GetComponentInChildren<FishingTickerView>(true).transform.localPosition.y,
            2.5f, "Wrong bar vertical offset.");
        var widths = settings.FindProperty("_targetWidths");
        Check(widths.arraySize == 3, "Expected three targets.");
        var configured = new float[widths.arraySize];
        for (int i = 0; i < configured.Length; i++) configured[i] = widths.GetArrayElementAtIndex(i).floatValue;
        _ = new TickerPhase(settings.FindProperty("_barLength").floatValue,
            settings.FindProperty("_cursorSpeed").floatValue, configured);
        var fishes = player.GetComponentsInChildren<FishType>(true);
        Check(fishes.Length == 2, "Expected both existing fish species.");
        foreach (var fish in fishes)
        {
            Check(fish.IsCatchableIn("Sawmill"), "Fish is not enabled at Sawmill: " + fish.name);
            Check(fish.HasValidHeavyCatch(), "Invalid heavy fish mapping: " + fish.name);
            var item = fish.CreateCatch(new Vector3(2f, 3f, 0f));
            var second = fish.CreateCatch(Vector3.zero);
            Check(item.Record.PersistentID != second.Record.PersistentID, "Catches share identity.");
            var data = JsonConvert.DeserializeObject<StoredWeightyObjectSaveData>(
                JsonConvert.SerializeObject(StoredWeightyObjectSaveData.Capture(item)));
            var restored = data.Restore();
            Check(restored.Type == item.Type && restored.Record.PrefabId == item.Record.PrefabId
                && restored.Record.PersistentID == item.Record.PersistentID
                && restored.Record.Position == item.Record.Position, "Fish carry save lost identity/type/position.");
        }
    }

    private static void VerifyPrototypeView() => FishingViewChecks.Run();

    public static void VerifyFishingLine()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/FishingLine.mat");
        Check(material != null && material.shader != null && material.shader.name == "Fishblitz/Fishing Line Unlit",
            "Fishing string must bind its mesh-compatible unlit material.");
        Check(!ShaderUtil.ShaderHasError(material.shader), "Fishing string shader has compile errors.");
        Color32 color = material.GetColor("_BaseColor");
        Check(color.r == 164 && color.g == 164 && color.b == 164 && color.a == 255,
            "Fishing string color must be #A4A4A4.");
        var root = new GameObject("Fishing string fixture") { hideFlags = HideFlags.HideAndDontSave };
        var line = root.AddComponent<FishingLineView>();
        line.Renderer.sharedMaterial = material;
        line.Renderer.sortingLayerName = "UI";
        line.Renderer.sortingOrder = 5;
        line.SetVisible(false);
        try
        {
            var pixels = new List<Vector2Int>();
            var seen = new HashSet<Vector2Int>();
            Vector2 start = new Vector2(-2.1f, 3.2f);
            Vector2 CellCentre(Vector2Int pixel) => ((Vector2)pixel + Vector2.one * 0.5f) / 32f;
            Vector2Int Cell(Vector2 point) => new Vector2Int(Mathf.FloorToInt(point.x * 32f), Mathf.FloorToInt(point.y * 32f));
            foreach (var end in new[] { start, start + Vector2.right * 8f, start + Vector2.left * 8f,
                start + Vector2.up * 8f, start + Vector2.down * 8f, start + new Vector2(5f, -2f) })
            {
                FishingLineView.Rasterize(start, end, 0.25f, pixels, seen);
                Check(pixels.Count == seen.Count && seen.Contains(Cell(start)) && seen.Contains(Cell(end)),
                    "Fishing string has duplicate pixels or missing endpoint cells.");
                var reachable = new HashSet<Vector2Int> { pixels[0] };
                var queue = new Queue<Vector2Int>();
                queue.Enqueue(pixels[0]);
                while (queue.Count > 0)
                {
                    var pixel = queue.Dequeue();
                    for (int x = -1; x <= 1; x++)
                        for (int y = -1; y <= 1; y++)
                        {
                            var next = pixel + new Vector2Int(x, y);
                            if (seen.Contains(next) && reachable.Add(next)) queue.Enqueue(next);
                        }
                }
                Check(reachable.Count == pixels.Count, "Rasterized fishing string has gaps.");
                Check(Vector2.Distance(CellCentre(Cell(end)), end) <= Mathf.Sqrt(2f) / 64f + 0.0001f,
                    "Endpoint quantization exceeded half a pixel per axis.");
                line.Refresh(start, end, 0.25f);
                Mesh mesh = line.Renderer.GetComponent<MeshFilter>().sharedMesh;
                Check(mesh.vertexCount == pixels.Count * 4 && mesh.triangles.Length == pixels.Count * 6,
                    "Fishing string mesh must contain exactly one quad per unique pixel.");
                var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i += 4)
                {
                    Near(vertices[i + 2].x - vertices[i].x, 1f / 32f, "Fishing string pixel width changed.");
                    Near(vertices[i + 2].y - vertices[i].y, 1f / 32f, "Fishing string pixel height changed.");
                    Near(vertices[i].x * 32f, Mathf.Round(vertices[i].x * 32f), "String pixels are not world-grid aligned.");
                    Near(vertices[i].y * 32f, Mathf.Round(vertices[i].y * 32f), "String pixels are not world-grid aligned.");
                }
            }
            // Pixel size/alignment must survive a changed parent transform, including stationary endpoints.
            Vector2 stationaryEnd = start + new Vector2(5f, -2f);
            root.transform.position = new Vector3(4f, -3f, 0f);
            root.transform.localScale = new Vector3(1.5f, 0.75f, 1f);
            root.transform.rotation = Quaternion.Euler(0f, 0f, 17f);
            line.Refresh(start, stationaryEnd, 0.25f);
            var transformed = line.Renderer.GetComponent<MeshFilter>().sharedMesh.vertices;
            for (int i = 0; i < transformed.Length; i += 4)
            {
                Vector3 a = line.Renderer.transform.TransformPoint(transformed[i]);
                Vector3 b = line.Renderer.transform.TransformPoint(transformed[i + 2]);
                Near(b.x - a.x, 1f / 32f, "Parent scaling stretched the string pixels.");
                Near(b.y - a.y, 1f / 32f, "Parent scaling stretched the string pixels.");
                Near(a.x * 32f, Mathf.Round(a.x * 32f), "Parent movement broke world-grid alignment.");
                Near(a.y * 32f, Mathf.Round(a.y * 32f), "Parent movement broke world-grid alignment.");
            }
            // Subpixel rope motion that leaves the same cells must not upload the mesh again.
            var points = new[] { new Vector3(0.005f, 0.005f), new Vector3(0.505f, 0.505f) };
            line.Refresh(points);
            var meshPixels = typeof(FishingLineView).GetField("_meshPixels", BindingFlags.Instance | BindingFlags.NonPublic);
            object uploaded = meshPixels.GetValue(line);
            points[0] += Vector3.one * 0.001f;
            points[1] += Vector3.one * 0.001f;
            // Keep the world plane unchanged; changing Z must still invalidate the mesh.
            points[0].z = points[1].z = 0f;
            line.Refresh(points);
            Check(ReferenceEquals(uploaded, meshPixels.GetValue(line)), "Unchanged pixel geometry was uploaded again.");
            points[0].z = points[1].z = 1f;
            line.Refresh(points);
            Check(!ReferenceEquals(uploaded, meshPixels.GetValue(line)), "Changed world plane failed to refresh the mesh.");
            Vector2 middle = FishingLineView.EvaluateCurve(Vector2.zero, new Vector2(8f, 2f), 0.5f, 0.25f);
            Near(middle.x, 4f, "Sag displaced the string horizontally.");
            Near(middle.y, 0.75f, "Fishing string must sag downward without moving its endpoints.");
            Check(line.Renderer.sharedMaterial == material && line.Renderer.sortingOrder < 7,
                "Fishing string must sort behind the bobber and reuse the authored material.");
            line.SetVisible(true);
            Check(line.Renderer.enabled, "Fishing string visibility did not enable.");
            line.SetVisible(false);
            Check(!line.Renderer.enabled, "Fishing string visibility did not disable.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void VerifyFishableWater()
    {
        int layer = LayerMask.NameToLayer(Rod.FishableWaterLayer);
        Check(layer >= 0 && layer == LayerMask.NameToLayer("Water"), "All Water must be eligible for fishing.");
        var root = new GameObject("Fishing tilemap fixture") { hideFlags = HideFlags.HideAndDontSave };
        var tile = ScriptableObject.CreateInstance<Tile>();
        try
        {
            var grid = root.AddComponent<Grid>();
            grid.cellSize = new Vector3(2f, 0.5f, 1f);
            root.transform.position = new Vector3(12f, -7f, 0f);
            root.transform.localScale = new Vector3(1.5f, 2f, 1f);
            var mapObject = new GameObject("Water (untagged)");
            mapObject.transform.SetParent(root.transform, false);
            mapObject.layer = layer;
            var map = mapObject.AddComponent<Tilemap>();
            tile.colliderType = Tile.ColliderType.Grid;
            var collider = mapObject.AddComponent<TilemapCollider2D>();
            var cell = new Vector3Int(2, 3, 0);
            map.SetTile(cell, tile);
            Vector3 water = map.GetCellCenterWorld(cell);
            Check(PlayerCursor.HasTileOnLayer(map, water, Rod.FishableWaterLayer), "Painted fishable water was not detected by layer/world position.");
            Check(!PlayerCursor.HasTileOnLayer(map, map.GetCellCenterWorld(cell + Vector3Int.right), Rod.FishableWaterLayer), "Empty fishable-layer cell counted as water.");
            mapObject.layer = LayerMask.NameToLayer("GroundBlocker");
            Check(!PlayerCursor.HasTileOnLayer(map, water, Rod.FishableWaterLayer), "Non-water layer accepted as fishable.");
            mapObject.layer = layer;
            map.SetTile(cell + Vector3Int.right, tile);
            map.SetTile(cell + Vector3Int.right * 3, tile); // Disconnected water beyond a land gap.
            var area = new FishingWaterArea(new[] { map });
            Check(area.TryGetSpan(water, true, out float minimum, out float maximum), "Water span missing.");
            Near(minimum, map.CellToWorld(cell).x, "World-space left bank incorrect.");
            Near(maximum, map.CellToWorld(cell + Vector3Int.right * 2).x, "Water scan jumped a land gap.");
            Check(area.TryGetSpan(water, false, out minimum, out maximum), "Perpendicular fish path missing.");
            Near(minimum, map.CellToWorld(cell).y, "World-space lower bank incorrect.");
            Near(maximum, map.CellToWorld(cell + Vector3Int.up).y, "World-space upper bank incorrect.");
            Check(!area.TryGetSpan(map.GetCellCenterWorld(cell + Vector3Int.up), true, out _, out _), "Dry control plane accepted.");
            collider.enabled = false;
            Check(!new FishingWaterArea(new[] { map }).TryGetSpan(water, true, out _, out _), "Disabled collider fell back to full painted cells.");
            mapObject.SetActive(false);
            Check(!PlayerCursor.HasTileOnLayer(map, water, Rod.FishableWaterLayer), "Inactive water accepted.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(tile);
        }
    }

    private static void VerifyColliderWater()
    {
        var root = new GameObject("Fishing partial-water fixture") { hideFlags = HideFlags.HideAndDontSave };
        var tile = ScriptableObject.CreateInstance<Tile>();
        var texture = new Texture2D(32, 32);
        var sprite = Sprite.Create(texture, new Rect(0, 0, 32, 32), Vector2.one * 0.5f, 32f);
        try
        {
            root.AddComponent<Grid>();
            root.transform.position = new Vector3(9f, -4f, 0f);
            root.transform.localScale = Vector3.one * 2f;
            var child = new GameObject("Partial water") { layer = LayerMask.NameToLayer(Rod.FishableWaterLayer) };
            child.transform.SetParent(root.transform, false);
            var map = child.AddComponent<Tilemap>();
            child.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Static;
            var collider = child.AddComponent<PolygonCollider2D>();
            collider.offset = Vector2.one * 0.5f;
            tile.sprite = sprite;
            // Fixture geometry covers only the left half of a painted cell.
            collider.points = new[] { new Vector2(-0.5f, -0.5f),
                new Vector2(0f, -0.5f), new Vector2(0f, 0.5f), new Vector2(-0.5f, 0.5f) };
            map.SetTile(Vector3Int.zero, tile);
            var centre = (Vector2)map.GetCellCenterWorld(Vector3Int.zero);
            var seed = centre + Vector2.left * 0.5f;
            var area = new FishingWaterArea(new Collider2D[] { collider });
            Check(area.TryGetSpan(seed, true, out float lo, out float hi), "Partial-tile collider span missing.");
            Near(lo, centre.x - 1f, "Partial water left bank incorrect.");
            Near(hi, centre.x, "Collider ignored: span includes the dry half of a painted tile.");
            Check(!area.TryGetSpan(centre + Vector2.right * 0.5f, true, out _, out _), "Dry sprite region counted as water.");
            Check(FishingWaterArea.TryGetPixelSize(map, seed, out float pixel), "Water pixel scale missing.");
            Near(pixel, 2f / 32f, "Pixel clearance ignores world scale.");
            Check(area.TryGetSpan(seed, true, out lo, out hi, 5f * pixel), "Five-pixel clearance rejected valid water.");
            Near(lo, centre.x - 1f + 5f * pixel, "Left clearance incorrect.");
            Near(hi, centre.x - 5f * pixel, "Right clearance incorrect.");
            Check(!area.TryGetSpan(seed, true, out _, out _, 0.51f), "Too-narrow water accepted.");
            Check(!area.TryGetSpan(centre - Vector2.right * 0.1f, true, out _, out _,
                5f * pixel, requireSeedInside: true), "Unsafe cast landing was snapped away from the bank.");
            Check(area.TryGetSpan(seed, true, out _, out _, 5f * pixel, requireSeedInside: true),
                "Safe exact landing was rejected.");

            // A diamond catches the endpoint-only inset bug: nearby sloping banks need clearance too.
            collider.points = new[] { new Vector2(0f, -0.5f),
                new Vector2(0.5f, 0f), new Vector2(0f, 0.5f), new Vector2(-0.5f, 0f) };
            area = new FishingWaterArea(new Collider2D[] { collider });
            Check(area.TryGetSpan(centre, true, out lo, out hi, 0.2f), "Sloping-bank span missing.");
            Near(lo, centre.x - 0.6f, "Sloping left bank only received endpoint clearance.");
            Near(hi, centre.x + 0.6f, "Sloping right bank only received endpoint clearance.");
            Check(area.TryGetSpan(centre, false, out lo, out hi, 0.2f), "Vertical sloping-bank span missing.");
            Near(lo, centre.y - 0.6f, "Vertical lower clearance incorrect.");
            Near(hi, centre.y + 0.6f, "Vertical upper clearance incorrect.");
            // A 0.7 × 0.3 silhouette needs length AND width clearance on sloping banks.
            foreach (bool horizontal in new[] { true, false })
            {
                Check(area.TryGetSpan(centre, horizontal, out float fishLo, out float fishHi,
                    0.35f, requireSeedInside: true, transverseClearance: 0.15f), "Fish footprint span missing.");
                float axis = horizontal ? centre.x : centre.y;
                Near(fishLo, axis - 0.5f, "Fish tail crosses a sloping bank.");
                Near(fishHi, axis + 0.5f, "Fish head crosses a sloping bank.");
                Vector2 unsafeCrossing = centre + (horizontal ? Vector2.up : Vector2.right) * 0.8f;
                Check(!area.TryGetSpan(unsafeCrossing, horizontal, out _, out _,
                    0.35f, requireSeedInside: true, transverseClearance: 0.15f),
                    "A wet centreline accepted a silhouette overlapping dry tiles.");
            }
            // Reused scratch buffers must not contaminate subsequent successful/failed queries.
            for (int i = 0; i < 100; i++)
            {
                Check(area.TryGetSpan(centre, i % 2 == 0, out float repeatedLo, out float repeatedHi, 0.2f),
                    "Repeated water query lost its span.");
                float axis = i % 2 == 0 ? centre.x : centre.y;
                Near(repeatedLo, axis - 0.6f, "Water scratch storage leaked a prior lower bound.");
                Near(repeatedHi, axis + 0.6f, "Water scratch storage leaked a prior upper bound.");
                Check(!area.TryGetSpan(centre + Vector2.one * 100f, true, out _, out _, 0.2f),
                    "Failed water query retained a previous span.");
            }
            var drift = new DriftPhase(lo, hi, 2.5f * pixel, 2f, 0.7f, 0.3f, 0f);
            Near(drift.Minimum, lo, "Collider clearance applied twice.");
            Near(drift.Maximum, hi, "Collider clearance applied twice.");

            // A dry notch above the control line must split the clearance-safe span.
            collider.points = new[] { new Vector2(-1.5f, -1f), new Vector2(1.5f, -1f),
                new Vector2(1.5f, 1f), new Vector2(0.25f, 1f), new Vector2(0.25f, 0.1f),
                new Vector2(-0.25f, 0.1f), new Vector2(-0.25f, 1f), new Vector2(-1.5f, 1f) };
            area = new FishingWaterArea(new Collider2D[] { collider });
            Check(area.TryGetSpan(centre + Vector2.left, true, out lo, out hi, 0.4f), "Notched bank rejected viable water.");
            Near(lo, centre.x - 2.6f, "Notch left bank clearance incorrect.");
            Near(hi, centre.x - 0.9f, "Clearance bridged a nearby dry notch.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(tile);
            UnityEngine.Object.DestroyImmediate(sprite);
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    private static void VerifyFishlessCast()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var player = PrefabUtility.LoadPrefabContents("Assets/Core/Player/Player.prefab");
        var grid = new GameObject("Fishless water fixture") { hideFlags = HideFlags.HideAndDontSave };
        var tile = ScriptableObject.CreateInstance<Tile>();
        var texture = new Texture2D(32, 32);
        var sprite = Sprite.Create(texture, new Rect(0, 0, 32, 32), Vector2.one * 0.5f, 32f);
        try
        {
            grid.AddComponent<Grid>();
            var water = new GameObject("Water") { layer = LayerMask.NameToLayer(Rod.FishableWaterLayer) };
            water.transform.SetParent(grid.transform, false);
            var map = water.AddComponent<Tilemap>();
            water.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Static;
            var collider = water.AddComponent<TilemapCollider2D>();
            tile.sprite = sprite;
            tile.colliderType = Tile.ColliderType.Grid;
            for (int x = 0; x < 6; x++) map.SetTile(new Vector3Int(x, 0), tile);
            collider.ProcessTilemapChanges();
            Physics2D.SyncTransforms();

            var game = player.GetComponentInChildren<FishingGame>(true);
            var energy = player.GetComponent<PlayerEnergyManager>();
            var state = player.GetComponent<PlayerState>();
            void Set(string field, object value) => typeof(FishingGame).GetField(field, flags).SetValue(game, value);
            object Get(string field) => typeof(FishingGame).GetField(field, flags).GetValue(game);
            void Call(string method) => typeof(FishingGame).GetMethod(method, flags).Invoke(game, null);
            var rod = AssetDatabase.LoadAssetAtPath<Rod>("Assets/Resources/Items/Rod.asset");
            var energySettings = new SerializedObject(energy);
            energySettings.FindProperty("_infiniteEnergy").boolValue = false;
            energySettings.ApplyModifiedPropertiesWithoutUndo();
            energy.CurrentEnergy.Value = 10;
            Set("_carry", player.GetComponent<PlayerCarry>());
            Set("_state", state);
            Set("_energy", energy);
            Set("_castRod", rod);
            Set("_castPhase", new CastPhase());
            Set("_castOrigin", new Vector3(0f, 0.5f));
            Set("_castLanding", new Vector3(2.5f, 0.5f));
            Set("_horizontal", true);
            Set("_controlPlane", 0.5f);
            Set("_isCasting", true);
            ((List<FishType>)Get("_fishTypes")).Clear();
            state.TransitionTo(PlayerStates.Catching);
            ((FishingDriftView)Get("_driftView")).SetVisible(true);
            Call("CompleteCast");
            var drift = (DriftPhase)Get("_driftPhase");
            Check((bool)Get("_isDrifting") && drift != null, "No-species cast rejected valid water.");
            Near(drift.Bobber, 2.5f, "Fishless cast moved its landing.");
            Check(energy.CurrentEnergy.Value == 10 - rod.EnergyCost, "Fishless cast must pay normal landing energy.");
            for (int i = 0; i < 30; i++) Call("SpawnFishPass");
            Check(!drift.HasFish, "Fishless water spawned a silhouette.");
            Call("ProcessClick");
            Check(!(bool)Get("_isDrifting") && state.Current.Value == PlayerStates.Idle,
                "Off-fish click failed to end a fishless cast.");
            int remainingEnergy = energy.CurrentEnergy.Value;
            Set("_castRod", rod);
            Set("_castPhase", new CastPhase());
            Set("_castLanding", new Vector3(2.5f, 4.5f));
            Set("_isCasting", true);
            state.TransitionTo(PlayerStates.Catching);
            Call("CompleteCast");
            Check(!(bool)Get("_isDrifting") && state.Current.Value == PlayerStates.Idle
                && energy.CurrentEnergy.Value == remainingEnergy, "Fishless cast bypassed dry-landing validation.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(player);
            UnityEngine.Object.DestroyImmediate(grid);
            UnityEngine.Object.DestroyImmediate(tile);
            UnityEngine.Object.DestroyImmediate(sprite);
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    private static void VerifyCarryPresentation()
    {
        var root = new GameObject("Fishing carry fixture") { hideFlags = HideFlags.HideAndDontSave };
        root.SetActive(false); // No player lifecycle/dependencies in this isolated presentation fixture.
        var type = ScriptableObject.CreateInstance<WeightyObjectType>();
        try
        {
            type.Weight = 1;
            for (int i = 0; i < 3; i++)
            {
                var slot = new GameObject("Slot " + i);
                slot.transform.SetParent(root.transform, false);
                slot.AddComponent<SpriteRenderer>();
            }
            var view = root.AddComponent<CarriedObjectsAnimatorController>();
            var stack = new WeightyObjectStack { Capacity = 2 };
            typeof(CarriedObjectsAnimatorController).GetField("_playerCarriedObjects", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(view, stack);
            var item = new StoredWeightyObject(type, new SceneObjectRecord { PersistentID = "fish", PrefabId = "Kokanee" });
            stack.Push(item);
            view.SetItemInFlight("fish", true);
            Check(view.TryGetItemRenderer(item, out var renderer) && !renderer.enabled, "Fish rendered twice in flight.");
            Check(stack.StoredCount == 1 && stack.CurrentWeight == 1, "Presentation changed ownership.");
            view.SetItemInFlight("fish", false);
            Check(renderer.enabled, "Landing/cancel did not restore carried sprite.");
            stack.Pop();
            Check(!view.TryGetItemRenderer(item, out _), "Removed fish still has a hand target.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(type);
        }
    }

    private static void VerifyLob()
    {
        var water = new Vector3(3f, 2f, 0f);
        var hand = new Vector3(1f, 3f, 0f);
        Check(FishingGame.EvaluateLob(water, hand, 0f, 1.5f) == water, "Lob does not start at water.");
        Check(FishingGame.EvaluateLob(water, hand, 1f, 1.5f) == hand, "Lob does not end at hand.");
        Check(FishingGame.EvaluateLob(water, hand, 0.5f, 1.5f) == (water + hand) * 0.5f + Vector3.up * 1.5f,
            "Lob midpoint is not above the straight-line path.");

        var origin = new Vector3(12f, 17f, -1f);
        const float step = 0.0001f;
        foreach (float mirror in new[] { -1f, 1f })
        foreach (var direction in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down })
        for (int charge = 0; charge <= 20; charge++)
        {
            float power = charge / 20f;
            var release = origin + new Vector3(0.765625f * mirror, 3.109375f);
            var velocity = new Vector3(32f * mirror, 18f) / (32f * 0.085f);
            var landing = origin + direction * Mathf.Lerp(1f, 8f, power);
            var flight = new CastFlight(origin, release, landing, velocity, power);
            Check(flight.Evaluate(0f) == release && flight.Evaluate(-1f) == release,
                "Cast must start at the hand-animated release point.");
            Check(flight.Evaluate(flight.Duration) == landing && flight.Evaluate(flight.Duration + 1f) == landing,
                "Cast must land at the exact charged range.");
            Check(flight.Duration > 0.4f && flight.Duration < 1.1f && flight.Drag >= 0f
                && flight.Gravity > 0f && flight.Gravity <= 48.001f,
                "Cast duration/drag/gravity must stay bounded.");
            var measured = (flight.Evaluate(step) - release) / step;
            Check(Vector3.Distance(measured, velocity) < 0.12f,
                "Flight must match the animation's release velocity in both facings/all four directions.");
            var beforeLanding = flight.Evaluate(flight.Duration - step);
            Check(Vector3.Distance(beforeLanding, landing) < 0.01f && beforeLanding.y > landing.y,
                "Touchdown must be continuous and downward, without an endpoint snap.");
            float previousX = release.x;
            for (int i = 1; i <= 100; i++)
            {
                var position = flight.Evaluate(flight.Duration * i / 100f);
                Check(!float.IsNaN(position.x) && !float.IsNaN(position.y)
                    && !float.IsInfinity(position.x) && !float.IsInfinity(position.y), "Invalid cast position.");
                if (direction.x * mirror > 0f)
                    Check((position.x - previousX) * mirror >= -0.00001f,
                        "Aligned sideways casts must brake without reversing.");
                previousX = position.x;
            }
        }
        var shortFlight = new CastFlight(Vector3.zero, new Vector3(0.765625f, 3.109375f),
            Vector3.right, new Vector3(32f, 18f) / (32f * 0.085f), 0f);
        var longFlight = new CastFlight(Vector3.zero, new Vector3(0.765625f, 3.109375f),
            Vector3.right * 8f, shortFlight.ReleaseVelocity, 1f);
        Check(shortFlight.Drag > longFlight.Drag && shortFlight.Duration < longFlight.Duration,
            "Short casts need stronger braking/shorter flight, not a reduced release speed.");
    }

    private static TickerPhase NewGame(float duration = 10f) => new(3f, 2f, new[] { 0.9f, 0.6f, 0.3f }, duration);
    private static void Near(float actual, float expected, string message) => Check(Math.Abs(actual - expected) < 0.0001f, message);
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Invalid(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Invalid fishing settings were accepted.");
    }
}
