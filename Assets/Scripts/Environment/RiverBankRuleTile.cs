using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>One logical rule result selects the same authored variant for every rendered state.</summary>
[CreateAssetMenu(menuName = "Tilemaps/River Bank Rule Tile")]
public class RiverBankRuleTile : RuleTile
{
    [Serializable]
    public class Variant
    {
        public string Key;
        public Sprite Preview;
        public TileBase Grass;
        public TileBase Dirt;
        public Tile Water;
    }

    public List<Variant> Variants = new List<Variant>();
    private Dictionary<Sprite, Variant> _byPreview;

    public Variant Resolve(Sprite preview)
    {
        if (_byPreview == null)
        {
            _byPreview = new Dictionary<Sprite, Variant>();
            foreach (var variant in Variants)
            {
                if (variant.Preview == null || _byPreview.ContainsKey(variant.Preview))
                    throw new InvalidOperationException("RiverBank requires one distinct preview sprite per variant.");
                _byPreview.Add(variant.Preview, variant);
            }
        }
        if (preview == null || !_byPreview.TryGetValue(preview, out var result))
            throw new InvalidOperationException("Unmapped RiverBank rule result on " + name);
        return result;
    }

    public void InvalidateVariants() => _byPreview = null;
    private void OnValidate()
    {
        InvalidateVariants();
        UpdateNeighborPositions();
    }
}
