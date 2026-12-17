#ifndef FISHBLITZ_BORDER_FOREST_INCLUDED
#define FISHBLITZ_BORDER_FOREST_INCLUDED

#ifdef BORDER_FOREST_BAKE
sampler2D _ForestMask, _LarchTex, _SpruceTex;
float4 _ForestMaskRect, _ForestSettings, _ForestDepths;
float4 _LarchUV, _LarchAxes, _LarchBounds;
float4 _SpruceUV, _SpruceAxes, _SpruceBounds;
float4 _ForestBlue, _ForestDarkness;
// X: integer placement row, Y: exact CPU root world Y, Z: 0 underfill / 1 trees.
float4 _ForestBakeRow;

float2 ForestHash(float2 p)
{
    float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.xx + q.yz) * q.zy);
}

float2 ForestMask(float2 p)
{
    float2 uv = (p - _ForestMaskRect.xy) / _ForestMaskRect.zw;
    if (any(uv < 0.0) || any(uv >= 1.0)) return 0.0;
    return tex2Dlod(_ForestMask, float4(uv, 0.0, 0.0)).rg;
}

float3 ForestColour(float3 original, float depth)
{
    // Keep the natural-colour fringe narrow: finish dimming/desaturating
    // within the first 35% of the interval, without moving the far blue/dark fade.
    float mutedEnd = lerp(_ForestDepths.x, _ForestDepths.y, 0.35);
    float muted = smoothstep(_ForestDepths.x, mutedEnd, depth);
    float blue = smoothstep(_ForestDepths.x + 0.5, _ForestDepths.y + 1.0, depth);
    float darkness = smoothstep(_ForestDepths.y, _ForestDepths.z, depth);
    float luminance = dot(original, float3(0.2126, 0.7152, 0.0722));
    float3 colour = lerp(original, luminance.xxx, muted * 0.45) * lerp(1.0, 0.72, muted);
    colour = lerp(colour, _ForestBlue.rgb * (0.35 + luminance * 1.4), blue);
    return lerp(colour, _ForestDarkness.rgb, darkness);
}

float4 ForestSampleTree(float2 local, bool spruce)
{
    float4 bounds = spruce ? _SpruceBounds : _LarchBounds;
    float2 normalized = (local - bounds.xy) / bounds.zw;
    if (any(normalized < 0.0) || any(normalized >= 1.0)) return 0.0;
    float4 axes = spruce ? _SpruceAxes : _LarchAxes;
    float2 origin = spruce ? _SpruceUV.xy : _LarchUV.xy;
    float2 uv = origin + local.x * axes.xy + local.y * axes.zw;
    // Explicit LOD: candidate loops contain divergent branches. Source sprites
    // have point filtering and no mips; no derivatives or CPU-readable copy needed.
    return spruce ? tex2Dlod(_SpruceTex, float4(uv, 0.0, 0.0)) : tex2Dlod(_LarchTex, float4(uv, 0.0, 0.0));
}

float4 BorderForestBake(float2 position)
{
    // Pixel centres remain aligned across all cache chunks.
    position = (floor(position * 32.0) + 0.5) / 32.0;
    float spacing = _ForestSettings.x;
    if (_ForestBakeRow.z < 0.5)
    {
        float2 ground = ForestMask(position);
        float depth = ground.y * _ForestSettings.w;
        float backgroundAlpha = ground.x * smoothstep(_ForestDepths.x, _ForestDepths.y, depth);
        return float4(ForestColour(_ForestDarkness.rgb * 2.0, depth), backgroundAlpha);
    }
    float alpha = 0.0;
    float3 colour = 0.0;

    float minExtent = min(_LarchBounds.x, _SpruceBounds.x) * 1.1;
    float maxExtent = max(_LarchBounds.x + _LarchBounds.z, _SpruceBounds.x + _SpruceBounds.z) * 1.1;
    float jitter = spacing * 0.22;
    int first = (int)floor((position.x - maxExtent - jitter) / spacing);
    int last = (int)floor((position.x - minExtent + jitter) / spacing);
    // Bake exactly one full-canopy row. Unity interleaves these row renderers
    // with gameplay sprites using root-Y sorting; never flatten rows together.
    int y = (int)_ForestBakeRow.x;
    [loop] for (int x = first; x <= last; ++x)
    {
        float2 random = ForestHash(float2(x, y) + _ForestSettings.z);
        float2 root = float2(x * spacing + (random.x - 0.5) * jitter * 2.0, _ForestBakeRow.y);
        float2 mask = ForestMask(root);
        if (mask.x < 0.5) continue;
        bool spruce = random.y < _ForestSettings.y;
        float scale = lerp(0.9, 1.1, ForestHash(float2(x, y) + 91.7 + _ForestSettings.z).x);
        float4 tree = ForestSampleTree((position - root) / scale, spruce);
        if (tree.a <= 0.0) continue;
        float3 tinted = ForestColour(tree.rgb, mask.y * _ForestSettings.w);
        colour = tinted * tree.a + colour * (1.0 - tree.a);
        alpha = tree.a + alpha * (1.0 - tree.a);
    }
    // Cache stores straight alpha for the Sprite Unlit graph's normal blending.
    return float4(alpha > 0.0001 ? colour / alpha : 0.0, alpha);
}
#else
TEXTURE2D(_BorderForestCache);
SAMPLER(sampler_BorderForestCache);
float4 _BorderForestCacheRect;

void BorderForest_float(float3 WorldPosition, out float3 Color, out float Alpha)
{
    Color = 0.0;
    Alpha = 0.0;
    if (any(_BorderForestCacheRect.zw <= 0.0)) return;
    float2 uv = (WorldPosition.xy - _BorderForestCacheRect.xy) / _BorderForestCacheRect.zw;
    if (any(uv < 0.0) || any(uv > 1.0)) return;
    float4 cached = SAMPLE_TEXTURE2D(_BorderForestCache, sampler_BorderForestCache, uv);
    Color = cached.rgb;
    Alpha = cached.a;
}
#endif
#endif
