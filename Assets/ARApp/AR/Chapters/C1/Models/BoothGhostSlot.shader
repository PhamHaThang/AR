Shader "ARApp/Chapter1/Booth Ghost Slot"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.72, 0.92, 0.62, 0.24)
        _RimColor ("Rim Color", Color) = (1.0, 0.97, 0.84, 0.72)
        _RimPower ("Rim Power", Range(0.5, 6.0)) = 2.0
        _PulseSpeed ("Pulse Speed", Float) = 2.4
        _PulseAmount ("Pulse Amount", Range(0.0, 0.5)) = 0.14
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _RimColor;
            half _RimPower;
            half _PulseSpeed;
            half _PulseAmount;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
            };

            Varyings Vert(float3 position : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                o.worldPos = TransformObjectToWorld(position);
                o.position = TransformWorldToHClip(o.worldPos);
                o.normalWS = TransformObjectToWorldNormal(normal);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 v = normalize(GetWorldSpaceNormalizeViewDir(i.worldPos));
                half ndv = abs(dot(n, v));
                half fresnel = pow(saturate(1.0h - ndv), _RimPower);
                half pulse = 1.0h + sin(_Time.y * _PulseSpeed) * _PulseAmount;

                half3 rgb = lerp(_BaseColor.rgb, _RimColor.rgb, fresnel);
                half alpha = saturate((_BaseColor.a + _RimColor.a * fresnel * 0.85h) * pulse);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
