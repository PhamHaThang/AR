Shader "RungChuongVang/ARGuideHandFade"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.95, 0.94, 0.98, 1)
        _ShadowColor ("Soft Shadow Tint", Color) = (0.74, 0.77, 0.86, 1)
        _RimColor ("Fresnel Rim Color", Color) = (1.0, 0.99, 0.96, 1)
        _RimPower ("Rim Power", Range(1.0, 6.0)) = 2.8
        _RimStrength ("Rim Strength", Range(0.0, 1.0)) = 0.32
        _SpecStrength ("Specular Strength", Range(0.0, 1.0)) = 0.28
        _Gloss ("Glossiness", Range(4.0, 96.0)) = 32.0
        _HandAlpha ("Hand Alpha", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+15"
            "RenderPipeline" = "UniversalPipeline"
        }

        // Pass 1: Depth-only prepass so back fingers NEVER show through front fingers while fading!
        Pass
        {
            Name "HandDepthPrepass"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ColorMask 0
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowColor;
                half4 _RimColor;
                half _RimPower;
                half _RimStrength;
                half _SpecStrength;
                half _Gloss;
                half _HandAlpha;
            CBUFFER_END

            Varyings vertDepth(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 fragDepth(Varyings IN) : SV_Target
            {
                clip(_HandAlpha - 0.004h);
                return 0;
            }
            ENDHLSL
        }

        // Pass 2: Soft glossy porcelain shading with clean alpha fade (ZTest LEqual against Pass 1 depth!)
        Pass
        {
            Name "HandForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowColor;
                half4 _RimColor;
                half _RimPower;
                half _RimStrength;
                half _SpecStrength;
                half _Gloss;
                half _HandAlpha;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                clip(_HandAlpha - 0.004h);

                half3 N = normalize(IN.normalWS);
                half3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

                // Soft camera-assisted key light + main scene light so the hand stays cheerful & readable
                // both near the bright diorama center AND at the lower cardboard box!
                Light mainLight = GetMainLight();
                half3 Lscene = normalize(mainLight.direction);
                half3 Lcam = normalize(V + half3(0.28h, 0.55h, 0.15h));

                half ndlScene = saturate(dot(N, Lscene) * 0.5h + 0.5h);
                half ndlCam   = saturate(dot(N, Lcam)   * 0.55h + 0.45h);
                half diffuse  = lerp(ndlScene, ndlCam, 0.52h);
                diffuse = smoothstep(0.08h, 0.96h, diffuse);

                half3 albedo = lerp(_ShadowColor.rgb, _BaseColor.rgb, diffuse);

                // Clean porcelain specular highlight
                half3 H = normalize(Lcam + V);
                half spec = pow(saturate(dot(N, H)), _Gloss) * _SpecStrength;

                // Subtle Fresnel rim for instant legibility over dark or colorful book backgrounds
                half rim = pow(1.0h - saturate(dot(N, V)), _RimPower) * _RimStrength;

                half3 finalRgb = albedo + _RimColor.rgb * (spec + rim);
                return half4(finalRgb, saturate(_HandAlpha));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
