// River, canal and fountain water: small waves drifting with the wind, the bridge, the banks and the trees mirrored in it
// (PlanarReflection) with the photographed sky behind them (HdriLighting), more mirror the flatter one looks across it, the
// sun's glitter, rings under rain, and brown shallows where the bank rises out of it (the mesh's red vertex colour: 1 deep,
// 0 the shore; a mesh without colours is deep all over).
Shader "STBus/Water"
{
    Properties
    {
        [MainColor] _BaseColor ("Deep water", Color) = (0.11, 0.17, 0.15, 1)
        _Shallow ("Shallows over mud", Color) = (0.33, 0.28, 0.20, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.93
        _Waves ("Waves", Range(0, 1)) = 0.35
        _WaveSize ("Metres across the waves' picture", Float) = 9
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+20" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _Shallow;
            half _Smoothness;
            half _Waves;
            float _WaveSize;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_STWaves);     SAMPLER(sampler_STWaves);       // slope (RG), height (B), foam (A)
            TEXTURE2D(_STRipple);    SAMPLER(sampler_STRipple);
            TEXTURE2D(_STWaterTex);  SAMPLER(sampler_STWaterTex);    // the mirrored scene; alpha: something is there
            float4x4 _STWaterVP;
            float4 _STWaterPlane;
            float4 _STWaterReflect;  // strength, 1 / how far off the plane it holds, blurriest level, one texel's height
            float4 _STWet;           // z: falling rain, w: seconds
            float4 _STWind;          // direction x and z, strength, seconds

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 colour : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 positionFog : TEXCOORD0;
                half4 normalDeep : TEXCOORD1;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(p);
                o.positionFog = float4(p, ComputeFogFactorZ0ToFar(max(-TransformWorldToView(p).z - _ProjectionParams.y, 0.0)));
                o.normalDeep = half4(TransformObjectToWorldNormal(v.normalOS), v.colour.r);
                return o;
            }

            half3 SkyMirror(half3 dir, half rough)
            {
                half4 e = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, dir, PerceptualRoughnessToMipmapLevel(rough));
                return DecodeHDREnvironment(e, unity_SpecCube0_HDR);
            }

            float2 Ring(float2 uv, float time, half rain)
            {
                half4 r = SAMPLE_TEXTURE2D(_STRipple, sampler_STRipple, uv);
                half age = frac(r.a + time);
                half fade = saturate(0.2h + rain * 0.8h - age);
                return (r.gb * 2.0h - 1.0h) * (fade * r.r * sin(clamp((age - 1.0h + r.r) * 9.0h, 0.0h, 3.0h) * 3.14159h));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 pos = i.positionFog.xyz;
                float3 toCam = GetCameraPositionWS() - pos;
                float dist = length(toCam);
                half3 view = half3(toCam / max(dist, 1e-3));
                half3 up = normalize(i.normalDeep.xyz);
                half deep = i.normalDeep.w;

                // two sets of waves crossing, one small and quick, one broad and slow
                float t = _STWind.w;
                float2 blow = _STWind.xy;
                half4 a = SAMPLE_TEXTURE2D(_STWaves, sampler_STWaves, pos.xz / _WaveSize - blow * (t * 0.055));
                half4 b = SAMPLE_TEXTURE2D(_STWaves, sampler_STWaves, pos.zx / (_WaveSize * 2.9) + blow.yx * (t * 0.021) + 0.31);
                half2 slope = (a.rg - 0.5h) * 1.1h + (b.gr - 0.5h) * 1.7h;
                half choppy = _Waves * (0.35h + 0.9h * half(_STWind.z)) * (0.35h + 0.65h * saturate(deep * 1.6h - 0.4h));
                float2 rings = 0.0;
                UNITY_BRANCH if (_STWet.z > 0.01 && dist < 45.0)
                    rings = (Ring(pos.xz * 0.8, _STWet.w * 1.05, _STWet.z) + Ring(pos.xz * 1.17 + 0.41, _STWet.w * 1.27 + 0.5, _STWet.z)) * saturate(1.5 - dist * 0.033);
                half3 normal = up;
                normal.xz += slope * choppy + half2(rings) * 0.30h;
                normal = normalize(normal);

                Light sun = GetMainLight(TransformWorldToShadowCoord(pos));
                half lit = sun.shadowAttenuation;

                // the water's own colour: brown over the shallows, dark where it is deep, lit by the sky and the sun
                half shore = saturate((deep - 0.42h) * 2.4h);
                half3 own = lerp(_Shallow.rgb, _BaseColor.rgb, shore * (0.75h + 0.25h * b.b));
                half3 body = own * (SampleSH(up) + sun.color * (saturate(sun.direction.y) * 0.5h * lit));
                // a rim of froth and floating straw along the edge
                half rim = saturate(1.0h - abs(deep - 0.47h) * 16.0h) * a.a;
                body = lerp(body, half3(0.62h, 0.60h, 0.54h) * (SampleSH(up) + sun.color * 0.4h * lit), rim * 0.55h);

                // the mirror: far off, the waves' slopes blur it upwards
                half nv = saturate(dot(normal, view));
                half rough = saturate(1.0h - _Smoothness + 0.10h * choppy + min(0.16h, half(dist) * 0.0012h));
                half3 dir = reflect(-view, normal); dir.y = abs(dir.y);
                half3 mirror = SkyMirror(dir, rough);
                half off = abs(half(dot(_STWaterPlane.xyz, pos) + _STWaterPlane.w)) * _STWaterReflect.y;
                UNITY_BRANCH if (_STWaterReflect.x > 0.01 && off < 1.2h)
                {
                    float4 q = mul(_STWaterVP, float4(pos, 1.0));
                    float2 uv = q.xy / max(q.w, 1e-4);
                    half3 bend = normal - up;
                    uv += float2(dot(bend, half3(UNITY_MATRIX_V[0].xyz)) * 0.22, dot(bend, view) * 0.30 + abs(slope.x) * choppy * 0.04) * saturate(dist * 0.05);
                    half lod = rough * _STWaterReflect.z * 2.0h;
                    float tall = _STWaterReflect.w * (1.5 + 14.0 * rough);
                    half4 r = SAMPLE_TEXTURE2D_LOD(_STWaterTex, sampler_STWaterTex, uv, lod) * 0.5h
                            + SAMPLE_TEXTURE2D_LOD(_STWaterTex, sampler_STWaterTex, uv + float2(0, tall), lod) * 0.25h
                            + SAMPLE_TEXTURE2D_LOD(_STWaterTex, sampler_STWaterTex, uv - float2(0, tall), lod) * 0.25h;
                    half2 edge = saturate((0.5h - abs(half2(uv) - 0.5h)) * 14.0h);
                    half show = _STWaterReflect.x * edge.x * edge.y * saturate(1.2h - off) * (q.w > 0.0 ? 1.0h : 0.0h);
                    mirror = lerp(mirror, r.rgb + mirror * (1.0h - saturate(r.a)), show);
                }
                half graze = 1.0h - nv;
                half fresnel = 0.02h + 0.90h * graze * graze * graze * graze * graze;
                // the sun's glitter on the waves
                half3 h = normalize(view + sun.direction);
                half nh = saturate(dot(normal, h));
                half tight = max(0.0012h, rough * rough * rough * rough);
                half d = nh * nh * (tight - 1.0h) + 1.0h;
                half glint = min(tight / max(d * d, 1e-5h) * 0.25h * (0.04h + 0.96h * fresnel), 24.0h) * saturate(sun.direction.y * 8.0h);

                half3 colour = lerp(body, mirror, fresnel * (0.45h + 0.55h * shore)) + sun.color * (glint * lit);
                return half4(MixFog(colour, i.positionFog.w), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag() : SV_Target { return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
