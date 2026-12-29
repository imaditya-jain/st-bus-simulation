// Roads, footpaths, concrete and tin: URP's physically based lighting with three things URP Lit does not do.
//   - normal maps without mesh tangents: the streamed road, barriers and bridges are built at run time without them, so
//     URP Lit had drawn their normal maps flat. The frame is worked out from the screen here.
//   - one mask map for metal (R), ambient occlusion (G), height (B) and smoothness (A); the wheel paths of a lane worn dark
//     and smooth, and slow changes over tens of metres, so a road does not repeat every seven.
//   - rain: the surface darkens and gets a film of water, puddles fill the low spots, drops ring in them, and the road
//     mirrors the vehicles, lamps and buildings (PlanarReflection) or, where that picture ends, the sky.
// The property names are URP Lit's, so a material can be moved between the two (GfxSetup does, if this shader fails).
// _STxxx are global values set each frame by WetWorld and PlanarReflection; all zero (the editor, the menu) is a dry day.
Shader "STBus/Surface"
{
    Properties
    {
        [MainTexture] _BaseMap ("Colour", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        [NoScaleOffset] [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        [NoScaleOffset] _MetallicGlossMap ("Mask: metal R, ambient G, height B, smooth A", 2D) = "white" {}
        _Metallic ("Metal (times the mask)", Range(0, 1)) = 0
        _Smoothness ("Smoothness (times the mask)", Range(0, 1)) = 0.2
        _OcclusionStrength ("Ambient occlusion", Range(0, 1)) = 1
        _WetDark ("Darker when wet", Range(0, 1)) = 0.42
        _WetFilm ("Smoothness when wet", Range(0, 1)) = 0.6
        _Puddles ("Puddles", Range(0, 1)) = 0
        _Vary ("Change over distance", Range(0, 1)) = 0
        _LaneUv ("Road: metres across one texture width (0 no lanes)", Float) = 0
        _Tracks ("Road: wheel paths", Range(0, 1)) = 0
        [HideInInspector] _Cull ("Cull", Float) = 2
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor;
        half _BumpScale;
        half _Metallic;
        half _Smoothness;
        half _OcclusionStrength;
        half _WetDark;
        half _WetFilm;
        half _Puddles;
        half _Vary;
        float _LaneUv;
        half _Tracks;
        float _Cull;
    CBUFFER_END
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);          SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);          SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);

            // ---- set for the whole world (WetWorld, PlanarReflection)
            TEXTURE2D(_STNoise);          SAMPLER(sampler_STNoise);        // four soft noises, tileable
            TEXTURE2D(_STRipple);         SAMPLER(sampler_STRipple);       // rings: how far through (R), which way (GB), when (A)
            TEXTURE2D(_STReflectTex);     SAMPLER(sampler_STReflectTex);   // the mirrored scene; alpha: something is there
            float4x4 _STReflectVP;        // world to its picture, 0..1
            float4 _STReflectPlane;       // the road's plane: normal, distance
            float4 _STReflect;            // strength, 1 / how far off the plane it holds (m), blurriest level, one texel's height
            float4 _STWet;                // wet 0..1, puddles 0..1, falling rain 0..1, seconds
            float4 _STLane;               // median's half width, lane width, lanes each way, 1 when the world runs

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 uvRoad : TEXCOORD1;
                float4 positionFog : TEXCOORD2;      // world position, fog
                float3 normalWS : TEXCOORD3;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.uvRoad = v.uv;
                o.positionFog = float4(p, ComputeFogFactorZ0ToFar(max(-TransformWorldToView(p).z - _ProjectionParams.y, 0.0)));
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            /// The surface's own axes (along u, along v, out) from how position and uv change from pixel to pixel. The sign
            /// of the last cross product keeps them right whichever way up the screen is drawn (it differs by graphics API).
            float3x3 SurfaceFrame(float3 n, float3 p, float2 uv)
            {
                float3 px = ddx(p), py = ddy(p);
                float2 ux = ddx(uv), uy = ddy(uv);
                float3 a = cross(py, n), b = cross(n, px);
                float3 t = a * ux.x + b * uy.x;
                float3 s = a * ux.y + b * uy.y;
                float k = (dot(n, cross(px, py)) < 0 ? -1.0 : 1.0) * rsqrt(max(max(dot(t, t), dot(s, s)), 1e-20));
                return float3x3(t * k, s * k, n);
            }

            /// Rings from drops: each drop's ring grows and fades, and starts again elsewhere in the picture.
            float2 Ring(float2 uv, float time, half rain, float lod)
            {
                half4 r = SAMPLE_TEXTURE2D_LOD(_STRipple, sampler_STRipple, uv, lod);
                half age = frac(r.a + time);
                half front = age - 1.0h + r.r;
                half fade = saturate(0.2h + rain * 0.8h - age);
                return (r.gb * 2.0h - 1.0h) * (fade * r.r * sin(clamp(front * 9.0h, 0.0h, 3.0h) * 3.14159h));
            }

            /// The sky's reflection, as URP's own lighting samples it.
            half3 SkyMirror(half3 dir, half rough)
            {
                half4 e = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, dir, PerceptualRoughnessToMipmapLevel(rough));
                return DecodeHDREnvironment(e, unity_SpecCube0_HDR);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 pos = i.positionFog.xyz;
                float3 toCam = GetCameraPositionWS() - pos;
                float dist = length(toCam);
                half3 view = half3(toCam / max(dist, 1e-4));

                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half4 mask = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, i.uv);
                half3 bump = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                float3 flat_ = normalize(i.normalWS);
                float3 normal = normalize(mul(bump, SurfaceFrame(flat_, pos, i.uv)));
                half metal = mask.r * _Metallic;
                half gloss = mask.a * _Smoothness;
                half ao = lerp(1.0h, mask.g, _OcclusionStrength);

                // slow changes over the length of the road: patches laid at another time, dust, wear
                half4 broad = SAMPLE_TEXTURE2D(_STNoise, sampler_STNoise, pos.xz * 0.0117);
                half4 local = SAMPLE_TEXTURE2D(_STNoise, sampler_STNoise, pos.xz * 0.061 + 0.37);
                half live = _STLane.w;
                half vary = (broad.r + local.g - 1.0h) * _Vary * live;
                albedo *= 1.0h + vary * 0.4h;
                gloss = saturate(gloss + vary * 0.08h);

                // the wheel paths: polished and darkened by tyres, a line of oil drips between them
                float across = abs(i.uvRoad.x * _LaneUv) - _STLane.x;
                float lane = across / max(_STLane.y, 0.5);
                half on = (_LaneUv > 0.01 && lane > 0.0 && lane < _STLane.z) ? _Tracks * live * (0.45h + 0.55h * local.b) : 0.0h;
                half x = half(frac(lane)) - 0.5h;
                half path = (abs(x) - 0.25h) * 8.0h, oil = x * 15.0h;
                path = exp2(-path * path) * on;
                oil = exp2(-oil * oil) * on;
                albedo *= 1.0h - 0.13h * path - 0.10h * oil;
                gloss = saturate(gloss + 0.07h * path + 0.05h * oil);

                // rain
                half wet = _STWet.x, water = 0.0h;
                UNITY_BRANCH if (_STWet.x > 0.004)
                {
                    half level = saturate((half(flat_.y) - 0.95h) * 25.0h);                       // flat enough to hold water
                    half hollow = broad.g * 0.4h + local.r * 0.6h - (mask.b - 0.5h) * 0.22h;      // broad dips, then the grain's own low spots
                    half fill = 1.0h - _STWet.y * 0.52h;
                    water = smoothstep(fill, fill + 0.09h, hollow) * level * _Puddles;
                    half soak = wet * (0.55h + 0.45h * level);
                    albedo *= 1.0h - _WetDark * soak;
                    gloss = lerp(gloss, max(gloss, _WetFilm * (1.12h - 0.35h * mask.b)), soak);
                    gloss = lerp(gloss, 0.96h, water);
                    metal *= 1.0h - water;
                    ao = lerp(ao, 1.0h, water);
                    normal = normalize(lerp(normal, flat_, saturate(water * 0.97h + soak * 0.3h)));
                    half ringed = saturate(1.6h - half(dist) * 0.055h) * _STWet.z * level;
                    UNITY_BRANCH if (ringed > 0.01h)
                    {
                        float t = _STWet.w, lod = max(0.0, log2(dist * 0.16));
                        float2 rings = Ring(pos.xz * 0.9, t * 1.05, _STWet.z, lod) + Ring(pos.xz * 1.23 + 0.41, t * 1.31 + 0.5, _STWet.z, lod)
                                     + Ring(pos.zx * 1.61 + 0.73, t * 1.17 + 0.2, _STWet.z, lod);
                        normal.xz += rings * ringed * (0.1h + 0.28h * water);
                        normal = normalize(normal);
                    }
                }

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo; s.metallic = metal; s.smoothness = gloss; s.occlusion = ao; s.normalTS = half3(0, 0, 1); s.alpha = 1;
                InputData d = (InputData)0;
                d.positionWS = pos;
                d.positionCS = i.positionCS;
                d.normalWS = normal;
                d.viewDirectionWS = view;
                d.shadowCoord = TransformWorldToShadowCoord(pos);
                d.bakedGI = SampleSH(half3(normal));
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);
                half3 colour = half3(UniversalFragmentPBR(d, s).rgb);

                // what stands on the wet road, mirrored in it: put in place of the sky's reflection, by the same weight
                // URP's lighting gave the sky (its environment term), so dry patches and grazing angles stay right
                UNITY_BRANCH if (_STReflect.x * wet > 0.01)
                {
                    float4 q = mul(_STReflectVP, float4(pos, 1.0));
                    float2 uv = q.xy / max(q.w, 1e-4);
                    half3 bend = half3(normal - flat_);
                    half reach = saturate(half(dist) * 0.08h);
                    uv += float2(dot(bend, half3(UNITY_MATRIX_V[0].xyz)) * 0.30, dot(bend, view) * 0.55) * reach;
                    half off = abs(half(dot(_STReflectPlane.xyz, pos) + _STReflectPlane.w));
                    half2 edge = saturate((0.5h - abs(half2(uv) - 0.5h)) * 12.0h);
                    half show = saturate(1.35h - off * _STReflect.y) * edge.x * edge.y * _STReflect.x * (q.w > 0.0 ? 1.0h : 0.0h);
                    half rough = 1.0h - gloss;
                    half lod = rough * _STReflect.z;
                    // rough water smears lamps into long upright streaks: three looks, one above the other
                    float stretch = _STReflect.w * (1.0 + rough * 22.0);
                    half4 r = SAMPLE_TEXTURE2D_LOD(_STReflectTex, sampler_STReflectTex, uv, lod) * 0.5h
                            + SAMPLE_TEXTURE2D_LOD(_STReflectTex, sampler_STReflectTex, uv + float2(0, stretch), lod) * 0.25h
                            + SAMPLE_TEXTURE2D_LOD(_STReflectTex, sampler_STReflectTex, uv - float2(0, stretch), lod) * 0.25h;
                    half nv = saturate(half(dot(normal, view)));
                    half reflectivity = 0.04h + 0.96h * metal;
                    half r2 = rough * rough * rough * rough;
                    half graze = (1.0h - nv) * (1.0h - nv); graze *= graze;
                    half3 weight = lerp(lerp(half3(0.04h, 0.04h, 0.04h), albedo, metal), saturate(gloss + reflectivity).xxx, graze) * (ao / (r2 + 1.0h));
                    colour += (r.rgb - SkyMirror(reflect(-view, half3(normal)), rough) * r.a) * weight * show;
                    colour = max(colour, 0.0h);
                }

                colour = MixFog(colour, i.positionFog.w);
                return half4(colour, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float4 Vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 l = normalize(_LightPosition - p);
                #else
                    float3 l = _LightDirection;
                #endif
                float4 c = TransformWorldToHClip(ApplyShadowBias(p, n, l));
                #if UNITY_REVERSED_Z
                    c.z = min(c.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    c.z = max(c.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return c;
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 Vert(Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformObjectToHClip(v.positionOS.xyz); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
