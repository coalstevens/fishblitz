using UnityEngine;

[RequireComponent(typeof(SpriteRenderer))]
public class SpriteSubdivider : MonoBehaviour
{
    [SerializeField] private int _horizontalSegments = 4;
    [SerializeField] private int _verticalSegments = 4;
    [SerializeField] private bool _cloneSprite = true;
    [SerializeField] private bool _setGrassWindBounds;
    private static readonly int GrassBoundsId = Shader.PropertyToID("_GrassSpriteBounds");
    private static readonly int GrassUVRectId = Shader.PropertyToID("_GrassSpriteUVRect");
    private static readonly int GrassInteractionBaseId = Shader.PropertyToID("_GrassInteractionBase");
    private MaterialPropertyBlock _properties;

    private SpriteRenderer _spriteRenderer;
    private Sprite _originalSprite;
    private Sprite _overrideSprite;

    private void Awake()
    {
        _spriteRenderer = GetComponent<SpriteRenderer>();
    }

    private void Start()
    {
        Regenerate();
    }

    public void Regenerate()
    {
        if (_spriteRenderer == null)
            _spriteRenderer = GetComponent<SpriteRenderer>();

        if (TryGetComponent<SelectRandomSprite>(out var selector)) selector.EnsureSelected();
        var currentSprite = _spriteRenderer.sprite;
        if (currentSprite == null)
            return;

        if (_cloneSprite)
        {
            if (_overrideSprite == null || (currentSprite != _overrideSprite && currentSprite != _originalSprite))
            {
                ReleaseOverride();

                _originalSprite = currentSprite;
                _overrideSprite = Instantiate(currentSprite);
            }
            _spriteRenderer.sprite = _overrideSprite;
            BuildAndOverride(_overrideSprite);
        }
        else
        {
            BuildAndOverride(currentSprite);
        }

        if (_setGrassWindBounds)
        {
            var source = _cloneSprite ? _originalSprite : currentSprite;
            var rect = source.rect;
            var pivot = source.pivot;
            float ppu = source.pixelsPerUnit;
            _properties ??= new MaterialPropertyBlock();
            _spriteRenderer.GetPropertyBlock(_properties);
            _properties.SetVector(GrassBoundsId, new Vector4(-pivot.x / ppu, -pivot.y / ppu,
                rect.width / ppu, rect.height / ppu));
            // Texture UVs survive SpriteRenderer batching; object-space positions may not.
            Vector2 minUV = Vector2.one, maxUV = Vector2.zero;
            foreach (var uv in source.uv)
            {
                minUV = Vector2.Min(minUV, uv);
                maxUV = Vector2.Max(maxUV, uv);
            }
            _properties.SetVector(GrassUVRectId, new Vector4(minUV.x, minUV.y,
                maxUV.x - minUV.x, maxUV.y - minUV.y));
            // Decorative grass is stationary. Regenerate after moving/scaling a clump.
            var localBase = new Vector3((rect.width * 0.5f - pivot.x) / ppu, -pivot.y / ppu, 0f);
            if (_spriteRenderer.flipX) localBase.x = -localBase.x;
            if (_spriteRenderer.flipY) localBase.y = -localBase.y;
            var worldBase = transform.TransformPoint(localBase);
            float worldHeight = transform.TransformVector(Vector3.up * (rect.height / ppu)).magnitude;
            _properties.SetVector(GrassInteractionBaseId,
                new Vector4(worldBase.x, worldBase.y, worldBase.z, worldHeight));
            _spriteRenderer.SetPropertyBlock(_properties);
        }
    }

    private void BuildAndOverride(Sprite sprite)
    {
        var rect = sprite.rect;

        int hSegs = Mathf.Clamp(_horizontalSegments, 1, 128);
        int vSegs = Mathf.Clamp(_verticalSegments, 1, 128);
        int vertCount = (hSegs + 1) * (vSegs + 1);
        int triCount = hSegs * vSegs * 6;

        var vertices = new Vector2[vertCount];
        var triangles = new ushort[triCount];

        for (int row = 0; row <= vSegs; row++)
        {
            float t = (float)row / vSegs;

            for (int col = 0; col <= hSegs; col++)
            {
                float s = (float)col / hSegs;

                int idx = row * (hSegs + 1) + col;
                vertices[idx] = new Vector2(s * rect.width, t * rect.height);
            }
        }

        int triIdx = 0;
        for (int row = 0; row < vSegs; row++)
        {
            for (int col = 0; col < hSegs; col++)
            {
                ushort bl = (ushort)(row * (hSegs + 1) + col);
                ushort tl = (ushort)((row + 1) * (hSegs + 1) + col);
                ushort tr = (ushort)((row + 1) * (hSegs + 1) + col + 1);
                ushort br = (ushort)(row * (hSegs + 1) + col + 1);

                triangles[triIdx++] = bl;
                triangles[triIdx++] = tl;
                triangles[triIdx++] = tr;

                triangles[triIdx++] = bl;
                triangles[triIdx++] = tr;
                triangles[triIdx++] = br;
            }
        }

        sprite.OverrideGeometry(vertices, triangles);
    }

    private void ReleaseOverride()
    {
        if (_overrideSprite == null || _overrideSprite == _originalSprite) return;
        if (Application.isPlaying) Destroy(_overrideSprite);
        else DestroyImmediate(_overrideSprite);
        _overrideSprite = null;
    }

    private void OnDestroy() => ReleaseOverride();
}
