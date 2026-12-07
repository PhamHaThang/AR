Shader "ARApp/Chapter2/DioramaClipLit"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _ShadowTint ("Cel Shadow Tint", Color) = (0.663, 0.774, 0.862, 1)
        _SunTint ("Lit Sun Tint", Color) = (1.0, 0.99, 0.95, 1)
        _TopColor ("Top Moss / Crown Color", Color) = (0.59, 0.77, 0.29, 1)
        _TopStrength ("Top Blend Strength", Range(0, 1)) = 0
        _GrassTipGrad ("Grass UV2 Tip Gradient", Range(0, 1)) = 0
        _Desaturate ("Doldrums Desaturation", Range(0, 1)) = 0
        _FogColor ("Cel Haze Color", Color) = (0.718, 0.817, 1.0, 1)
        _FogAmount ("Cel Haze Strength", Range(0, 1)) = 0.28
        _UseClip ("Clip To Page Bounds", Float) = 1
        _ClipCenter ("Clip Center", Vector) = (0, 0, 0, 0)
        _ClipRight ("Clip Right", Vector) = (1, 0, 0, 0)
        _ClipForward ("Clip Forward", Vector) = (0, 0, 1, 0)
        _ClipHalfSize ("Clip Half Size (X, Z, FarFade, EdgeFade)", Vector) = (0.109, 0.1335, 0.045, 0.008)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _ShadowTint;
                half4 _SunTint;
                half4 _TopColor;
                half _TopStrength;
                half _GrassTipGrad;
                half _Desaturate;
                half4 _FogColor;
                half _FogAmount;
                half _UseClip;
                float4 _ClipCenter;
                float4 _ClipRight;
                float4 _ClipForward;
                float4 _ClipHalfSize;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float2 uv2 : TEXCOORD3;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs posInputs = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(v.normalOS);
                o.positionCS = posInputs.positionCS;
                o.worldPos = posInputs.positionWS;
                o.normalWS = normalize(normInputs.normalWS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.uv2 = v.uv2;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 rel = i.worldPos - _ClipCenter.xyz;
                float px = dot(rel, _ClipRight.xyz);
                float pz = dot(rel, _ClipForward.xyz);

                if (_UseClip > 0.5h)
                {
                    clip(_ClipHalfSize.x - abs(px));
                    clip(_ClipHalfSize.y - abs(pz));
                }

                half3 N = normalize(i.normalWS);
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;

                // Exact Blender Road_GrassBlade UV2.y gradient: darker lush base (0.84) -> sunlit tip (1.18)
                if (_GrassTipGrad > 0.5h)
                {
                    albedo *= lerp(0.84h, 1.18h, saturate(i.uv2.y));
                }

                // Exact Blender Prop_Rock mossy top & Prop_Bush sunlit crown (Normal.Y > 0.55)
                if (_TopStrength > 0.01h)
                {
                    half topMask = smoothstep(0.42h, 0.62h, N.y);
                    albedo = lerp(albedo, _TopColor.rgb, topMask * _TopStrength);
                }

                // Vùng Đờ Đẫn (Doldrums) sleepy cool-grey desaturation -> Rừng Xanh pure Blender vibrant colors
                if (_Desaturate > 0.001h)
                {
                    half lum = dot(albedo, half3(0.299h, 0.587h, 0.114h));
                    half3 dreary = half3(lum * 0.72h, lum * 0.78h, lum * 0.85h);
                    albedo = lerp(albedo, dreary, _Desaturate);
                }

                // Exact Blender EEVEE Cel Shading:
                // Diffuse -> ShaderToRGB -> ColorRamp(0.0 .. 0.33) with real URP soft shadows & ZERO hotspot blow-out!
                half litFactor = 0.0h;
                uint addCount = (uint)GetAdditionalLightsCount();
                if (addCount > 0)
                {
                    for (uint idx = 0; idx < addCount; ++idx)
                    {
                        Light lamp = GetAdditionalLight(idx, i.worldPos, half4(1, 1, 1, 1));
                        half inRange = step(0.001h, lamp.distanceAttenuation);
                        half ndotl = saturate(dot(N, lamp.direction));
                        half band = smoothstep(0.02h, 0.28h, ndotl * lamp.shadowAttenuation) * inRange;
                        litFactor = max(litFactor, band);
                    }
                }
                else
                {
                    float4 shadowCoord = TransformWorldToShadowCoord(i.worldPos);
                    Light mainLight = GetMainLight(shadowCoord);
                    half ndotl = saturate(dot(N, mainLight.direction));
                    litFactor = smoothstep(0.02h, 0.28h, ndotl * mainLight.shadowAttenuation);
                }

                // Exact Blender Mix(Multiply _ShadowTint) -> Mix(litAlbedo, litFactor)
                half3 shadowCol = albedo * _ShadowTint.rgb;
                half3 litCol = albedo * _SunTint.rgb;
                half3 col = lerp(shadowCol, litCol, litFactor);

                // Exact Blender Cel_Haze: soft dreamy sky-blue atmospheric perspective at the far edge of the page
                float farStart = _ClipHalfSize.y - max(0.005, _ClipHalfSize.z);
                float farMist = smoothstep(farStart, _ClipHalfSize.y, pz) * _FogAmount;
                col = lerp(col, _FogColor.rgb, farMist);

                return half4(col, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _ShadowTint;
                half4 _SunTint;
                half4 _TopColor;
                half _TopStrength;
                half _GrassTipGrad;
                half _Desaturate;
                half4 _FogColor;
                half _FogAmount;
                half _UseClip;
                float4 _ClipCenter;
                float4 _ClipRight;
                float4 _ClipForward;
                float4 _ClipHalfSize;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 worldPos : TEXCOORD0;
            };

            Varyings ShadowVert(Attributes v)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(v.normalOS);
                o.worldPos = posWS;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - posWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, lightDir));
                #if UNITY_REVERSED_Z
                    posCS.z = min(posCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    posCS.z = max(posCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = posCS;
                return o;
            }

            half4 ShadowFrag(Varyings i) : SV_Target
            {
                if (_UseClip > 0.5h)
                {
                    float3 rel = i.worldPos - _ClipCenter.xyz;
                    float px = dot(rel, _ClipRight.xyz);
                    float pz = dot(rel, _ClipForward.xyz);
                    clip(_ClipHalfSize.x - abs(px));
                    clip(_ClipHalfSize.y - abs(pz));
                }
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _ShadowTint;
                half4 _SunTint;
                half4 _TopColor;
                half _TopStrength;
                half _GrassTipGrad;
                half _Desaturate;
                half4 _FogColor;
                half _FogAmount;
                half _UseClip;
                float4 _ClipCenter;
                float4 _ClipRight;
                float4 _ClipForward;
                float4 _ClipHalfSize;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 worldPos : TEXCOORD0; };

            Varyings DepthVert(Attributes v)
            {
                Varyings o;
                o.worldPos = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.worldPos);
                return o;
            }

            half4 DepthFrag(Varyings i) : SV_Target
            {
                if (_UseClip > 0.5h)
                {
                    float3 rel = i.worldPos - _ClipCenter.xyz;
                    float px = dot(rel, _ClipRight.xyz);
                    float pz = dot(rel, _ClipForward.xyz);
                    clip(_ClipHalfSize.x - abs(px));
                    clip(_ClipHalfSize.y - abs(pz));
                }
                return 0;
            }
            ENDHLSL
        }
    }
}
