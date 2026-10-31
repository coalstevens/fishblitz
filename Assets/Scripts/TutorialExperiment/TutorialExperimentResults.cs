using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>Opaque screen-space results, owned by Place rather than the player prefab.</summary>
[DisallowMultipleComponent]
public class TutorialExperimentResults : MonoBehaviour
{
    private GameObject _canvasRoot;

    public void Show(string summary)
    {
        if (_canvasRoot != null)
            Destroy(_canvasRoot);

        // Overlay canvases belong at the scene root, independent of world-space
        // transforms. Place still owns the view's entire creation/cleanup lifecycle.
        _canvasRoot = new GameObject("Place — Experiment Results", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        SceneManager.MoveGameObjectToScene(_canvasRoot, gameObject.scene);
        Canvas canvas = _canvasRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;
        CanvasScaler scaler = _canvasRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 900f);
        scaler.matchWidthOrHeight = 1f;

        var background = new GameObject("Blackout", typeof(RectTransform), typeof(Image));
        background.transform.SetParent(_canvasRoot.transform, false);
        Stretch(background.GetComponent<RectTransform>(), 0f);
        background.GetComponent<Image>().color = Color.black;

        var textObject = new GameObject("Analytics", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(background.transform, false);
        Stretch(textObject.GetComponent<RectTransform>(), 32f);
        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.text = summary;
        text.color = Color.white;
        text.font = TMP_Settings.defaultFontAsset;
        text.enableAutoSizing = true;
        text.fontSizeMin = 12f;
        text.fontSizeMax = 24f;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.richText = false;
        text.raycastTarget = false;
    }

    private static void Stretch(RectTransform rect, float margin)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(margin, margin);
        rect.offsetMax = new Vector2(-margin, -margin);
    }

    private void OnDisable()
    {
        if (_canvasRoot != null)
            Destroy(_canvasRoot);
    }
}
