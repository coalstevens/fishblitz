Shader "Hidden/Fishblitz/BorderForestBake"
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
            #define BORDER_FOREST_BAKE
            #include "BorderForest.hlsl"
            float4 _ForestBakeRect;
            float4 frag(v2f_img input) : SV_Target
            {
                return BorderForestBake(_ForestBakeRect.xy + input.uv * _ForestBakeRect.zw);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
