// Leaves, crops and wild plants. URP Lit's look for a dull cut-out leaf (same property names, so a material can be moved
// between the two), and three things it does not do:
//   - wind: a plant leans and swings, more the higher up, and its leaves flutter; a gust crosses the land from one tree to
//     the next. The foot of the plant stands still.
//   - variation: no two trees of a kind have the same green. Each is a little lighter or darker, and in the dry patches of
//     the land (a broad noise over the fields) yellower.
//   - the low sun shining through the leaves of a tree that stands against it.
// _STFoliage and _STWind are global, set by FoliageFx and WetWorld; zero (the editor, the menu) is a still, plain plant.
Shader "STBus/Foliage"
{
    Properties
    {
        [MainTexture] _BaseMap ("Colour, cut-out in alpha", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Cut-out", Range(0, 1)) = 0.45
        [NoScaleOffset] [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        _Smoothness ("Smoothness (URP Lit only)", Range(0, 1)) = 0.1
        _Sway ("Wind: how far the top swings (m)", Float) = 0.2
        _SwayTop ("Wind: height of the top (m)", Float) = 10
        _Flutter ("Wind: how far a leaf flutters (m)", Float) = 0.03
        _Vary ("Variation from plant to plant", Range(0, 1)) = 1
        _Through ("Light through the leaves", Range(0, 1)) = 0.6
        [HideInInspector] _Cull ("Cull", Float) = 0
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor;
        half _Cutoff;
        half _BumpScale;
        half _Smoothness;
        float _Sway;
        float _SwayTop;
        float _Flutter;
        half _Vary;
        half _Through;
        float _Cull;
    CBUFFER_END

    TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
    float4 _STFoliage;        // wind 0..1, variation 0..1, light through leaves 0..1
    float4 _STWind;           // direction x z, strength, seconds

    float3 Root() { return float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23); }

    /// A point of the plant (world space) as the wind has it now.
    float3 Blown(float3 p, float3 root)
    {
        float power = _STFoliage.x * _STWind.z;
        UNITY_BRANCH if (power < 0.001) return p;
        float t = _STWind.w;
        float up = saturate((p.y - root.y) / max(_SwayTop, 0.1));
        // the gust's front travels with the wind; each plant answers a little differently
        float phase = -dot(root.xz, _STWind.xy) * 0.09 + frac(dot(root.xz, float2(0.173, 0.291))) * 2.4;
        float swing = 0.45 + 0.4 * sin(t * 1.15 + phase) + 0.15 * sin(t * 2.7 + phase * 1.9);
        float across = 0.35 * sin(t * 1.6 + phase * 1.3);
        float lean = up * up * _Sway * power;
        p.xz += (_STWind.xy * swing + float2(-_STWind.y, _STWind.x) * across) * lean;
        p.y -= lean * lean * 0.08;
        // leaves: quick and small, neighbours out of step
        float3 q = p * float3(2.1, 1.7, 2.3);
        p += float3(sin(t * 5.3 + q.x + q.y), 0.6 * sin(t * 6.1 + q.z + q.x), sin(t * 4.7 + q.y + q.z)) * (_Flutter * power * saturate(up * 3.0));
        return p;
    }

    /// Trees that change to another level of detail fade by a dot pattern, as URP's own shaders do.
    void Fade(float4 positionCS)
    {
        #if defined(LOD_FADE_CROSSFADE)
            half d = half(InterleavedGradientNoise(positionCS.xy, 0));
            half f = unity_LODFade.x;
            // the change squeezed into the middle of the way: a tree far into or out of it had stood as thin dots against the sky
            half g = saturate((abs(f) - 0.5h) * 3.5h + 0.5h);
            clip(f >= 0.0h ? g - d - 0.002h : d - g);
        #endif
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" }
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
            #pragma shader_feature_local_fragment _NORMALMAP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_STNoise); SAMPLER(sampler_STNoise);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 positionFog : TEXCOORD1;      // world position, fog
                float3 normalWS : TEXCOORD2;
                half3 tint : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            half3 Tint(float3 root)
            {
                float much = _Vary * _STFoliage.y;
                float3 h = frac(root.xzx * float3(0.1031, 0.1030, 0.0973));
                h += dot(h, h.yzx + 33.33);
                h = frac((h.xxy + h.yzz) * h.zyx);
                // dry patches over the fields, some hundred metres across
                float dry = SAMPLE_TEXTURE2D_LOD(_STNoise, sampler_STNoise, root.xz * 0.0031, 0).r;
                dry = saturate(smoothstep(0.42, 0.8, dry) * 0.75 + (h.y - 0.6) * 0.8);
                half3 c = half3(1.0 + (h.x - 0.5) * 0.26, 1.0 + (h.x - 0.5) * 0.24, 1.0 + (h.x - 0.5) * 0.18);
                c *= lerp(half3(0.96, 1.0, 0.97), half3(1.10, 0.99, 0.74), dry);
                return lerp(half3(1, 1, 1), c, much);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 root = Root();
                float3 p = Blown(TransformObjectToWorld(v.positionOS.xyz), root);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.positionFog = float4(p, ComputeFogFactorZ0ToFar(max(-TransformWorldToView(p).z - _ProjectionParams.y, 0.0)));
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.tint = Tint(root);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 leaf = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                clip(leaf.a - _Cutoff);
                Fade(i.positionCS);
                float3 pos = i.positionFog.xyz;
                float3 normal = normalize(i.normalWS);
                #if defined(_NORMALMAP)
                    half3 bump = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                    float3 px = ddx(pos), py = ddy(pos); float2 ux = ddx(i.uv), uy = ddy(i.uv);
                    float3 a = cross(py, normal), b = cross(normal, px);
                    float3 t = a * ux.x + b * uy.x, s = a * ux.y + b * uy.y;
                    float k = (dot(normal, cross(px, py)) < 0 ? -1.0 : 1.0) * rsqrt(max(max(dot(t, t), dot(s, s)), 1e-20));
                    normal = normalize(t * (k * bump.x) + s * (k * bump.y) + normal * bump.z);
                #endif
                half3 n = half3(normal), albedo = leaf.rgb * i.tint * 0.96h;
                half3 view = half3(normalize(GetCameraPositionWS() - pos));

                InputData inputData = (InputData)0;
                inputData.positionWS = pos;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);

                Light sun = GetMainLight(TransformWorldToShadowCoord(pos), pos, half4(1, 1, 1, 1));
                half3 beam = sun.color * (sun.distanceAttenuation * sun.shadowAttenuation);
                // a crown is many leaves: light goes on round its edge into the shaded side, which is never black
                half3 light = max(SampleSH(n), 0.0h) + beam * saturate(dot(n, sun.direction) * 0.72h + 0.28h);
                // seen against the sun a leaf glows: the light comes through it, yellower than the light it throws back
                half against = saturate(-dot(view, sun.direction));
                half through = against * against * against * _Through * _STFoliage.z;
                half3 glow = beam * through * half3(1.0h, 0.95h, 0.55h);

                #if defined(_ADDITIONAL_LIGHTS)
                    uint count = GetAdditionalLightsCount();
                    #if USE_CLUSTER_LIGHT_LOOP
                    UNITY_LOOP for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                    {
                        Light l = GetAdditionalLight(lightIndex, pos, half4(1, 1, 1, 1));
                        light += l.color * (l.distanceAttenuation * saturate(dot(n, l.direction)));
                    }
                    #endif
                    LIGHT_LOOP_BEGIN(count)
                        Light l = GetAdditionalLight(lightIndex, pos, half4(1, 1, 1, 1));
                        light += l.color * (l.distanceAttenuation * saturate(dot(n, l.direction)));
                    LIGHT_LOOP_END
                #endif

                // the waxy skin: the sun's glint and a little of the sky at a grazing look (dielectric, roughness 0.55)
                half3 h = normalize(view + half3(sun.direction));
                half nh = saturate(dot(n, h)), lh = saturate(dot(half3(sun.direction), h));
                half den = nh * nh * (0.0915h - 1.0h) + 1.0h;
                half shine = 0.0915h / (den * den * max(0.1h, lh * lh) * 6.6h) * 0.04h;
                half rim = 1.0h - saturate(abs(dot(n, view))); rim *= rim;
                half3 skin = beam * (min(shine, 0.10h) * saturate(dot(n, sun.direction))) + max(SampleSH(reflect(-view, n)), 0.0h) * (0.02h + 0.06h * rim * rim);
                // deeper in the crown less light arrives: the picture's own dark parts
                half ao = saturate(0.6h + dot(leaf.rgb, half3(0.5h, 0.9h, 0.3h)));
                half3 colour = albedo * (light + glow) * ao + skin * ao;
                return half4(MixFog(colour, i.positionFog.w), 1.0h);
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
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 p = Blown(TransformObjectToWorld(v.positionOS.xyz), Root());
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 l = normalize(_LightPosition - p);
                #else
                    float3 l = _LightDirection;
                #endif
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(p, TransformObjectToWorldNormal(v.normalOS), l));
                #if UNITY_REVERSED_Z
                    o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                Fade(i.positionCS);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionCS = TransformWorldToHClip(Blown(TransformObjectToWorld(v.positionOS.xyz), Root()));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                Fade(i.positionCS);
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionCS = TransformWorldToHClip(Blown(TransformObjectToWorld(v.positionOS.xyz), Root()));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                Fade(i.positionCS);
                return half4(NormalizeNormalPerPixel(i.normalWS), 0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
