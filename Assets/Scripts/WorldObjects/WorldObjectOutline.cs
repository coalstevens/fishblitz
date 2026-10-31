using UnityEngine;
using UnityEngine.Assertions;

[DisallowMultipleComponent]
public class WorldObjectOutline : MonoBehaviour
{
    [SerializeField] private Material _outlineMaterial;
    [Tooltip("Only the object's visible sprites; exclude shadows and effects.")]
    [SerializeField] private SpriteRenderer[] _renderers;

    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int MainTexTexelSizeId = Shader.PropertyToID("_MainTex_TexelSize");

    private Material[] _originalMaterials;
    private MaterialPropertyBlock[] _originalProperties;
    private MaterialPropertyBlock _highlightProperties;
    private bool _isHighlighted;

    private void Awake()
    {
        Assert.IsNotNull(_outlineMaterial, "WorldObjectOutline requires an outline material.");
        Assert.IsTrue(_renderers != null && _renderers.Length > 0, "Assign sprites to outline.");
        _originalMaterials = new Material[_renderers.Length];
        _originalProperties = new MaterialPropertyBlock[_renderers.Length];
        _highlightProperties = new MaterialPropertyBlock();
        for (int i = 0; i < _renderers.Length; i++)
            _originalProperties[i] = new MaterialPropertyBlock();
        foreach (SpriteRenderer spriteRenderer in _renderers)
            Assert.IsNotNull(spriteRenderer, "An outline sprite is not assigned.");
    }

    public void SetHighlighted(bool highlighted)
    {
        if (_isHighlighted == highlighted || (highlighted && !isActiveAndEnabled))
            return;

        _isHighlighted = highlighted;
        for (int i = 0; i < _renderers.Length; i++)
        {
            SpriteRenderer spriteRenderer = _renderers[i];
            if (spriteRenderer == null)
                continue;

            if (highlighted)
            {
                // Capture on each activation, not at startup: other systems may
                // have changed the object's normal material in the meantime.
                _originalMaterials[i] = spriteRenderer.sharedMaterial;
                spriteRenderer.GetPropertyBlock(_originalProperties[i]);
                spriteRenderer.sharedMaterial = _outlineMaterial;

                // SpriteRenderer's automatic texture binding does not reliably
                // refresh texel size on material swaps. The outline graph uses
                // texture dimensions to calculate both its offsets and alpha.
                spriteRenderer.GetPropertyBlock(_highlightProperties);
                Sprite sprite = spriteRenderer.sprite;
                if (sprite != null)
                {
                    Texture2D texture = sprite.texture;
                    _highlightProperties.SetTexture(MainTexId, texture);
                    _highlightProperties.SetVector(MainTexTexelSizeId, new Vector4(
                        1f / texture.width, 1f / texture.height, texture.width, texture.height));
                }
                spriteRenderer.SetPropertyBlock(_highlightProperties);
            }
            else
            {
                spriteRenderer.sharedMaterial = _originalMaterials[i];
                spriteRenderer.SetPropertyBlock(_originalProperties[i].isEmpty ? null : _originalProperties[i]);
                _originalMaterials[i] = null;
                _originalProperties[i].Clear();
            }
        }
    }

    private void OnDisable()
    {
        SetHighlighted(false);
    }
}
