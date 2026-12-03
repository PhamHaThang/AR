Shader "ARApp/Chapter1/Light Shaft"
{
    Properties
    {
        _Tint ("Light color", Color) = (1, .926, .786, .09)
        _RayWeight ("Animated brightness", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            half _RayWeight;
            CBUFFER_END
            struct Varyings { float4 position : SV_POSITION; float distanceAlongRay : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 world : TEXCOORD2; };
            Varyings Vert(float3 position : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.position = TransformWorldToHClip(o.world);
                o.normalWS = TransformObjectToWorldNormal(normal);
                o.distanceAlongRay = -position.z;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half edge = abs(dot(normalize(i.normalWS), GetWorldSpaceNormalizeViewDir(i.world)));
                half fade = smoothstep(0, .5, i.distanceAlongRay) * (1 - smoothstep(.55, 1, i.distanceAlongRay));
                return half4(1.2 * _Tint.rgb, _Tint.a * _RayWeight * edge * edge * fade);
            }
            ENDHLSL
        }
    }
}
