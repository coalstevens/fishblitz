using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>RiverBank-owned topology. No sprite references or dependencies on older water artwork.</summary>
internal static class RiverBankRuleDefinitions
{
    internal sealed class Definition
    {
        public RuleTile.TilingRule Rule;
        public string[] VariantKeys;

        public RuleTile.TilingRule Bind(IReadOnlyDictionary<string, RiverBankRuleTile.Variant> variants)
        {
            var result = Rule.Clone();
            result.m_Id = Rule.m_Id; // Native Clone does not preserve editor rule IDs.
            result.m_Sprites = VariantKeys.Select(key => variants[key].Preview).ToArray();
            result.m_ColliderType = Tile.ColliderType.None;
            return result;
        }
    }

    // Capture authoring before reimporting sprites; retain ordering, repetitions, noise and transform settings.
    internal static List<Definition> Capture(RiverBankRuleTile tile)
    {
        var keys = tile.Variants.ToDictionary(v => v.Preview, v => v.Key);
        return tile.m_TilingRules.Select(original => {
            var rule = original.Clone();
            rule.m_Id = original.m_Id;
            var variants = original.m_Sprites.Select(sprite => {
                if (sprite == null || !keys.TryGetValue(sprite, out var key))
                    throw new InvalidOperationException("RiverBank rule references an unmapped preview sprite.");
                return key;
            }).ToArray();
            rule.m_Sprites = Array.Empty<Sprite>();
            return new Definition {Rule = rule, VariantKeys = variants};
        }).ToList();
    }

    // Frozen from the working RiverBank rules, not reconstructed from legacy sprite names/rectangles.
    // Conditions: source-grid dx,dy:1 = occupied; :2 = empty. Keys are RiverBank sheet column_row.
    // Existing RiverBank Rules assets remain authoritative; these defaults seed a missing asset only.
    internal static List<Definition> Defaults() => new List<Definition>
    {
        Define("0,1:2 1,0:2 0,-1:2 -1,0:2 -1,1:2 1,1:2 1,-1:2 -1,-1:2", "1_1"),
        Define("0,1:2 1,0:1 0,-1:1 -1,0:2 -1,1:2 1,1:2 1,-1:1 -1,-1:1", "9_0"),
        Define("0,1:2 1,0:2 0,-1:1 -1,0:1 -1,1:2 1,1:2 1,-1:1 -1,-1:1", "10_0"),
        Define("0,1:2 1,0:1 0,-1:1 -1,0:2 -1,1:2 1,1:1 1,-1:1 -1,-1:2", "8_1"),
        Define("0,1:1 1,0:1 0,-1:1 -1,0:1 -1,1:2 1,1:1 1,-1:1 -1,-1:1 0,2:2 -2,0:2", "9_1"),
        Define("0,1:1 1,0:1 0,-1:1 -1,0:1 -1,1:1 1,1:2 1,-1:1 -1,-1:1 0,2:2 2,0:2", "10_1"),
        Define("0,1:2 1,0:2 0,-1:1 -1,0:1 -1,1:1 1,1:2 1,-1:2 -1,-1:1", "11_1"),
        Define("0,1:1 1,0:1 0,-1:2 -1,0:2 -1,1:2 1,1:1 1,-1:1 -1,-1:2", "8_2"),
        Define("0,1:1 1,0:1 0,-1:1 -1,0:1 -1,1:1 1,1:1 1,-1:1 -1,-1:2 0,-2:2 -2,0:2", "9_2"),
        Define("0,1:1 1,0:1 0,-1:1 -1,0:1 -1,1:1 1,1:1 1,-1:2 -1,-1:1 0,-2:2 2,0:2", "10_2"),
        Define("0,1:1 1,0:2 0,-1:2 -1,0:1 -1,1:1 1,1:2 1,-1:2 -1,-1:1", "11_2"),
        Define("0,1:1 1,0:1 0,-1:2 -1,0:2 -1,1:1 1,1:1 1,-1:2 -1,-1:2", "9_3"),
        Define("0,1:1 1,0:2 0,-1:2 -1,0:1 -1,1:1 1,1:1 1,-1:2 -1,-1:2", "10_3"),
        Define("1,-1:2 0,-1:1 -1,-1:1 -1,0:1 -1,1:1 0,1:1 1,1:1 1,0:1", "1_1"),
        Define("0,-1:2 1,0:1 -1,0:1 -1,1:1 1,1:1 0,1:1", "3_1 4_1"),
        Define("0,-1:1 1,-1:1 1,0:1 1,1:1 0,1:1 -1,0:1 -1,-1:1 -1,1:2", "2_2"),
        Define("-1,0:1 -1,-1:2 1,-1:1 0,-1:1 -1,1:1 0,1:1 1,1:1 1,0:1", "4_3"),
        Define("1,1:2 1,0:1 0,1:1 -1,1:1 -1,-1:1 0,-1:1 1,-1:1 -1,0:1", "3_4"),
        Define("0,1:1 -1,1:1 -1,0:1 -1,-1:1 0,-1:1 1,-1:1 1,0:1 1,1:1", "Interior"),
        Define("0,1:2 -1,0:1 1,0:1 -1,-1:1 1,-1:1 0,-1:1", "4_7"),
        Define("-1,0:1 0,1:2 1,1:2 1,0:2 0,-1:1 -1,-1:1", "5_2"),
        Define("1,0:2 0,1:1 0,-1:1 -1,-1:1 -1,1:1 -1,0:1", "1_6 5_3"),
        Define("-1,0:1 0,-1:2 1,-1:2 1,0:2 0,1:1 -1,1:1", "5_4"),
        Define("-1,1:2 0,1:2 -1,0:2 0,-1:1 1,0:1 1,-1:1", "6_4"),
        Define("0,1:1 -1,0:2 0,-1:2 1,0:1 -1,-1:2 1,1:1", "2_5"),
        Define("0,1:1 -1,0:2 0,-1:1 1,1:1 1,0:1 1,-1:1", "7_3 2_4")
    };

    private static Definition Define(string conditions, string variants)
    {
        var keys = variants.Split(' ');
        var rule = new RuleTile.TilingRule
        {
            m_Neighbors = new List<int>(),
            m_NeighborPositions = new List<Vector3Int>(),
            m_Sprites = Array.Empty<Sprite>(),
            m_PerlinScale = .5f,
            m_Output = keys.Length > 1 ? RuleTile.TilingRuleOutput.OutputSprite.Random : RuleTile.TilingRuleOutput.OutputSprite.Single,
            m_ColliderType = Tile.ColliderType.None
        };
        foreach (string condition in conditions.Split(' '))
        {
            var parts = condition.Split(':');
            var offset = parts[0].Split(',');
            rule.m_NeighborPositions.Add(new Vector3Int(int.Parse(offset[0]),int.Parse(offset[1]),0));
            rule.m_Neighbors.Add(int.Parse(parts[1]));
        }
        return new Definition {Rule = rule, VariantKeys = keys};
    }

    internal static Vector2Int Cell(string key)
    {
        var parts = key.Split('_');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int x) || !int.TryParse(parts[1], out int y) || x < 0 || y < 0)
            throw new InvalidOperationException("Invalid RiverBank source-grid key: " + key);
        return new Vector2Int(x,y);
    }
}
