Shader "ARApp/Chapter1/Page Shadows"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; half3 normal : TEXCOORD1; };
            Varyings Vert(float3 position : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.normal = TransformObjectToWorldNormal(normal);
                o.position = TransformWorldToHClip(o.world);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float incoming = .18; // Unshadowed world illumination.
                float blocked = 0;
                uint lightCount = (uint)GetAdditionalLightsCount();
                for (uint index = 0; index < lightCount; ++index)
                {
                    Light lamp = GetAdditionalLight(index, i.world, half4(1, 1, 1, 1));
                    float power = Luminance(lamp.color) * lamp.distanceAttenuation * saturate(dot(i.normal, lamp.direction));
                    incoming += power;
                    blocked += power * (1 - lamp.shadowAttenuation);
                }
                return half4(0, 0, 0, saturate(blocked / incoming));
            }
            ENDHLSL
        }
    }
}
