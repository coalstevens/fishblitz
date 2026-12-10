#ifndef FISHBLITZ_CLOUDS_INCLUDED
#define FISHBLITZ_CLOUDS_INCLUDED

// Ground plane: XY. Size/spacing/softness are world units; velocity is units/sec.
static const float CLOUDS_WIDTH = 25.0;
static const float CLOUDS_SPACING = 40.0;
static const float CLOUDS_PIXELS_PER_UNIT = 32.0;
static const float CLOUDS_OPACITY = 0.25;
static const float2 CLOUDS_VELOCITY = float2(0.35, 0.08);
static const float CLOUDS_SOFTNESS = 0.45;
// Warp/erosion are fractions of cloud width. Evolution is independent of drift.
static const float CLOUDS_WARP = 0.11;
static const float CLOUDS_EROSION = 0.065;
static const float CLOUDS_EVOLUTION = 0.025;

// Procedural code is compiled ONLY into the low-resolution bake shader.
// The visible Shader Graph cannot execute this work, even if the cache fails.
#ifdef CLOUDS_BAKE_PASS
float2 CloudsHash(float2 cell)
{
    float3 p = frac(float3(cell.xyx) * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yzx + 33.33);
    return frac((p.xx + p.yz) * p.zy);
}

// Hash already returns two channels: interpolate both together rather than
// evaluating separate noise fields for the X and Y warp.
float2 CloudsNoise2(float2 p)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float2 a = CloudsHash(cell);
    float2 b = CloudsHash(cell + float2(1.0, 0.0));
    float2 c = CloudsHash(cell + float2(0.0, 1.0));
    float2 d = CloudsHash(cell + float2(1.0, 1.0));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float2 CloudsFbm2(float2 p)
{
    float2 value = CloudsNoise2(p) * (2.0 / 3.0);
    p = float2(0.8 * p.x - 0.6 * p.y, 0.6 * p.x + 0.8 * p.y) * 2.03 + 17.1;
    return value + CloudsNoise2(p) * (1.0 / 3.0);
}

float CloudsSmoothUnion(float a, float b, float smoothing)
{
    float h = saturate(0.5 + 0.5 * (b - a) / smoothing);
    return lerp(b, a, h) - smoothing * h * (1.0 - h);
}

// Approximate ellipse distance: exact boundary, sufficient for silhouette unions.
float CloudsEllipse(float2 p, float2 center, float2 radius)
{
    return (length((p - center) / radius) - 1.0) * min(radius.x, radius.y);
}

float CloudsCoverage(float distance, float worldScale)
{
    return 1.0 - smoothstep(-CLOUDS_SOFTNESS, CLOUDS_SOFTNESS, distance * worldScale);
}

float CloudsMass(float2 p, float2 seed, float time, float worldScale)
{
    float2 random = CloudsHash(seed + 91.7);
    float2 offset = CloudsHash(seed + 31.2) * 137.0;
    float phase = random.x * 6.2831853;

    // Slow strain and shear, not just a rigid silhouette sliding across the map.
    float stretch = 1.0 + 0.18 * sin(time * 0.73 + phase);
    p.x /= stretch;
    p.y *= sqrt(stretch);
    p.x += p.y * 0.20 * sin(time * 0.51 + phase);

    // Conservative bounds in strained local space, including maximum warp,
    // erosion, smooth unions and penumbra. Reject BEFORE evaluating any noise.
    float padding = CLOUDS_SOFTNESS / worldScale;
    bool nearBody = abs(p.y) < 0.55 + padding && p.x > -0.72 - padding && p.x < 0.72 + padding;
    bool nearWisps = abs(p.y) < 0.43 + padding && p.x > -0.05 - padding && p.x < 1.05 + padding;
    [branch]
    if (!nearBody && !nearWisps)
        return 0.0;

    float2 flow = float2(time * 0.31, -time * 0.19);
    float2 warp = CloudsFbm2(p * 3.8 + offset + flow);
    float2 q = p + (warp - 0.5) * (2.0 * CLOUDS_WARP);

    // Uneven top-down masses: no privileged 'top dome' or flat underside.
    float distance = CloudsEllipse(q, float2(-0.04, 0.0), float2(0.34, 0.24));
    float lobe = CloudsEllipse(q, float2(-0.26, (random.y - 0.5) * 0.19),
        float2(0.18, 0.15));
    distance = CloudsSmoothUnion(distance, lobe, 0.045);
    lobe = CloudsEllipse(q, float2(0.24, (random.x - 0.5) * 0.27),
        float2(0.21, 0.16));
    distance = CloudsSmoothUnion(distance, lobe, 0.035);

    // Multi-scale erosion cuts irregular bays and narrow connections. Noise moves
    // at different speeds, letting necks form and dissolve rather than just wobble.
    float detail = CloudsFbm2(q * 14.0 + offset - flow * 1.7).x;
    distance += (detail - 0.48) * (2.0 * CLOUDS_EROSION);
    float coverage = CloudsCoverage(distance, worldScale);
    float density = lerp(0.68, 1.0, smoothstep(0.22, 0.75, warp.x));
    float shadow = coverage * density;

    // Two staggered downwind wisps. Each grows from the edge, pulls away, shrinks
    // and fades. Zero opacity at cycle boundaries prevents reset/teleport pops.
    [unroll]
    for (int fragment = 0; fragment < 2; fragment++)
    {
        float2 fragmentSeed = CloudsHash(seed + float2(fragment * 13.1, 71.9));
        float age = frac(time * 0.22 + fragmentSeed.x + float(fragment) * 0.5);
        float life = sin(age * 3.14159265);
        life *= life;
        float2 center = float2(0.25 + age * 0.48,
            (fragmentSeed.y - 0.5) * 0.32 + 0.035 * sin(time + phase));
        float radius = max(0.0001, lerp(0.055, 0.10, fragmentSeed.y) * sqrt(life));
        float fragmentDistance = CloudsEllipse(q, center, float2(radius * 1.35, radius * 0.65));
        fragmentDistance += (detail - 0.5) * 0.025 * life;
        float fragmentShadow = CloudsCoverage(fragmentDistance, worldScale) * life * 0.72;
        shadow = max(shadow, fragmentShadow);
    }

    return shadow;
}

void CloudShadowsProcedural_float(float3 WorldPosition, float SampleTime, out float3 Color, out float Alpha)
{
    // Sample the entire effect on the same world-aligned 32-pixels/unit grid.
    float pixelSize = 1.0 / CLOUDS_PIXELS_PER_UNIT;
    float2 position = (floor(WorldPosition.xy / pixelSize) + 0.5) * pixelSize;
    position -= CLOUDS_VELOCITY * SampleTime;
    float2 cell = floor(position / CLOUDS_SPACING);
    float shadow = 0.0;
    float time = SampleTime * CLOUDS_EVOLUTION;
    float2 wind = CLOUDS_VELOCITY / max(length(CLOUDS_VELOCITY), 0.0001);
    // A zero drift setting still leaves a defined direction for shape evolution.
    if (dot(wind, wind) < 0.5)
        wind = float2(1.0, 0.0);

    // Denser placement needs a wider search for large clouds and their fragments.
    // Bounds rejection below avoids evaluating noise for distant candidates.
    [loop]
    for (int y = -3; y <= 3; y++)
    {
        [loop]
        for (int x = -3; x <= 3; x++)
        {
            float2 id = cell + float2(x, y);
            float2 random = CloudsHash(id);
            float2 variation = CloudsHash(id + float2(41.3, 73.9));
            float2 center = (id + 0.5) * CLOUDS_SPACING;
            center += (random - 0.5) * CLOUDS_SPACING * 0.55;

            // Nominal width 10–45 units, mean ~25, before deformation/fragments.
            float width = CLOUDS_WIDTH * lerp(0.4, 1.8, pow(variation.x, 1.3));
            float2 worldDelta = position - center;
            float support = width * 1.2 + CLOUDS_SOFTNESS;
            [branch]
            if (dot(worldDelta, worldDelta) > support * support)
                continue;
            float2 delta = worldDelta / width;
            float2 p = float2(dot(delta, wind), dot(delta, float2(-wind.y, wind.x)));
            float aspect = lerp(0.65, 1.15, random.y);
            p.y /= aspect;
            // Cheap oriented bounds also avoid per-cloud strain/trigonometry
            // for candidates that passed the deliberately loose circular test.
            float padding = CLOUDS_SOFTNESS / (width * min(1.0, aspect));
            [branch]
            if (abs(p.y) > 0.64 + padding || p.x < -1.0 - padding || p.x > 1.40 + padding)
                continue;
            float cloud = CloudsMass(p, id, time, width * min(1.0, aspect));
            // No dark seams or stacked opacity where footprints overlap.
            shadow = max(shadow, cloud);
        }
    }

    Color = float3(0.0, 0.0, 0.0);
    Alpha = saturate(shadow) * CLOUDS_OPACITY;
}

#endif // CLOUDS_BAKE_PASS

#ifndef CLOUDS_BAKE_PASS
// Global cache: one CloudShadowCache owns these for the active cloud overlay.
TEXTURE2D(_CloudShadowCacheCurrent);
SAMPLER(sampler_CloudShadowCacheCurrent);
TEXTURE2D(_CloudShadowCachePrevious);
SAMPLER(sampler_CloudShadowCachePrevious);
float4 _CloudShadowCacheRect;
float4 _CloudShadowCachePreviousRect;
float _CloudShadowCacheEnabled;
float _CloudShadowCacheBlend;

void CloudShadows_float(float3 WorldPosition, out float3 Color, out float Alpha)
{
    Color = float3(0.0, 0.0, 0.0);
    Alpha = 0.0;
    // Missing/failed caches hide shadows, never fall back to procedural rendering.
    [branch]
    if (_CloudShadowCacheEnabled > 0.5)
    {
        float2 position = (floor(WorldPosition.xy * CLOUDS_PIXELS_PER_UNIT) + 0.5)
            / CLOUDS_PIXELS_PER_UNIT;
        float2 uv = (position - _CloudShadowCacheRect.xy) / _CloudShadowCacheRect.zw;
        float2 previousUV = (position - _CloudShadowCachePreviousRect.xy)
            / _CloudShadowCachePreviousRect.zw;
        float current = SAMPLE_TEXTURE2D_LOD(_CloudShadowCacheCurrent,
            sampler_CloudShadowCacheCurrent, uv, 0).r;
        float previous = SAMPLE_TEXTURE2D_LOD(_CloudShadowCachePrevious,
            sampler_CloudShadowCachePrevious, previousUV, 0).r;
        bool inside = all(uv >= 0.0) && all(uv <= 1.0);
        bool previousInside = all(previousUV >= 0.0) && all(previousUV <= 1.0);
        Alpha = inside ? lerp(previous, current, previousInside ? _CloudShadowCacheBlend : 1.0) : 0.0;
    }
}

void CloudShadows_half(float3 WorldPosition, out half3 Color, out half Alpha)
{
    float3 color;
    float alpha;
    CloudShadows_float(WorldPosition, color, alpha);
    Color = (half3)color;
    Alpha = (half)alpha;
}
#endif // CLOUDS_BAKE_PASS

#endif
