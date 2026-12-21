using System;
using UnityEditor;
using UnityEngine;

public static class DialogueBubbleChecks
{
    [MenuItem("Tools/Dialogue/Run Bubble Checks")]
    public static void Run()
    {
        foreach (string path in new[] { "Assets/Core/Player/Player.prefab", "Assets/NPCs/Maron.prefab", "Assets/NPCs/SittingGerard.prefab", "Assets/NPCs/UnconsciousGerard.prefab" })
            Verify(path);
    }

    private static void Verify(string path)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var bubble = root.GetComponentInChildren<DialogueBubble>(true);
            Check(bubble != null, $"Bubble missing: {path}");
            var text = bubble.GetComponent<PixelTextRenderer>();
            string fontPath = path == "Assets/NPCs/Maron.prefab"
                ? "Assets/Art/Fonts/8pxFont.asset" : "Assets/Art/Fonts/MediumFont.asset";
            Check(new SerializedObject(text).FindProperty("_font").objectReferenceValue
                == AssetDatabase.LoadAssetAtPath<PixelFont>(fontPath), $"Incorrect dialogue font: {path}");
            var settings = new SerializedObject(bubble);
            var pieces = new SpriteRenderer[9];
            for (int i = 0; i < 9; i++) pieces[i] = (SpriteRenderer)settings.FindProperty("_pieces").GetArrayElementAtIndex(i).objectReferenceValue;
            var tail = (SpriteRenderer)settings.FindProperty("_tail").objectReferenceValue;
            Check(string.IsNullOrEmpty(text.Text), $"Gameplay dialogue must start empty: {path}");
            foreach (Transform child in bubble.transform)
                Check(child.name != "Glyph", $"Serialized preview glyph bypasses gameplay dialogue: {path}");
            foreach (var renderer in bubble.GetComponentsInChildren<SpriteRenderer>(true))
                Check(!renderer.enabled, $"Dialogue art must start hidden: {path}");
            var initialSensor = (BoxCollider2D)settings.FindProperty("_occlusionCollider").objectReferenceValue;
            Check(initialSensor != null && !initialSensor.enabled, "Empty startup dialogue must not activate its sensor.");
            foreach (string message in new[] { "Hi", "I don't have space for this", "A longer message that must wrap around to another line and grow vertically.", "One\nTwo\nThree" })
            {
                text.Text = message;
                text.Rebuild();
                bubble.Refresh();
                Check(tail != null && tail.enabled, "Text rebuild deleted/hid authored bubble art.");
                var b = text.VisualBounds;
                var rect = bubble.BubbleRect;
                Check(b.min.x > rect.xMin && b.max.x < rect.xMax && b.min.y > rect.yMin && b.max.y < rect.yMax, "Text escapes bubble.");
                NearPixel(rect.xMin); NearPixel(rect.yMin); NearPixel(rect.width); NearPixel(rect.height);
                for (int i = 0; i < 9; i++)
                {
                    var renderer = pieces[i];
                    Check(renderer != null && (i == 1 || renderer.enabled), "Frame piece missing/hidden.");
                    var scale = renderer.transform.localScale;
                    var size = Vector3.Scale(renderer.sprite.bounds.size, scale);
                    var centre = renderer.sprite.bounds.center;
                    if (renderer.flipX) centre.x = -centre.x;
                    centre = renderer.transform.localPosition + Vector3.Scale(centre, scale);
                    NearPixel(size.x); NearPixel(size.y);
                    NearPixel(centre.x - size.x * 0.5f); NearPixel(centre.y - size.y * 0.5f);
                    if (i % 3 != 1) Check(Mathf.Abs(scale.x - 1f) < 0.0001f, "Side pieces must retain native width.");
                    if (i / 3 != 1) Check(Mathf.Abs(scale.y - 1f) < 0.0001f, "Top/bottom pieces must retain native height.");
                }
                var originalCentre = b.center;
                bubble.Refresh();
                Check(Vector3.Distance(text.VisualBounds.center, originalCentre) < 0.0001f, "Repeated fitting drifts.");
            }
            VerifyTail(bubble, text, tail, pieces[0], settings);
            text.Alpha = 0.4f;
            bubble.Refresh();
            Check(Mathf.Abs(tail.color.a - 0.4f) < 0.0001f, "Bubble must fade with text.");
            text.Text = "";
            bubble.Refresh();
            Check(!pieces[4].enabled && !tail.enabled, "Empty text must hide bubble.");
            text.Text = "   ";
            bubble.Refresh();
            Check(!pieces[4].enabled, "Whitespace must not leave an empty bubble.");
            VerifyOcclusion(bubble, text, settings);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        Debug.Log($"Dialogue bubble checks passed ({path}): glyph bounds, multiline fit, native corners/edges, whole pixels, rebuild ownership, no drift, fade, empty text, third/clamped tail, mirrored tip anchoring, held orientation, repost recapture, player-only sensor fade, multiplicative lifetime alpha, replacement glyphs and occlusion cleanup.");
    }

    private static void VerifyTail(DialogueBubble bubble, PixelTextRenderer text, SpriteRenderer tail,
        SpriteRenderer corner, SerializedObject settings)
    {
        var previousPlayer = PlayerDialogue.Instance;
        var viewer = new GameObject("Dialogue viewer fixture");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(viewer, bubble.gameObject.scene);
        try
        {
            foreach (string message in new[] { "I", "A wide message to exercise third placement instead of edge clamping." })
            {
                text.Text = message;
                foreach (bool flipped in new[] { false, true })
                {
                    viewer.transform.position = bubble.transform.position + (flipped ? Vector3.left : Vector3.right);
                    bubble.BeginMessage(viewer.transform);
                    bubble.Refresh();
                    Check(tail.flipX == flipped, "Wrong captured tail orientation.");
                    float width = bubble.BubbleRect.width * 32f - 2f * corner.sprite.rect.width;
                    float tailWidth = tail.sprite.rect.width;
                    float inset = Mathf.Clamp(Mathf.Round(width / 3f - tailWidth * 0.5f), 0f, width - tailWidth);
                    float expectedInset = flipped ? width - tailWidth - inset : inset;
                    Vector3 centre = tail.sprite.bounds.center;
                    if (flipped) centre.x = -centre.x;
                    float tailLeft = tail.transform.localPosition.x + centre.x - tailWidth / 64f;
                    float infillLeft = bubble.BubbleRect.xMin + corner.sprite.rect.width / 32f;
                    Near((tailLeft - infillLeft) * 32f, expectedInset, "Third/clamped tail placement wrong.");
                    NearPixel(tailLeft);
                    VerifyInfillAndGap(bubble, text, tail, settings);
                    float tip = settings.FindProperty("_tailTipPixels").intValue;
                    float anchor = settings.FindProperty("_tailXPixels").intValue + settings.FindProperty("_bubbleOffsetPixels").vector2IntValue.x;
                    Near(tailLeft * 32f + (flipped ? tailWidth - tip : tip), anchor, "Tail tip moved away from speaker.");
                    var rect = bubble.BubbleRect;
                    viewer.transform.position = bubble.transform.position + (flipped ? Vector3.right : Vector3.left);
                    bubble.Refresh();
                    Check(tail.flipX == flipped && bubble.BubbleRect == rect, "Crossing speaker must not change an active message.");
                    // The exact same text can be posted again: BeginMessage, not a text change, owns recapture.
                    bubble.BeginMessage(viewer.transform);
                    bubble.Refresh();
                    Check(tail.flipX != flipped, "Next message must recapture the player's side.");
                }
            }
            bubble.BeginMessage(null); bubble.Refresh();
            Check(!tail.flipX, "Missing player must use default orientation.");
            bubble.BeginMessage(bubble.transform.root); bubble.Refresh();
            Check(!tail.flipX, "Self-dialogue must use default orientation.");
            viewer.transform.position = bubble.transform.position;
            bubble.BeginMessage(viewer.transform); bubble.Refresh();
            Check(!tail.flipX, "Equal X must use default orientation.");

            // Exercise the real posting path, including identical replacement text.
            PlayerDialogue.Instance = viewer.AddComponent<PlayerDialogue>();
            var controller = bubble.GetComponent<DialogueController>();
            viewer.transform.position = bubble.transform.position + Vector3.left;
            controller.PostMessage("Same message"); bubble.Refresh();
            Check(tail.flipX, "Posting must capture the player's side.");
            viewer.transform.position = bubble.transform.position + Vector3.right;
            bubble.Refresh();
            Check(tail.flipX, "Movement must not recapture a posted message.");
            controller.PostMessage("Same message"); bubble.Refresh();
            Check(!tail.flipX, "Reposting identical text must capture the new side.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(viewer);
            PlayerDialogue.Instance = previousPlayer;
        }
    }

    private static void VerifyOcclusion(DialogueBubble bubble, PixelTextRenderer text, SerializedObject settings)
    {
        var shape = (BoxCollider2D)settings.FindProperty("_occlusionCollider").objectReferenceValue;
        var fade = (ReduceOpacityWhenPlayerBehind)settings.FindProperty("_occlusionFade").objectReferenceValue;
        Check(shape != null && fade != null && shape.gameObject == fade.gameObject, "Missing authored dialogue fade sensor.");
        Check(shape.isTrigger && shape.gameObject.layer == LayerMask.NameToLayer("WorldSensors"), "Dialogue sensor must be a WorldSensors trigger.");
        Check(shape.transform.parent == bubble.transform && shape.transform.localPosition == Vector3.zero
            && shape.transform.localScale == Vector3.one, "Dialogue sensor must be an identity child.");
        Check(GetPrivate<Transform>(fade, "_visualTarget") == bubble.transform, "Fade must explicitly target its bubble.");
        Near(GetPrivate<float>(fade, "_fadeDuration"), 0.5f, "Default fade duration changed.");
        Near(GetPrivate<float>(fade, "_fadedOpacity"), 0.5f, "Default fade opacity changed.");
        var player = new GameObject("Bubble occlusion player fixture");
        var npc = new GameObject("Bubble occlusion NPC fixture");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(player, bubble.gameObject.scene);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(npc, bubble.gameObject.scene);
        try
        {
            player.tag = "Player";
            player.layer = LayerMask.NameToLayer("Characters");
            player.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            var first = player.AddComponent<BoxCollider2D>();
            first.size = Vector2.one * 0.125f;
            var posture = new GameObject("Second player body");
            posture.transform.SetParent(player.transform, false);
            posture.layer = player.layer;
            var second = posture.AddComponent<BoxCollider2D>();
            second.size = first.size;
            var hurtbox = player.AddComponent<CircleCollider2D>();
            hurtbox.isTrigger = true;
            hurtbox.radius = 0.0625f;
            npc.layer = player.layer;
            npc.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            npc.AddComponent<BoxCollider2D>().size = first.size;
            SetPrivate(fade, "_fadeDuration", 0f);
            text.Alpha = 1f;
            text.Text = "Behind this bubble";
            bubble.BeginMessage(null);
            bubble.Refresh();
            Check(shape.enabled && fade.enabled, "Visible dialogue must enable its sensor.");
            Check(shape.offset == bubble.BubbleRect.center && shape.size == bubble.BubbleRect.size, "Sensor must fit the current frame.");
            player.transform.position = npc.transform.position = bubble.transform.TransformPoint(bubble.BubbleRect.center);
            Call(fade, "LateUpdate");
            AssertAlpha(1f, 0.5f);

            text.Alpha = 0.4f; bubble.Refresh(); Call(fade, "LateUpdate");
            AssertAlpha(0.4f, 0.5f);
            SetPrivate(fade, "_blend", 0.5f); Call(fade, "Apply");
            AssertAlpha(0.4f, 0.75f);
            Call(fade, "LateUpdate");
            bubble.GetComponent<DialogueController>().PostMessage("Replacement while occluded");
            bubble.Refresh();
            AssertAlpha(1f, 0.5f);
            Check(shape.offset == bubble.BubbleRect.center && shape.size == bubble.BubbleRect.size,
                "Replaced text must resize/reposition the sensor.");
            Check(GetPrivate<bool>(fade, "_dirty"), "Resized sensor must invalidate overlap without waiting for a trigger callback.");
            player.transform.position = npc.transform.position = bubble.transform.TransformPoint(bubble.BubbleRect.center);
            Call(fade, "LateUpdate");
            first.enabled = false; Call(fade, "OnTriggerExit2D", first); Call(fade, "LateUpdate");
            AssertAlpha(1f, 0.5f);
            second.enabled = false; first.enabled = true; Call(fade, "LateUpdate");
            AssertAlpha(1f, 0.5f);
            text.Alpha = 0.4f; bubble.Refresh();
            first.enabled = false; Call(fade, "LateUpdate");
            AssertAlpha(0.4f, 1f); // NPC and hurtbox remain inside: neither may keep it faded.
            first.enabled = true; Call(fade, "OnTriggerEnter2D", first); Call(fade, "LateUpdate");
            AssertAlpha(0.4f, 0.5f);
            Call(fade, "OnDisable"); AssertAlpha(0.4f, 1f);
            Call(fade, "OnEnable"); Call(fade, "LateUpdate"); AssertAlpha(0.4f, 0.5f);
            Call(bubble, "OnDisable");
            Check(!shape.enabled && !fade.enabled, "Disabling bubble must release its sensor.");
            Near(text.OpacityMultiplier, 1f, "Disable must restore the presentation multiplier.");
            bubble.Refresh(); Call(fade, "OnEnable"); Call(fade, "LateUpdate");
            AssertAlpha(0.4f, 0.5f);
            text.Text = ""; bubble.Refresh();
            Check(!shape.enabled && !fade.enabled, "Empty dialogue must not retain a fade sensor.");
            Near(text.OpacityMultiplier, 1f, "Empty dialogue must clear occlusion.");

            void AssertAlpha(float lifetime, float multiplier)
            {
                Near(text.Alpha, lifetime, "Occlusion must not change lifetime alpha.");
                Near(text.OpacityMultiplier, multiplier, "Occlusion multiplier wrong.");
                foreach (var renderer in bubble.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    Near(renderer.color.a, lifetime * multiplier, "Glyph/frame/tail alpha composition mismatch.");
                    if (renderer.name == "Glyph")
                    {
                        Near(renderer.color.r, text.Color.r, "Occlusion changed glyph RGB.");
                        Near(renderer.color.g, text.Color.g, "Occlusion changed glyph RGB.");
                    }
                }
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(player);
            UnityEngine.Object.DestroyImmediate(npc);
            SetPrivate(fade, "_fadeDuration", 0.5f);
            Call(fade, "OnDisable");
        }
    }

    private const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    private static T GetPrivate<T>(object target, string field) => (T)target.GetType().GetField(field, Private).GetValue(target);
    private static void SetPrivate(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    private static void Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Private).Invoke(target, args);

    private static void VerifyInfillAndGap(DialogueBubble bubble, PixelTextRenderer text,
        SpriteRenderer tail, SerializedObject settings)
    {
        SpriteRenderer Piece(int index) => (SpriteRenderer)settings.FindProperty("_pieces").GetArrayElementAtIndex(index).objectReferenceValue;
        var before = Piece(1);
        var after = (SpriteRenderer)settings.FindProperty("_bottomAfterTail").objectReferenceValue;
        Check(after != null && after.sprite == before.sprite, "Split bottom edge needs a matching authored renderer.");
        Rect a = PixelRect(before), b = PixelRect(after), t = PixelRect(tail), fill = PixelRect(Piece(4));
        float left = bubble.BubbleRect.xMin * 32f + Piece(0).sprite.rect.width;
        float right = bubble.BubbleRect.xMax * 32f - Piece(2).sprite.rect.width;
        Near(a.xMin, left, "Bottom edge left endpoint wrong.");
        Near(a.xMax, t.xMin, "Bottom edge must stop at tail's left edge.");
        Near(b.xMin, t.xMax, "Bottom edge must resume at tail's right edge.");
        Near(b.xMax, right, "Bottom edge right endpoint wrong.");
        Check(!a.Overlaps(t) && !b.Overlaps(t), "Bottom edge must not render behind tail.");
        Check(before.enabled == (a.width > 0.0001f) && after.enabled == (b.width > 0.0001f), "Zero-width edge segments must hide.");
        Near(fill.xMin, left, "Infill left edge wrong.");
        Near(fill.xMax, right, "Infill right edge wrong.");
        Near(fill.yMin, bubble.BubbleRect.yMin * 32f + before.sprite.rect.height, "Infill must extend down to thin bottom strip.");
        Near(fill.yMax, bubble.BubbleRect.yMax * 32f - Piece(7).sprite.rect.height, "Infill must extend up to thin top strip.");
        Near(a.yMin, bubble.BubbleRect.yMin * 32f, "Bottom strip must stay at frame bottom.");
        Near(a.height, before.sprite.rect.height, "Bottom strip must retain native height.");
        text.Alpha = 0.4f; bubble.Refresh();
        Near(before.color.a, 0.4f, "First bottom segment fade mismatch.");
        Near(after.color.a, 0.4f, "Second bottom segment fade mismatch.");
        Near(tail.color.a, 0.4f, "Tail fade mismatch.");
        Check(!PixelRect(before).Overlaps(PixelRect(tail)) && !PixelRect(after).Overlaps(PixelRect(tail)), "Fading tail must retain a real edge cutout.");
        text.Alpha = 1f; bubble.Refresh();
    }

    private static Rect PixelRect(SpriteRenderer renderer)
    {
        Vector3 centre = renderer.sprite.bounds.center;
        if (renderer.flipX) centre.x = -centre.x;
        if (renderer.flipY) centre.y = -centre.y;
        centre = (renderer.transform.localPosition + Vector3.Scale(centre, renderer.transform.localScale)) * 32f;
        Vector3 size = Vector3.Scale(renderer.sprite.bounds.size, renderer.transform.localScale) * 32f;
        return new Rect(centre.x - size.x * 0.5f, centre.y - size.y * 0.5f, size.x, size.y);
    }

    private static void Near(float actual, float expected, string message) => Check(Mathf.Abs(actual - expected) < 0.0001f, message);
    private static void NearPixel(float value) => Check(Mathf.Abs(value * 32f - Mathf.Round(value * 32f)) < 0.0001f, "Fractional art pixel.");
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
