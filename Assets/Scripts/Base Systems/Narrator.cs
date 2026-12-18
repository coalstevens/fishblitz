using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Assertions;

// Note: Narrator messages run on unscaledTime (unaffected by gamepause)

public class Narrator : MonoBehaviour
{
    private List<PixelCanvasTextRenderer> _postedMessages = new();
    private Queue<string> _messageQueue = new();
    private List<float> _messageStartTimes = new();
    [SerializeField] private GameObject _messagePrefab;
    [SerializeField] private RectTransform _narratorMessageContainer;
    [SerializeField] private float _messageDurationSecs = 5f;
    [SerializeField, Min(0.01f)] private float _fadeRateAlphaPerSecond = 0.3f;
    [Header("Layout (canvas-local pixels)")]
    [SerializeField] private float _bottomPadding = 75f;
    [SerializeField] private float _sidePadding = 20f;
    [SerializeField] private float _lineSpacing = 20f;
    [SerializeField] private float _postMessageDelaySeconds = 2f;
    [SerializeField] private bool _postTestMessage = false;
    [SerializeField] private float _testMessageIntervalSecs = 5f;

    [Serializable]
    private class FirstVisitMessage
    {
        public SceneReference _scene;
        public string _message;
        public float _delay;
        public bool _useNarrator;
    }
    [SerializeField] private List<FirstVisitMessage> _firstVisitMessages = new();
    private float _postMessageBuffer = 0f;
    private float _testMessageTimer = 0f;
    private static Narrator _instance;
    public static Narrator Instance
    {
        get
        {
            if (_instance == null)
            {
                Debug.LogError("The Narrator is not loaded into this scene");
                return null;
            }
            return _instance;
        }
    }

    public static bool IsAvailable => _instance != null && _instance.isActiveAndEnabled;
    public static bool TryPost(string message)
    {
        if (_instance == null) return false;
        _instance.PostMessage(message);
        return true;
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    private void Awake()
    {
        _instance = this;
        Assert.IsNotNull(_narratorMessageContainer);
        Assert.IsNotNull(_messagePrefab);
    }

    private void Start()
    {
        if (SceneInitializer.IsCurrentSceneTransient || !SceneInitializer.HasSceneSave)
            PrintFirstVisitToSceneMessage(SceneManager.GetActiveScene().name);
    }

    void Update()
    {
        CheckMessageLifeSpans();

        if (_postTestMessage)
        {
            _testMessageTimer += Time.unscaledDeltaTime;
            if (_testMessageTimer >= _testMessageIntervalSecs)
            {
                _testMessageTimer = 0f;
                PostMessage("This is a test of the narrator.");
            }
        }

        // Print next message if the post message delay is expired
        if (_postMessageBuffer > _postMessageDelaySeconds)
        {
            if (_messageQueue.TryDequeue(out var _message))
            {
                _postMessageBuffer = 0;
                PrintMessage(_message);
            }
            return;
        }
        _postMessageBuffer += Time.unscaledDeltaTime;
    }

    public void PostMessage(string message)
    {
        _messageQueue.Enqueue(message);
    }

    private void PrintMessage(string message)
    {
        // move existing messages up, if any
        for (int i = 0; i < _postedMessages.Count; i++)
        {
            var rect = (RectTransform)_postedMessages[i].transform;
            rect.anchoredPosition += Vector2.up * _lineSpacing;
        }
        // create and position new message object
        var _newMessageObj = Instantiate(_messagePrefab, _narratorMessageContainer, false);
        var messageRect = (RectTransform)_newMessageObj.transform;
        messageRect.anchorMin = Vector2.zero;
        messageRect.anchorMax = Vector2.zero;
        // Glyphs anchor to the rect's left-middle; place that origin at the padding.
        messageRect.pivot = new Vector2(0f, 0.5f);
        messageRect.anchoredPosition = new Vector2(_sidePadding, _bottomPadding);
        var _newMessage = _newMessageObj.GetComponent<PixelCanvasTextRenderer>();
        _newMessage.Text = message;

        // log details
        _postedMessages.Add(_newMessage);
        _messageStartTimes.Add(Time.unscaledTime);
    }

    private void CheckMessageLifeSpans()
    {
        // Remove backwards so adjacent expired messages are all processed this frame.
        for (int i = _postedMessages.Count - 1; i >= 0; i--)
        {
            float fadeElapsed = Time.unscaledTime - _messageStartTimes[i] - _messageDurationSecs;
            if (fadeElapsed < 0f) continue;

            // Absolute unscaled age avoids frame-rate drift and still fades while paused.
            var message = _postedMessages[i];
            message.Alpha = Mathf.Clamp01(1f - fadeElapsed * _fadeRateAlphaPerSecond);
            if (message.Alpha > 0f) continue;

            _postedMessages.RemoveAt(i);
            _messageStartTimes.RemoveAt(i);
            Destroy(message.gameObject);
        }
    }

    public bool AreMessagesClear()
    {
        return _postedMessages.Count == 0 && _messageQueue.Count == 0;
    }

    private void PrintFirstVisitToSceneMessage(string sceneName)
    {
        foreach (var entry in _firstVisitMessages)
        {
            if (entry._scene.SceneName != sceneName) continue;

            StartCoroutine(PostMessageAfterDelay(entry._message, entry._delay, entry._useNarrator));
            return;
        }
    }

    private IEnumerator PostMessageAfterDelay(string message, float delay, bool narrator)
    {
        yield return new WaitForSecondsRealtime(delay);
        if (narrator)
            PostMessage(message);
        else
        {
            var dialogue = PlayerDialogue.Instance;
            if (dialogue == null)
            {
                Debug.LogWarning($"Narrator: No active PlayerDialogue for first-visit message in {SceneManager.GetActiveScene().name}. Message skipped.", this);
                yield break;
            }
            dialogue.PostMessage(message);
        }
    }
}
