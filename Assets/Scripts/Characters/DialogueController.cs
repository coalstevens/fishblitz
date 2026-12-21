using UnityEngine;

[RequireComponent(typeof(PixelTextRenderer))]
public class DialogueController : MonoBehaviour
{
    private PixelTextRenderer text;
    private float _postedTime;
    private bool _hasPostedMessage;
    [SerializeField] private float _messageDurationSecs = 5f;
    [SerializeField] private float _fadeRateAlphaPerFrame = 0.005f;

    private void Awake() => text = GetComponent<PixelTextRenderer>();

    private void Start()
    {
        // Authored initial messages also capture a side, after player Awake has registered its instance.
        if (!_hasPostedMessage) CaptureBubbleOrientation();
    }

    private void CaptureBubbleOrientation()
    {
        if (TryGetComponent<DialogueBubble>(out var bubble))
            bubble.BeginMessage(PlayerDialogue.Instance != null ? PlayerDialogue.Instance.transform.root : null);
    }

    private void Update()
    {
        if (text == null || string.IsNullOrEmpty(text.Text))
            return;

        // Hold message for the duration
        if (Time.time - _postedTime < _messageDurationSecs)
            return;

        // Fade message
        Color textColor = text.Color;
        if (textColor.a > _fadeRateAlphaPerFrame)
        {
            textColor.a -= _fadeRateAlphaPerFrame;
            text.Color = textColor;
        }
        else
        {
            text.Color = new Color(textColor.r, textColor.g, textColor.b, 0f);
            text.Text = "";
        }
    }

    public void PostMessage(string message)
    {
        // Also safe when another component posts during its own Awake.
        if (text == null) text = GetComponent<PixelTextRenderer>();
        _hasPostedMessage = true;
        CaptureBubbleOrientation();
        text.Text = message;
        text.Color = new Color(text.Color.r, text.Color.g, text.Color.b, 1f);
        _postedTime = Time.time;
    }
}
