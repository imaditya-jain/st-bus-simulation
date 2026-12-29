// Everything that is built or made: the bus and the traffic, houses, shops, signs, poles, bark, carts, clothes. URP's
// physically based lighting with URP Lit's property names, and a real surface where the models carry only a flat colour:
//   - a detail map (normal RG, hollows B, smoothness A) of the stuff it is made of - paint, metal, rubber, plaster, wood,
//     cloth - laid on in metres from the model's own space, so no unwrapped texture is needed;
//   - clear coat over vehicle paint: a second, sharp reflection of the sky and the sun;
//   - road dust on a vehicle's lower half; dark, shining surfaces in the rain;
//   - for photographs without maps, hollows and roughness read from the picture itself.
Shader "STBus/Object"
{
    Properties
    {
        [MainTexture] _BaseMap ("Colour", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        [NoScaleOffset] [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        [NoScaleOffset] _MetallicGlossMap ("Mask: metal R, ambient G, smooth A", 2D) = "white" {}
        _Metallic ("Metal", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.5
        _OcclusionStrength ("Ambient occlusion", Range(0, 1)) = 1
        [HDR] _EmissionColor ("Glow", Color) = (0, 0, 0, 1)
        [NoScaleOffset] _EmissionMap ("Glow map", 2D) = "white" {}
        [NoScaleOffset] _DetailMap ("Surface: normal RG, height B, smooth A", 2D) = "gray" {}
        _DetailSize ("Surface: repeats per metre", Float) = 1
        _DetailBump ("Surface: relief", Range(0, 3)) = 0
        _DetailGloss ("Surface: change of smoothness", Range(0, 1)) = 0
        _DetailShade ("Surface: hollows darker", Range(0, 1)) = 0
        _Coat ("Clear coat", Range(0, 1)) = 0
        _Dust ("Road dust on the lower part", Range(0, 1)) = 0
        _FromColour ("Hollows and roughness from the picture", Range(0, 1)) = 0
        _WetDark ("Darker when wet", Range(0, 1)) = 0.2
        _PaintTop ("Roadside tree: white and red paint up to (m), 0 none", Float) = 0
        [HideInInspector] _Cull ("Cull", Float) = 2
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    // the road dust's colour, as light
    #if defined(UNITY_COLORSPACE_GAMMA)
        #define ST_DUST half3(0.36h, 0.27h, 0.18h)
    #else
        #define ST_DUST half3(0.107h, 0.059h, 0.027h)
    #endif

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor;
        half4 _EmissionColor;
        half _BumpScale, _Metallic, _Smoothness, _OcclusionStrength;
        float _DetailSize;
        half _DetailBump, _DetailGloss, _DetailShade, _Coat;
        half _Dust, _FromColour, _WetDark;
        float _PaintTop;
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
            #pragma shader_feature_local_fragment _NORMALMAP
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma multi_compile_local_fragment _ _EMISSION
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);          SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);          SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
            TEXTURE2D(_EmissionMap);      SAMPLER(sampler_EmissionMap);
            TEXTURE2D(_DetailMap);        SAMPLER(sampler_DetailMap);
            float4 _STWet;                // wet 0..1, puddles, falling rain, seconds
            float4 _STFine;               // how far (m) the surface's own grain is drawn (GfxDirector, by preset); 0: not set

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 positionFog : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float4 local : TEXCOORD3;            // the model's own space in metres; w: height over its foot
                float3 normalOS : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float4x4 m = UNITY_MATRIX_M;
                float3 size = float3(length(m._m00_m10_m20), length(m._m01_m11_m21), length(m._m02_m12_m22));
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.positionFog = float4(p, ComputeFogFactorZ0ToFar(max(-TransformWorldToView(p).z - _ProjectionParams.y, 0.0)));
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.local = float4(v.positionOS.xyz * size, p.y - m._m13);
                o.normalOS = v.normalOS;
                return o;
            }

            /// A bump given in the plane two axes of the surface make, turned into the world (the axes from the screen).
            /// (The changes from pixel to pixel are handed in, so it may stand inside a branch.)
            float3 Bend(float3 n, float3 px, float3 py, float2 ux, float2 uy, half2 slope)
            {
                float3 a = cross(py, n), b = cross(n, px);
                float3 t = a * ux.x + b * uy.x, s = a * ux.y + b * uy.y;
                float k = (dot(n, cross(px, py)) < 0 ? -1.0 : 1.0) * rsqrt(max(max(dot(t, t), dot(s, s)), 1e-20));
                return normalize(n + (t * slope.x + s * slope.y) * k);
            }

            half4 Frag(Varyings i, bool face : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                #if defined(LOD_FADE_CROSSFADE)
                    half fd = half(InterleavedGradientNoise(i.positionCS.xy, 0)), ff = unity_LODFade.x;
                    clip(ff - (ff >= 0.0h ? fd : -fd));
                #endif
                float3 pos = i.positionFog.xyz;
                float3 toCam = GetCameraPositionWS() - pos;
                float dist = length(toCam);
                half3 view = half3(toCam / max(dist, 1e-4));
                half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 albedo = base.rgb * _BaseColor.rgb;
                half metal = _Metallic, gloss = _Smoothness, ao = 1.0h;
                #if defined(_METALLICSPECGLOSSMAP)
                    half4 mask = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, i.uv);
                    metal *= mask.r; gloss *= mask.a; ao = lerp(1.0h, mask.g, _OcclusionStrength);
                #endif
                // an avenue tree: whitewash from the foot to breast height with a red band over it, worn where the bark stands out
                UNITY_BRANCH if (_PaintTop > 0.0)
                {
                    half up = half(_PaintTop - i.local.w), worn = saturate(0.62h + dot(base.rgb, half3(0.5h, 0.7h, 0.3h)));
                    half rough_ = (worn - 0.8h) * 0.05h, all_ = smoothstep(0.0h, 0.025h, up + rough_), white_ = smoothstep(0.11h, 0.135h, up + rough_);
                    albedo = lerp(albedo, lerp(half3(0.42h, 0.035h, 0.025h), half3(0.70h, 0.68h, 0.62h), white_) * worn, all_ * 0.93h);
                }
                // a picture's dark parts are its hollows: less light gets in, and they are rougher
                half lum = dot(base.rgb, half3(0.3h, 0.59h, 0.11h));
                ao *= lerp(1.0h, saturate(0.55h + lum * 1.1h), _FromColour);
                gloss *= lerp(1.0h, 0.6h + lum * 0.8h, _FromColour);

                float3 flat_ = normalize(i.normalWS) * (face ? 1.0 : -1.0);
                float3 normal = flat_, px = ddx(pos), py = ddy(pos);
                #if defined(_NORMALMAP)
                    half3 bump = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                    normal = Bend(normal, px, py, ddx(i.uv), ddy(i.uv), bump.xy / max(bump.z, 0.2h));
                #endif

                // the stuff it is made of, laid on from the side the surface faces. Only near the eye: further off its grain
                // is smaller than a pixel, and most of the picture is further off (a phone's GPU feels every look-up)
                float3 lx = ddx(i.local.xyz) * _DetailSize, ly = ddy(i.local.xyz) * _DetailSize;
                float reach = _STFine.x > 0.0 ? _STFine.x : 60.0;
                half fine = half(saturate((reach - dist) / (reach * 0.3)));
                half4 stuff = half4(0.5h, 0.5h, 0.5h, 0.5h);
                UNITY_BRANCH if (fine > 0.0h)
                {
                    float3 w = abs(i.normalOS);
                    bool top = w.y > max(w.x, w.z), side = w.x > w.z;
                    float2 at = top ? i.local.xz : side ? i.local.zy : i.local.xy;
                    float2 gx = top ? lx.xz : side ? lx.zy : lx.xy;
                    float2 gy = top ? ly.xz : side ? ly.zy : ly.xy;
                    stuff = lerp(stuff, SAMPLE_TEXTURE2D_GRAD(_DetailMap, sampler_DetailMap, at * _DetailSize, gx, gy), fine);
                    half dull = 1.0h - smoothstep(0.75h, 0.95h, gloss) * (1.0h - saturate(_Coat * 2.0h));     // window glass stays glass
                    half2 slope = (stuff.rg * 2.0h - 1.0h) * _DetailBump * dull;
                    normal = Bend(normal, px, py, gx, gy, slope);
                    ao *= lerp(1.0h, saturate(0.45h + stuff.b * 1.1h), _DetailShade * dull * fine);
                    albedo *= 1.0h + (stuff.b - 0.5h) * _DetailShade * 0.5h * dull;
                    gloss = saturate(gloss + (stuff.a - 0.5h) * _DetailGloss * dull);
                }
                half coat = _Coat * half(saturate(3.0 - dist / reach));             // the lacquer: gone at three times that distance

                // dust thrown up from the road: thick at the sills, thinning out towards the windows, more in the hollows
                half low = half(saturate(1.0 - (i.local.w - 0.25) / 1.15));
                half dust = _Dust * low * low * saturate(0.35h + stuff.b * 1.1h) * (1.0h - _STWet.x);
                albedo = lerp(albedo, ST_DUST, dust);
                gloss *= 1.0h - 0.75h * dust; metal *= 1.0h - dust; coat *= 1.0h - dust;

                // rain: porous things go dark, everything open to the sky shines
                half open = saturate(half(flat_.y) * 0.6h + 0.55h) * _STWet.x;
                albedo *= 1.0h - _WetDark * open * (1.0h - gloss);
                gloss = lerp(gloss, max(gloss, 0.78h), open * 0.75h);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo; s.metallic = metal; s.smoothness = gloss; s.occlusion = ao; s.normalTS = half3(0, 0, 1); s.alpha = 1.0h;
                #if defined(_EMISSION)
                    s.emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                #endif
                InputData d = (InputData)0;
                d.positionWS = pos;
                d.positionCS = i.positionCS;
                d.normalWS = normal;
                d.viewDirectionWS = view;
                d.shadowCoord = TransformWorldToShadowCoord(pos);
                d.bakedGI = max(SampleSH(half3(normal)), 0.0h);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);
                half3 colour = half3(UniversalFragmentPBR(d, s).rgb);

                // the lacquer over the paint: a thin sharp layer with its own reflection
                UNITY_BRANCH if (coat > 0.01h)
                {
                    half3 n = half3(normalize(lerp(flat_, normal, 0.25)));
                    half nv = saturate(dot(n, view)), f = 1.0h - nv; f = 0.04h + 0.96h * f * f * f * f * f;
                    half4 e = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, reflect(-view, n), 0.6);
                    half3 sky = DecodeHDREnvironment(e, unity_SpecCube0_HDR);
                    Light sun = GetMainLight(d.shadowCoord);
                    half nh = saturate(dot(n, normalize(view + half3(sun.direction))));
                    half3 spark = sun.color * (sun.shadowAttenuation * min(pow(nh, 900.0h) * 24.0h, 12.0h) * saturate(dot(n, half3(sun.direction)) * 4.0h));
                    colour = colour * (1.0h - f * coat) + (sky * ao + spark) * (f * coat);
                }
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
