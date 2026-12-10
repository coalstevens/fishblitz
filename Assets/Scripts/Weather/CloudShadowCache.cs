using UnityEngine;
using UnityEngine.Assertions;

/// <summary>
/// Bakes the procedural cloud field over a stationary overlay's world XY bounds.
/// One active owner publishes a shared cache for all Clouds shader instances.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class CloudShadowCache : MonoBehaviour
{
    [SerializeField] private Shader _bakeShader;
    [Tooltip("Longest texture edge. Independent of the display's 32 pixels/world unit grid.")]
    [SerializeField, Range(64, 1024)] private int _resolution = 256;
    [SerializeField, Range(1f, 30f)] private float _updatesPerSecond = 8f;

    private static CloudShadowCache _instance;
    private static readonly int BakeRect = Shader.PropertyToID("_CloudShadowBakeRect");
    private static readonly int BakeTime = Shader.PropertyToID("_CloudShadowBakeTime");
    private static readonly int CurrentTexture = Shader.PropertyToID("_CloudShadowCacheCurrent");
    private static readonly int PreviousTexture = Shader.PropertyToID("_CloudShadowCachePrevious");
    private static readonly int CurrentRect = Shader.PropertyToID("_CloudShadowCacheRect");
    private static readonly int PreviousRect = Shader.PropertyToID("_CloudShadowCachePreviousRect");
    private static readonly int Enabled = Shader.PropertyToID("_CloudShadowCacheEnabled");
    private static readonly int Blend = Shader.PropertyToID("_CloudShadowCacheBlend");

    private SpriteRenderer _renderer;
    private Material _material;
    private RenderTexture _current;
    private RenderTexture _previous;
    private Vector4 _rect;
    private Vector4 _previousRect;
    private float _lastBakeTime;
    private bool _ready;

    private void Reset()
    {
        _bakeShader = Shader.Find("Hidden/Fishblitz/CloudShadowBake");
    }

    private void Awake()
    {
        _renderer = GetComponent<SpriteRenderer>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        // Also runs when Enter Play Mode has domain reload disabled.
        _instance = null;
        Shader.SetGlobalFloat(Enabled, 0f);
    }

    private void OnEnable()
    {
        _ready = false;
    }

    private bool TryInitialize()
    {
        if (_instance != null && _instance != this)
        {
            Debug.LogWarning("Only one CloudShadowCache can own the global cloud cache.", this);
            enabled = false;
            return false;
        }

        if (_instance != this)
        {
            _instance = this;
            _ready = false;
            Shader.SetGlobalFloat(Enabled, 0f);
        }

        // Idempotent: don't rely on Awake/OnEnable being the only initialization
        // path. Script reloads or lost runtime resources can leave fields empty.
        if (_renderer == null)
            _renderer = GetComponent<SpriteRenderer>();
        if (_material != null && _material.shader == _bakeShader)
            return true;

        Assert.IsNotNull(_bakeShader);
        if (_bakeShader == null || !_bakeShader.isSupported)
        {
            Debug.LogError("CloudShadowCache needs the supported CloudShadowBake shader assigned. Shadows disabled.", this);
            enabled = false;
            return false;
        }

        Dispose(_material);
        _material = new Material(_bakeShader) { hideFlags = HideFlags.HideAndDontSave };
        _ready = false;
        return true;
    }

    private void LateUpdate()
    {
        try
        {
            if (TryInitialize())
                UpdateCache();
        }
        catch (System.Exception exception)
        {
            // Report once and fail closed; never throw/retry every frame or
            // silently restore full-screen procedural rendering.
            Debug.LogException(exception, this);
            enabled = false;
        }
    }

    private void UpdateCache()
    {
        Bounds bounds = _renderer.bounds;
        if (bounds.size.x <= 0f || bounds.size.y <= 0f)
        {
            Shader.SetGlobalFloat(Enabled, 0f);
            return;
        }

        int longest = Mathf.Clamp(_resolution, 64, 1024);
        float aspect = bounds.size.x / bounds.size.y;
        int width = aspect >= 1f ? longest : Mathf.Max(1, Mathf.RoundToInt(longest * aspect));
        int height = aspect >= 1f ? Mathf.Max(1, Mathf.RoundToInt(longest / aspect)) : longest;
        bool resize = _current == null || _previous == null
            || !_current.IsCreated() || !_previous.IsCreated()
            || _current.width != width || _current.height != height;
        if (resize)
        {
            ReleaseTextures();
            _current = CreateTexture(width, height, "Cloud shadows current");
            _previous = CreateTexture(width, height, "Cloud shadows previous");
            _ready = false;
        }

        float interval = 1f / Mathf.Clamp(_updatesPerSecond, 1f, 30f);
        if (!_ready || Time.time - _lastBakeTime >= interval)
        {
            // Rotate two buffers; only one expensive procedural draw per update.
            RenderTexture target = _previous;
            _previous = _current;
            _current = target;
            _previousRect = _rect;
            _rect = new Vector4(bounds.min.x, bounds.min.y, bounds.size.x, bounds.size.y);
            _material.SetVector(BakeRect, _rect);
            _material.SetFloat(BakeTime, Time.time);
            UnityEngine.Profiling.Profiler.BeginSample("CloudShadowCache.ProceduralBake");
            try
            {
                BlitPreservingTarget(null, _current, _material);
            }
            finally
            {
                UnityEngine.Profiling.Profiler.EndSample();
            }

            if (!_ready)
            {
                BlitPreservingTarget(_current, _previous, null);
                _previousRect = _rect;
            }

            Shader.SetGlobalTexture(CurrentTexture, _current);
            Shader.SetGlobalTexture(PreviousTexture, _previous);
            Shader.SetGlobalVector(CurrentRect, _rect);
            Shader.SetGlobalVector(PreviousRect, _previousRect);
            _lastBakeTime = Time.time;
            _ready = true;
        }

        Shader.SetGlobalFloat(Blend, Mathf.Clamp01((Time.time - _lastBakeTime) / interval));
        Shader.SetGlobalFloat(Enabled, 1f);
    }

    private static RenderTexture CreateTexture(int width, int height, string label)
    {
        RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8)
            ? RenderTextureFormat.R8 : RenderTextureFormat.ARGB32;
        var texture = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear)
        {
            name = label,
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            autoGenerateMips = false,
            antiAliasing = 1
        };
        if (!texture.Create())
        {
            Dispose(texture);
            throw new System.InvalidOperationException("Cloud shadow render texture allocation failed. Shadows disabled.");
        }
        return texture;
    }

    private static void BlitPreservingTarget(Texture source, RenderTexture target, Material material)
    {
        RenderTexture previous = RenderTexture.active;
        try
        {
            if (material == null)
                Graphics.Blit(source, target);
            else
                Graphics.Blit(source, target, material, 0);
        }
        finally
        {
            RenderTexture.active = previous;
        }
    }

    private void OnDisable()
    {
        if (_instance == this)
        {
            Shader.SetGlobalFloat(Enabled, 0f);
            Shader.SetGlobalTexture(CurrentTexture, Texture2D.blackTexture);
            Shader.SetGlobalTexture(PreviousTexture, Texture2D.blackTexture);
            _instance = null;
        }

        ReleaseTextures();
        Dispose(_material);
        _material = null;
        _ready = false;
    }

    private void ReleaseTextures()
    {
        if (_current != null)
            _current.Release();
        if (_previous != null)
            _previous.Release();
        Dispose(_current);
        Dispose(_previous);
        _current = null;
        _previous = null;
    }

    private static void Dispose(Object resource)
    {
        if (resource == null)
            return;
        if (Application.isPlaying)
            Destroy(resource);
        else
            DestroyImmediate(resource);
    }
}
