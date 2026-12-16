#ifndef FISHBLITZ_GRASS_INTERACTION_INCLUDED
#define FISHBLITZ_GRASS_INTERACTION_INCLUDED

// XY: feet, Z: radius, W: temporally weighted strength. Not material properties.
// Keep count in sync with PlayerGrassInteraction.HistoryCount + 1.
float4 _GrassInteractionSamples[25];
float _GrassInteractionEnabled;

void GrassRootAnchor_float(float3 OriginalPosition, float3 DeformedPosition,
    float4 LocalUV, float4 InteractionBase, out float3 AnchoredPosition)
{
    float height = saturate(LocalUV.y);
    float weight = smoothstep(0.25, 1.0, height);
    float3 interaction = 0.0;
#ifndef SHADERGRAPH_PREVIEW
    // Per-renderer world base survives SpriteRenderer batching. W is clump height.
    float3 worldOffset = 0.0;
    if (_GrassInteractionEnabled > 0.5 && height > 0.25)
    {
        // Average signed bend targets, not player positions. Previously touched
        // grass recovers in place instead of following a delayed player proxy.
        [loop]
        for (int i = 0; i < 25; i++)
        {
            float4 influence = _GrassInteractionSamples[i];
            float2 delta = InteractionBase.xy - influence.xy;
            float proximity = 1.0 - smoothstep(0.0, max(influence.z, 0.0001), length(delta));
            float amount = proximity * influence.w * InteractionBase.w;
            float sideways = delta.x / sqrt(delta.x * delta.x + 0.04);
            worldOffset += float3(sideways, -0.15, 0.0) * amount;
        }
    }
    interaction = TransformWorldToObjectDir(worldOffset, false);
#endif
    // Apply the same final root mask to wind and interaction, including pinned rows.
    AnchoredPosition = height <= 0.25 ? OriginalPosition
        : lerp(OriginalPosition, DeformedPosition + interaction, weight);
}

#endif
