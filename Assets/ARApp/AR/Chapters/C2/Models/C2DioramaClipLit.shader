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
        _TopSoftness ("Top Blend Softness (0=crisp, 1=soft)", Range(0, 1)) = 0
        _GrassTipGrad ("Grass UV2 Tip Gradient", Range(0, 1)) = 0
        _AmbientFloor ("Blender World Sky Floor", Range(0, 1)) = 0
        _CelSoftness ("Cel Ramp Width", Range(0.05, 0.9)) = 0.30
        _Desaturate ("Doldrums Desaturation", Range(0, 1)) = 0
        _DoldrumsTint ("Doldrums Color Tint", Color) = (0.72, 0.78, 0.85, 1)
        _FloraHide ("Hide Grass/Flowers in Doldrums", Range(0, 1)) = 0
        _FogColor ("Cel Haze Color", Color) = (0.718, 0.817, 1.0, 1)
        _FogNear ("Cel Haze Near Floor", Range(0, 1)) = 0.0
        _FogAmount ("Cel Haze Far Strength", Range(0, 1)) = 0.28
        _RimColor ("Storybook Rim Light Color", Color) = (1, 0.98, 0.90, 1)
        _RimStrength ("Rim Light Strength", Range(-1.5, 1.5)) = 0.0
        _RimPower ("Rim Light Power", Range(1, 6)) = 2.8
        _UseClip ("Clip To Page Bounds", Float) = 1
        _ClipCenter ("Clip Center", Vector) = (0, 0, 0, 0)
        _ClipRight ("Clip Right", Vector) = (1, 0, 0, 0)
        _ClipForward ("Clip Forward", Vector) = (0, 0, 1, 0)
        _ClipHalfSize ("Clip Half Size (X, Z, FarFade, EdgeFade)", Vector) = (0.109, 0.1335, 0.045, 0.008)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 2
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

            Cull [_Cull]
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
                half _TopSoftness;
                half _GrassTipGrad;
                half _AmbientFloor;
                half _CelSoftness;
                half _Desaturate;
                half4 _DoldrumsTint;
                half _FloraHide;
                half4 _FogColor;
                half _FogNear;
                half _FogAmount;
                half4 _RimColor;
                half _RimStrength;
                half _RimPower;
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
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                if (_FloraHide > 0.001h)
                {
                    float3 pageUp = normalize(cross(_ClipForward.xyz, _ClipRight.xyz));
                    posWS -= pageUp * (_FloraHide * 0.013);
                }
                VertexNormalInputs normInputs = GetVertexNormalInputs(v.normalOS);
                o.positionCS = TransformWorldToHClip(posWS);
                o.worldPos = posWS;
                o.normalWS = normalize(normInputs.normalWS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.uv2 = v.uv2;
                return o;
            }

            half4 Frag(Varyings i, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                if (_FloraHide > 0.96h)
                    clip(-1.0h);

                float3 rel = i.worldPos - _ClipCenter.xyz;
                float px = dot(rel, _ClipRight.xyz);
                float pz = dot(rel, _ClipForward.xyz);

                if (_UseClip > 0.5h)
                {
                    clip(_ClipHalfSize.x - abs(px));
                    clip(_ClipHalfSize.y - abs(pz));
                }

                half3 N = normalize(isFrontFace ? i.normalWS : -i.normalWS);
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;

                // Exact Blender Road_GrassBlade UV2.y gradient: darker lush base (0.84) -> sunlit tip (1.18)
                // Fades out in Vùng Đờ Đẫn (_Desaturate -> 1) so grass blends smoothly into the olive-grey ground
                if (_GrassTipGrad > 0.5h)
                {
                    half tipBoost = lerp(0.84h, 1.18h, saturate(i.uv2.y));
                    albedo *= lerp(tipBoost, 1.0h, _Desaturate * 0.85h);
                }

                // Exact Blender top moss / crown blend: soft wrap (0.15..0.90) for CayXoan, crisp (0.42..0.62) for Rocks/Bushes
                if (_TopStrength > 0.01h)
                {
                    half lo = lerp(0.42h, 0.15h, _TopSoftness);
                    half hi = lerp(0.62h, 0.90h, _TopSoftness);
                    half topMask = smoothstep(lo, hi, N.y);
                    albedo = lerp(albedo, _TopColor.rgb, topMask * _TopStrength);
                }

                // Vùng Đờ Đẫn (Chuong2_CayXoan.blend) misty olive-sage palette -> Rừng Xanh (Chuong2.blend) vibrant colors
                // Gentle painterly contrast stretch matches Blender's Road_Grass Map Range -> Color Ramp.001 mottling!
                if (_Desaturate > 0.001h)
                {
                    half lum = dot(albedo, half3(0.299h, 0.587h, 0.114h));
                    half painterlyLum = saturate((lum - 0.16h) * 1.45h + 0.16h);
                    half3 dreary = painterlyLum * _DoldrumsTint.rgb;
                    albedo = lerp(albedo, dreary, _Desaturate);
                }

                // Exact Blender EEVEE Cel Shading:
                // (Road_Sun Diffuse + World Sky ambient floor) -> ShaderToRGB -> ColorRamp(0.02 .. _CelSoftness)
                half celEnd = max(0.06h, _CelSoftness);
                half litFactor = 0.0h;
                uint addCount = (uint)GetAdditionalLightsCount();
                if (addCount > 0)
                {
                    for (uint idx = 0; idx < addCount; ++idx)
                    {
                        Light lamp = GetAdditionalLight(idx, i.worldPos, half4(1, 1, 1, 1));
                        half inRange = step(0.001h, lamp.distanceAttenuation);
                        half ndotl = saturate(dot(N, lamp.direction));
                        half illum = ndotl * lamp.shadowAttenuation + _AmbientFloor * (0.45h + 0.55h * saturate(N.y * 0.5h + 0.5h));
                        half band = smoothstep(0.02h, celEnd, illum) * inRange;
                        litFactor = max(litFactor, band);
                    }
                }
                else
                {
                    float4 shadowCoord = TransformWorldToShadowCoord(i.worldPos);
                    Light mainLight = GetMainLight(shadowCoord);
                    half ndotl = saturate(dot(N, mainLight.direction));
                    half illum = ndotl * mainLight.shadowAttenuation + _AmbientFloor * (0.45h + 0.55h * saturate(N.y * 0.5h + 0.5h));
                    litFactor = smoothstep(0.02h, celEnd, illum);
                }

                // Exact Blender Mix(Multiply _ShadowTint) -> Mix(litAlbedo, litFactor)
                half3 shadowCol = albedo * _ShadowTint.rgb;
                half3 litCol = albedo * _SunTint.rgb;
                half3 col = lerp(shadowCol, litCol, litFactor);

                // Storybook Fresnel rim highlight: positive glow OR subtle dark silhouette edge (negative _RimStrength)
                // so 3D letters pop crisply even on bright sunlit roads!
                if (abs(_RimStrength) > 0.005h)
                {
                    half3 V = normalize(GetWorldSpaceViewDir(i.worldPos));
                    half fresnel = pow(1.0h - saturate(dot(N, V)), max(1.0h, _RimPower));
                    if (_RimStrength > 0.0h)
                    {
                        half upMask = saturate(N.y * 0.45h + 0.65h);
                        col += _RimColor.rgb * (fresnel * upMask * _RimStrength);
                    }
                    else
                    {
                        col = lerp(col, col * _RimColor.rgb, saturate(fresnel * (-_RimStrength)));
                    }
                }

                // Balanced perspective atmospheric haze: razor-clear foreground/midground, natural smooth mist near horizon
                float depthT = saturate((pz + _ClipHalfSize.y) / max(0.005, _ClipHalfSize.y * 2.0));
                float hazeFactor = lerp(_FogNear, _FogAmount, pow(depthT, 1.85));
                col = lerp(col, _FogColor.rgb, saturate(hazeFactor));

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
            Cull [_Cull]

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
                half _TopSoftness;
                half _GrassTipGrad;
                half _AmbientFloor;
                half _CelSoftness;
                half _Desaturate;
                half4 _DoldrumsTint;
                half _FloraHide;
                half4 _FogColor;
                half _FogNear;
                half _FogAmount;
                half4 _RimColor;
                half _RimStrength;
                half _RimPower;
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
                if (_FloraHide > 0.96h)
                    clip(-1.0h);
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
            Cull [_Cull]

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
                half _TopSoftness;
                half _GrassTipGrad;
                half _AmbientFloor;
                half _CelSoftness;
                half _Desaturate;
                half4 _DoldrumsTint;
                half _FloraHide;
                half4 _FogColor;
                half _FogNear;
                half _FogAmount;
                half4 _RimColor;
                half _RimStrength;
                half _RimPower;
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
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                if (_FloraHide > 0.001h)
                {
                    float3 pageUp = normalize(cross(_ClipForward.xyz, _ClipRight.xyz));
                    posWS -= pageUp * (_FloraHide * 0.013);
                }
                o.worldPos = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                return o;
            }

            half4 DepthFrag(Varyings i) : SV_Target
            {
                if (_FloraHide > 0.96h)
                    clip(-1.0h);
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
