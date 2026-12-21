using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class BoxBubbleSetup
{
    public const string OldArt = "Assets/Art/UI/HUD/BoxBlurb.aseprite";
    public const string ArchivedArt = "Assets/Art/Archive/BoxBlurb.aseprite";

    [MenuItem("Tools/World Objects/Rebuild Box And Tooltip Bubbles")]
    public static void Rebuild()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Rebuild outside Play Mode.");
        RebuildBox();
        RebuildTooltips();
        if (AssetDatabase.LoadMainAssetAtPath(OldArt) != null)
        {
            string error = AssetDatabase.MoveAsset(OldArt, ArchivedArt);
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Box requests and player tooltips use ChatBubble art; BoxBlurb art archived with GUID preserved.");
    }

    private static void RebuildBox()
    {
        const string path = "Assets/Resources/WorldObjects/Box.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var box = root.GetComponent<Box>();
            var blurb = root.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Blurb");
            bool migrate = !blurb.TryGetComponent<ChatBubbleFrame>(out var frame);
            blurb.gameObject.SetActive(false);
            if (migrate)
            {
                for (int i = blurb.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(blurb.GetChild(i).gameObject);
                frame = blurb.gameObject.AddComponent<ChatBubbleFrame>();
                var body = WorldObjectVisual.RendererFor(box);
                blurb.position = body.transform.TransformPoint(new Vector3(body.sprite.bounds.center.x, body.sprite.bounds.max.y, 0f)) + Vector3.up / 16f;
                Vector3 local = blurb.localPosition;
                blurb.localPosition = new Vector3(Mathf.Round(local.x * 32f) / 32f, Mathf.Round(local.y * 32f) / 32f, 0f);
            }
            blurb.localScale = Vector3.one;
            if (blurb.TryGetComponent<SortingGroup>(out var group)) group.sortingLayerName = "PopUps";
            if (!blurb.TryGetComponent<BoxRequestView>(out var view)) view = blurb.gameObject.AddComponent<BoxRequestView>();
            var slots = new BoxRequestSlot[6];
            var icons = new SpriteRenderer[6];
            var texts = new PixelTextRenderer[6];
            for (int i = 0; i < 6; i++)
            {
                var entry = Child(blurb, "Request " + (i + 1));
                if (!entry.TryGetComponent<BoxRequestSlot>(out slots[i])) slots[i] = entry.gameObject.AddComponent<BoxRequestSlot>();
                var icon = Child(entry, "Icon");
                if (!icon.TryGetComponent<SpriteRenderer>(out icons[i])) icons[i] = icon.gameObject.AddComponent<SpriteRenderer>();
                ConfigureRenderer(icons[i], 10);
                texts[i] = Text(Child(entry, "Quantity"));
                var slotSettings = new SerializedObject(slots[i]);
                slotSettings.FindProperty("_icon").objectReferenceValue = icons[i];
                slotSettings.FindProperty("_quantity").objectReferenceValue = texts[i];
                slotSettings.ApplyModifiedPropertiesWithoutUndo();
                entry.gameObject.SetActive(false);
            }
            var viewSettings = new SerializedObject(view);
            var array = viewSettings.FindProperty("_slots"); array.arraySize = 6;
            for (int i = 0; i < 6; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = slots[i];
            viewSettings.ApplyModifiedPropertiesWithoutUndo();
            ConfigureFrame(frame, texts, icons);
            var boxSettings = new SerializedObject(box);
            boxSettings.FindProperty("_requests").objectReferenceValue = view;
            boxSettings.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void RebuildTooltips()
    {
        var maron = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/NPCs/Maron.prefab");
        var dialogue = maron.GetComponentInChildren<DialogueController>(true);
        var font = new SerializedObject(dialogue.GetComponent<PixelTextRenderer>()).FindProperty("_font").objectReferenceValue;
        if (font == null) throw new InvalidOperationException("Maron's dialogue needs a font before rebuilding tooltips.");
        const string path = "Assets/Core/Player/Player.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            foreach (var lesson in root.GetComponentsInChildren<TooltipLesson>(true))
            {
                var lessonSettings = new SerializedObject(lesson);
                var view = ((GameObject)lessonSettings.FindProperty("_root").objectReferenceValue).transform;
                view.gameObject.SetActive(false);
                var old = view.Find("Balloon");
                if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
                view.localScale = Vector3.one;
                var text = view.GetComponentInChildren<PixelTextRenderer>(true);
                var textSettings = new SerializedObject(text);
                textSettings.FindProperty("_font").objectReferenceValue = font;
                textSettings.FindProperty("_color").colorValue = Cream;
                textSettings.FindProperty("_sortingLayerName").stringValue = "PopUps";
                textSettings.FindProperty("_sortingOrder").intValue = 10;
                textSettings.ApplyModifiedPropertiesWithoutUndo();
                text.transform.localScale = Vector3.one;
                text.transform.localPosition = Vector3.zero;
                text.Rebuild();
                if (!view.TryGetComponent<ChatBubbleFrame>(out var frame)) frame = view.gameObject.AddComponent<ChatBubbleFrame>();
                ConfigureFrame(frame, new[] { text }, new SpriteRenderer[0]);
                if (!view.TryGetComponent<TextBubbleView>(out var adapter)) adapter = view.gameObject.AddComponent<TextBubbleView>();
                var adapterSettings = new SerializedObject(adapter);
                adapterSettings.FindProperty("_text").objectReferenceValue = text;
                adapterSettings.ApplyModifiedPropertiesWithoutUndo();
                adapter.Refresh();
                frame.Hide();
                // Keep authored text, not generated preview glyph objects, in the prefab.
                for (int i = text.transform.childCount - 1; i >= 0; i--)
                    if (text.transform.GetChild(i).name == "Glyph")
                        UnityEngine.Object.DestroyImmediate(text.transform.GetChild(i).gameObject);
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static readonly Color Cream = new Color(237f / 255f, 235f / 255f, 216f / 255f, 1f);
    private static PixelTextRenderer Text(Transform root)
    {
        if (!root.TryGetComponent<PixelTextRenderer>(out var text)) text = root.gameObject.AddComponent<PixelTextRenderer>();
        var settings = new SerializedObject(text);
        settings.FindProperty("_font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<PixelFont>("Assets/Art/Fonts/MediumFont.asset");
        settings.FindProperty("_text").stringValue = "";
        settings.FindProperty("_color").colorValue = Cream;
        settings.FindProperty("_sortingLayerName").stringValue = "PopUps";
        settings.FindProperty("_sortingOrder").intValue = 10;
        settings.ApplyModifiedPropertiesWithoutUndo();
        return text;
    }

    private static Transform Child(Transform parent, string name)
    {
        var child = parent.Find(name);
        if (child == null) { child = new GameObject(name).transform; child.SetParent(parent, false); }
        return child;
    }

    private static void ConfigureRenderer(SpriteRenderer renderer, int order)
    {
        renderer.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
        renderer.sortingLayerName = "PopUps"; renderer.sortingOrder = order;
    }

    private static void ConfigureFrame(ChatBubbleFrame frame, PixelTextRenderer[] texts, SpriteRenderer[] icons)
    {
        var sprites = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/UI/HUD/ChatBubble.aseprite").OfType<Sprite>().ToArray();
        var settings = new SerializedObject(frame);
        var pieces = settings.FindProperty("_pieces"); pieces.arraySize = 9;
        int[] indices = { 0, 3, 0, 1, 4, 1, 2, 5, 2 };
        string[] names = { "Bottom left", "Bottom middle", "Bottom right", "Middle left", "Centre", "Middle right", "Top left", "Top middle", "Top right" };
        for (int i = 0; i < 9; i++) pieces.GetArrayElementAtIndex(i).objectReferenceValue = Renderer(names[i], indices[i], i % 3 == 2);
        settings.FindProperty("_tail").objectReferenceValue = Renderer("Tail", 6, false);
        settings.FindProperty("_bottomAfterTail").objectReferenceValue = Renderer("Bottom after tail", 3, false);
        var child = Child(frame.transform, "PlayerOcclusionSensor");
        child.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity); child.localScale = Vector3.one;
        child.gameObject.layer = LayerMask.NameToLayer("WorldSensors");
        if (!child.TryGetComponent<BoxCollider2D>(out var collider)) collider = child.gameObject.AddComponent<BoxCollider2D>();
        collider.isTrigger = true; collider.enabled = false;
        if (!child.TryGetComponent<ReduceOpacityWhenPlayerBehind>(out var fade)) fade = child.gameObject.AddComponent<ReduceOpacityWhenPlayerBehind>();
        fade.enabled = false;
        var fadeSettings = new SerializedObject(fade);
        fadeSettings.FindProperty("_visualTarget").objectReferenceValue = frame.transform;
        fadeSettings.ApplyModifiedPropertiesWithoutUndo();
        settings.FindProperty("_sensor").objectReferenceValue = collider;
        settings.FindProperty("_fade").objectReferenceValue = fade;
        Assign("_texts", texts); Assign("_icons", icons);
        settings.ApplyModifiedPropertiesWithoutUndo();
        frame.Hide();

        SpriteRenderer Renderer(string name, int index, bool flip)
        {
            var node = Child(frame.transform, "Frame " + name);
            if (!node.TryGetComponent<SpriteRenderer>(out var renderer)) renderer = node.gameObject.AddComponent<SpriteRenderer>();
            ConfigureRenderer(renderer, 0);
            renderer.sprite = sprites.Single(s => s.name == "ChatBubble_" + index);
            renderer.flipX = flip; renderer.enabled = false;
            return renderer;
        }
        void Assign(string field, UnityEngine.Object[] values)
        {
            var array = settings.FindProperty(field); array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }

    public static void RebuildAndCheck()
    {
        Rebuild();
        BoxBubbleChecks.Run();
        DialogueBubbleChecks.Run();
        SawmillRepairChecks.Run();
        WorldSensorChecks.Run();
        PlayerUIChecks.Run();
        FishingViewChecks.Run();
    }
}

[CustomEditor(typeof(BoxData))]
public sealed class BoxDataEditor : Editor
{
    private UnityEditorInternal.ReorderableList _requests;
    private void OnEnable()
    {
        var items = serializedObject.FindProperty("RequiredObjects");
        _requests = new UnityEditorInternal.ReorderableList(serializedObject, items, true, true, true, true);
        _requests.drawHeaderCallback = rect => EditorGUI.LabelField(rect, "Requested items (maximum 6)");
        _requests.onCanAddCallback = _ => items.arraySize < BoxData.MaxRequests;
        _requests.elementHeightCallback = index => EditorGUI.GetPropertyHeight(items.GetArrayElementAtIndex(index), true) + 4f;
        _requests.drawElementCallback = (rect, index, active, focused) =>
        {
            rect.height -= 4f;
            EditorGUI.PropertyField(rect, items.GetArrayElementAtIndex(index), true);
        };
    }
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        _requests.DoLayoutList();
        DrawPropertiesExcluding(serializedObject, "m_Script", "RequiredObjects");
        serializedObject.ApplyModifiedProperties();
        if (!((BoxData)target).IsValid(out string error)) EditorGUILayout.HelpBox(error, MessageType.Error);
    }
}
