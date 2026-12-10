Shader "Hidden/Fishblitz/CloudShadowBake"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #define CLOUDS_BAKE_PASS
            #include "Clouds.hlsl"

            float4 _CloudShadowBakeRect;
            float _CloudShadowBakeTime;

            float4 frag(v2f_img input) : SV_Target
            {
                float2 position = _CloudShadowBakeRect.xy + input.uv * _CloudShadowBakeRect.zw;
                float3 color;
                float alpha;
                CloudShadowsProcedural_float(float3(position, 0.0), _CloudShadowBakeTime, color, alpha);
                return float4(alpha, 0.0, 0.0, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
