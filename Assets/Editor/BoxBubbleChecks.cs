using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class BoxBubbleChecks
{
    [MenuItem("Tools/World Objects/Run Box Bubble Checks")]
    public static void Run()
    {
        var types = AssetDatabase.FindAssets("t:WeightyObjectType", new[] { "Assets/Resources/WeightyObjects" })
            .Select(g => AssetDatabase.LoadAssetAtPath<WeightyObjectType>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(t => t.NSCarry != null).Take(6).ToArray();
        Check(types.Length == 6, "Need six carried types for box fixtures.");
        var recipe = ScriptableObject.CreateInstance<BoxData>();
        var root = PrefabUtility.LoadPrefabContents("Assets/Resources/WorldObjects/Box.prefab");
        try
        {
            foreach (var type in types) recipe.RequiredObjects.Add(new BoxData.RequiredObject { Type = type, Quantity = 1 });
            Check(recipe.IsValid(out _), "Six distinct requests must validate.");
            var stack = new WeightyObjectStack();
            Check(!BoxRequirements.IsComplete(recipe, stack), "Empty box completed a six-type recipe.");
            for (int i = 0; i < 6; i++)
            {
                var item = Item(types[i]);
                Check(BoxRequirements.CanAccept(recipe, stack, item), "Requested type rejected.");
                stack.Push(item);
                Check(!BoxRequirements.CanAccept(recipe, stack, item), "Duplicate record accepted twice.");
                Check(!BoxRequirements.CanAccept(recipe, stack, Item(types[i])), "Fulfilled type accepted excess items.");
                Check(BoxRequirements.IsComplete(recipe, stack) == (i == 5), "Completion must require all six types.");
            }
            recipe.RequiredObjects[0].Quantity = 10;
            var quantityStack = new WeightyObjectStack();
            for (int i = 0; i < 10; i++)
            {
                var item = Item(types[0]);
                Check(BoxRequirements.CanAccept(recipe, quantityStack, item), "Per-type quantity must not be capped at six objects.");
                quantityStack.Push(item);
            }
            Check(!BoxRequirements.CanAccept(recipe, quantityStack, Item(types[0]))
                && !BoxRequirements.IsComplete(recipe, quantityStack), "Filled first request must not complete other requests or accept excess.");
            recipe.RequiredObjects[0].Quantity = 1;
            var unrelated = ScriptableObject.CreateInstance<WeightyObjectType>();
            try { Check(!BoxRequirements.CanAccept(recipe, new WeightyObjectStack(), Item(unrelated)), "Unrequested type must reject."); }
            finally { UnityEngine.Object.DestroyImmediate(unrelated); }
            recipe.RequiredObjects.Add(new BoxData.RequiredObject { Type = types[0], Quantity = 1 });
            Check(!recipe.IsValid(out _), "Seven requests must reject."); recipe.RequiredObjects.RemoveAt(6);
            recipe.RequiredObjects[5].Type = types[0];
            Check(!recipe.IsValid(out _), "Duplicate types must reject."); recipe.RequiredObjects[5].Type = types[5];
            recipe.RequiredObjects[0].Quantity = 0;
            Check(!recipe.IsValid(out _), "Zero quantity must reject."); recipe.RequiredObjects[0].Quantity = 1;
            recipe.RequiredObjects[0].Type = null;
            Check(!recipe.IsValid(out _), "Missing type must reject."); recipe.RequiredObjects[0].Type = types[0];

            var box = root.GetComponent<Box>();
            var view = (BoxRequestView)new SerializedObject(box).FindProperty("_requests").objectReferenceValue;
            Check(view != null && !view.gameObject.activeSelf, "Box needs an initially hidden request view.");
            var frame = view.GetComponent<ChatBubbleFrame>();
            var slots = view.GetComponentsInChildren<BoxRequestSlot>(true).OrderBy(s => s.name).ToArray();
            Check(slots.Length == 6, "Box must author six reusable entries.");
            foreach (var slot in slots)
                Check(new SerializedObject(slot.GetComponentInChildren<PixelTextRenderer>(true)).FindProperty("_font").objectReferenceValue
                    == AssetDatabase.LoadAssetAtPath<PixelFont>("Assets/Art/Fonts/MediumFont.asset"), "Box quantities must retain MediumFont.");
            Check(view.transform.localScale == Vector3.one, "Box frame root must not scale.");
            VerifyContentPadding(view, frame, slots, recipe);
            VerifySingleEntryPadding(view, frame, slots, recipe);
            stack.Clear(); view.Sync(recipe, stack, true); view.Show(null);
            Check(view.VisibleCount == 6 && frame.IsVisible, "Six requests not displayed.");
            float fullHeight = frame.FrameRect.height;
            stack.Push(Item(types[0])); view.Sync(recipe, stack);
            view.Advance(0.06f);
            Check(slots[0].transform.localScale.x > 1f, "Completed entry must bloom first.");
            Check(view.VisibleCount == 6 && slots[0].Remaining == 0, "Bloom must retain the completed zero entry until shrink finishes.");
            view.Advance(0.16f);
            Check(slots[0].transform.localScale.x < 1f && slots[0].IsAnimating, "Bloom must shrink toward nothing.");
            view.Advance(0.11f);
            Check(view.VisibleCount == 5 && !slots[0].IsShown, "Completed entry must disappear and reflow.");
            for (int i = 1; i < 3; i++) { stack.Push(Item(types[i])); view.Sync(recipe, stack); view.Advance(0.4f); }
            Check(view.VisibleCount == 3 && frame.FrameRect.height < fullHeight, "Three remaining entries must resize to one row.");
            NearPixel(frame.FrameRect.width); NearPixel(frame.FrameRect.height);
            frame.SetLifetimeAlpha(0.4f); frame.SetOcclusionOpacity(0.5f);
            foreach (var slot in slots.Where(s => s.IsShown))
                foreach (var sprite in slot.GetComponentsInChildren<SpriteRenderer>(true)) Near(sprite.color.a, 0.2f, "Box entry alpha must compose with overlap fade.");
            foreach (var type in types.Skip(3)) Check(BoxRequirements.CanAccept(recipe, stack, Item(type)), "Unfulfilled types must remain accepted.");
            var saved = StoredWeightyObjectSaveData.CaptureAll(stack.StoredObjects);
            var restored = new WeightyObjectStack();
            foreach (var record in saved) restored.Push(record.Restore());
            view.Sync(recipe, restored, true); view.Show(null);
            Check(view.VisibleCount == 3 && !view.HasCompletionAnimations, "Restoration must hide completed entries without replaying effects.");
            Check(saved.Select(s => s.PersistentID).SequenceEqual(restored.StoredObjects.Select(s => s.Record.PersistentID)), "Restore changed deposited object identity.");
            for (int i = 3; i < 6; i++) { restored.Push(Item(types[i])); view.Sync(recipe, restored); }
            view.Advance(0.4f);
            Check(view.VisibleCount == 0 && !frame.IsVisible, "Final completion must leave no empty bubble.");
            var shape = (BoxCollider2D)new SerializedObject(frame).FindProperty("_sensor").objectReferenceValue;
            Check(!shape.enabled, "Empty request bubble must disable its sensor.");

            // Existing scene-save shape/data asset naming remains compatible.
            var data = AssetDatabase.LoadAssetAtPath<BoxData>("Assets/Resources/BoxPrizes/BinosPrize.asset");
            var boxSettings = new SerializedObject(box);
            boxSettings.FindProperty("_boxData").objectReferenceValue = data; boxSettings.ApplyModifiedPropertiesWithoutUndo();
            box.WeightyStack.Clear(); box.WeightyStack.Push(Item(data.RequiredObjects[0].Type));
            string json = box.CaptureState();
            box.RestoreState(json);
            Check(box.WeightyStack.StoredCount == 1 && !view.HasCompletionAnimations, "Legacy single-type partial box save failed.");
            foreach (string guid in AssetDatabase.FindAssets("t:BoxData"))
                Check(AssetDatabase.LoadAssetAtPath<BoxData>(AssetDatabase.GUIDToAssetPath(guid)).IsValid(out _), "Authored box recipe invalid.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); UnityEngine.Object.DestroyImmediate(recipe); }
        VerifyTooltips();
        Check(AssetDatabase.LoadMainAssetAtPath(BoxBubbleSetup.OldArt) == null
            && AssetDatabase.AssetPathToGUID(BoxBubbleSetup.ArchivedArt) == "e94fae24311584c2fb2c731b9b6a72d0", "Old art must be archived with GUID preserved.");
        foreach (string file in Directory.EnumerateFiles("Assets", "*", SearchOption.AllDirectories))
            if ((file.EndsWith(".prefab") || file.EndsWith(".unity")) && !file.StartsWith("Assets/Art/Archive/"))
                Check(!File.ReadAllText(file).Contains("e94fae24311584c2fb2c731b9b6a72d0"), "Active old BoxBlurb art reference: " + file);
        Debug.Log("Box/tooltip bubble checks passed: 1–6 recipes, quota/duplicate rejection, all-type completion, bloom/shrink/reflow, native pixel frame, left/right padding transfer, single-entry right padding, composed fades, record/save restore, tooltips and archived-art reference removal.");
    }

    private static void VerifyContentPadding(BoxRequestView view, ChatBubbleFrame frame,
        BoxRequestSlot[] slots, BoxData recipe)
    {
        var settings = new SerializedObject(view);
        var shift = settings.FindProperty("_contentLeftShiftPixels");
        int configured = shift.intValue;
        Check(configured == 1, "Box content must shift 1px left to transfer padding from left to right.");
        var single = new WeightyObjectStack();
        for (int i = 1; i < 6; i++) single.Push(Item(recipe.RequiredObjects[i].Type));
        try
        {
            foreach (var contents in new[] { new WeightyObjectStack(), single })
            {
                SetShift(0); view.Sync(recipe, contents, true); view.Show(null);
                float width = frame.FrameRect.width;
                float left = LeftMargin(), right = RightMargin();
                SetShift(configured); view.Advance(0f);
                Near(frame.FrameRect.width, width, "Transferring padding must not change box width.");
                Near(LeftMargin(), left - configured, "Box left padding must decrease by exactly 1px.");
                Near(RightMargin(), right + configured, "Box right padding must increase by exactly 1px.");
            }
        }
        finally { SetShift(configured); }

        void SetShift(int value) { shift.intValue = value; settings.ApplyModifiedPropertiesWithoutUndo(); }
        float LeftMargin() => (slots[0].transform.localPosition.x - slots[0].SizePixels.x / 64f - frame.FrameRect.xMin) * 32f;
        float RightMargin() => (frame.FrameRect.xMax - slots[0].transform.localPosition.x - slots[0].SizePixels.x / 64f) * 32f;
    }

    private static void VerifySingleEntryPadding(BoxRequestView view, ChatBubbleFrame frame,
        BoxRequestSlot[] slots, BoxData recipe)
    {
        var settings = new SerializedObject(view);
        var padding = settings.FindProperty("_singleItemRightPaddingPixels");
        int configured = padding.intValue;
        Check(configured == 3, "Single-entry boxes should default to the measured 3px extra right padding.");
        var single = new WeightyObjectStack();
        for (int i = 1; i < 6; i++) single.Push(Item(recipe.RequiredObjects[i].Type));
        try
        {
            SetPadding(0);
            view.Sync(recipe, single, true); view.Show(null);
            Rect baseline = frame.FrameRect;
            float beforeLeft = LeftMargin(), beforeRight = RightMargin();
            SetPadding(configured);
            view.Sync(recipe, single, true); view.Advance(0f);
            Near(frame.FrameRect.width * 32f, baseline.width * 32f + configured, "Single-entry frame must gain exactly 3px width.");
            Near(LeftMargin(), beforeLeft, "Extra right padding must not recenter the entry or grow its left margin.");
            Near(RightMargin(), beforeRight + configured, "Single-entry right margin must gain exactly 3px.");

            var empty = new WeightyObjectStack();
            view.Sync(recipe, empty, true); view.Advance(0f);
            float multiWidth = frame.FrameRect.width;
            SetPadding(0); view.Sync(recipe, empty, true); view.Advance(0f);
            Near(frame.FrameRect.width, multiWidth, "Multi-entry boxes must not gain the single-entry padding.");

            SetPadding(configured);
            var two = new WeightyObjectStack();
            for (int i = 1; i < 5; i++) two.Push(Item(recipe.RequiredObjects[i].Type));
            view.Sync(recipe, two, true); view.Advance(0f);
            Check(view.VisibleCount == 2, "Two-entry padding fixture setup failed.");
            two.Push(Item(recipe.RequiredObjects[5].Type)); view.Sync(recipe, two);
            view.Advance(0.4f);
            Check(view.VisibleCount == 1, "Completion must reflow to one entry.");
            Near(LeftMargin(), beforeLeft, "Collapse to one entry must preserve the original left padding.");
            Near(RightMargin(), beforeRight + configured, "Collapse to one entry must add the extra right padding.");
        }
        finally { SetPadding(configured); }

        void SetPadding(int value) { padding.intValue = value; settings.ApplyModifiedPropertiesWithoutUndo(); }
        float LeftMargin() => (slots[0].transform.localPosition.x - slots[0].SizePixels.x / 64f - frame.FrameRect.xMin) * 32f;
        float RightMargin() => (frame.FrameRect.xMax - slots[0].transform.localPosition.x - slots[0].SizePixels.x / 64f) * 32f;
    }

    private static void VerifyTooltips()
    {
        var maron = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/NPCs/Maron.prefab");
        var dialogueText = maron.GetComponentInChildren<DialogueController>(true).GetComponent<PixelTextRenderer>();
        var dialogueFont = new SerializedObject(dialogueText).FindProperty("_font").objectReferenceValue;
        Check(dialogueFont == AssetDatabase.LoadAssetAtPath<PixelFont>("Assets/Art/Fonts/8pxFont.asset"),
            "Maron and player tooltips must use 8pxFont.");
        var player = PrefabUtility.LoadPrefabContents("Assets/Core/Player/Player.prefab");
        try
        {
            var hints = player.GetComponentsInChildren<TextBubbleView>(true);
            Check(hints.Length == 3, "All three player tooltips must use new bubble frames.");
            foreach (var hint in hints)
            {
                Check(hint.transform.localScale == Vector3.one, "Tooltip frame must use native world-pixel scale.");
                Check(!hint.gameObject.activeSelf, "Tooltip views must start inactive until their lesson shows them.");
                var text = hint.GetComponentInChildren<PixelTextRenderer>(true);
                Check(new SerializedObject(text).FindProperty("_font").objectReferenceValue == dialogueFont,
                    "Tooltip font must match Maron's dialogue controller.");
                foreach (char c in text.Text)
                    Check(((PixelFont)dialogueFont).TryGetGlyph(c, out _, out _), $"Tooltip font lacks character '{c}'.");
                foreach (Transform child in text.transform) Check(child.name != "Glyph", "Tooltip prefab must not serialize generated preview glyphs.");
                text.Rebuild(); hint.Refresh();
                var frame = hint.GetComponent<ChatBubbleFrame>();
                Check(frame.IsVisible && text.HasVisibleGlyphs, "Tooltip text/frame missing.");
                Bounds bounds = text.VisualBounds;
                bounds.center += text.transform.localPosition;
                Check(frame.FrameRect.Contains(bounds.min) && frame.FrameRect.Contains(bounds.max), "Tooltip frame does not fit text.");
                NearPixel(frame.FrameRect.width); NearPixel(frame.FrameRect.height);
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(player); }
    }

    private static StoredWeightyObject Item(WeightyObjectType type) => new StoredWeightyObject(type,
        new SceneObjectRecord { PersistentID = Guid.NewGuid().ToString(), PrefabId = type.name, StateJson = "{}" });
    private static void NearPixel(float size) => Near(size * 32f, Mathf.Round(size * 32f), "Frame must size in whole pixels.");
    private static void Near(float actual, float expected, string message) => Check(Mathf.Abs(actual - expected) < 0.0001f, message);
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
