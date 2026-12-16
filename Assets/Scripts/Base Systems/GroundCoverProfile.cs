using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[CreateAssetMenu(fileName = "GroundCover", menuName = "Spawning/Ground Cover Profile")]
public class GroundCoverProfile : ScriptableObject
{
    [Tooltip("Lower values generate first and claim cells before later profiles.")]
    public int Priority;
    public TileBase Tile;
    public List<TileBase> ValidTerrain = new();
    public const int PixelsPerUnit = 32;
    [Tooltip("Whole artwork pixels between clumps; applied on scene entry. Sprites keep their original scale.")]
    [Range(8, 32)] public int SpacingPixels = 16;
    public float SpacingUnits => Mathf.Clamp(SpacingPixels, 8, 32) / (float)PixelsPerUnit;
    [Min(0.001f)] public float NoiseScale = 0.18f;
    [Range(0f, 1f)] public float PatchThreshold = 0.48f;
    public int SeedOffset = 137;
    [Tooltip("Extra grass-grid cells checked around each clump. Physical clearance changes with spacing.")]
    [Min(0)] public int ObstacleClearance = 0;
    public string SortingLayer = "Main";
    public int SortingOrder;
}
