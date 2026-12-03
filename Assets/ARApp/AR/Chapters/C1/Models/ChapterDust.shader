Shader "ARApp/Chapter1/Glowing Dust"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float3 position : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float2 radial : TEXCOORD0; float energy : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                float3 center = TransformObjectToWorld(float3(0, 0, 0));
                float radius = length(mul((float3x3)GetObjectToWorldMatrix(), float3(1, 0, 0)));
                float4 clip = TransformWorldToHClip(center);
                float pixelHeight = max(clip.w, .0001) * 2 / (UNITY_MATRIX_P._m11 * _ScaledScreenParams.y);
                float core = max(radius, abs(pixelHeight) * .6);
                o.radial = v.position.xy * 12;
                clip.xy += o.radial * core * float2(UNITY_MATRIX_P._m00, UNITY_MATRIX_P._m11);
                o.position = clip;
                o.energy = saturate(radius * radius / (core * core));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float d = dot(i.radial, i.radial);
                float glow = exp(-2 * d) + .025 * exp(-.17 * d);
                return half4(float3(1, .82, .5) * (12 * glow * i.energy), 0);
            }
            ENDHLSL
        }
    }
}
