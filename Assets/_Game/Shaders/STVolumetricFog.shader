// Light in the air (VolumetricFog): mist lying over the land, the sun's rays through trees and past buildings (the shadow
// map read along each line of sight), the headlamp beam and the glow round street lamps; and over the far land the haze's own
// scattering: bright and warm towards the sun, bluish away from it. Drawn small, softened, then laid over the finished
// opaque picture: what the air adds (rgb) and how much of the picture it lets through (alpha).
Shader "Hidden/STBus/VolumetricFog"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

    struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

    Varyings Vert(uint id : SV_VertexID)
    {
        Varyings o;
        o.positionCS = GetFullScreenTriangleVertexPosition(id);
        o.uv = GetFullScreenTriangleTexCoord(id);
        return o;
    }

    TEXTURE2D(_FogTex); SAMPLER(sampler_FogTex);
    float4 _FogTexel;             // 1 / width, 1 / height, width, height of the small picture
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "March"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment March
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_STNoise); SAMPLER(sampler_STNoise);
            #define LAMPS 12
            float4 _FogShape;         // density, falloff with height (1/m), height it lies at (world y), how far it is followed (m)
            float4 _FogNoise;         // clumps: strength, size (1/m), drift x and z
            float4 _FogSun;           // the sun's light in the air; w: how much it streams forward
            float4 _FogSky;           // the sky's light in the air; w: steps
            float4 _BeamPos;          // the headlamps; w: 1 / reach
            float4 _BeamDir;          // w: cosine of the cone's edge
            float4 _BeamColour;       // w: cosine where it is full
            float4 _LampColour;       // w: how many
            float4 _LampPos[LAMPS];   // w: strength
            float _FogSeed;

            float Density(float3 p)
            {
                float h = p.y - _FogShape.z;
                float d = _FogShape.x * exp(-max(h, 0.0) * _FogShape.y);
                float n = SAMPLE_TEXTURE2D_LOD(_STNoise, sampler_STNoise, p.xz * _FogNoise.y + _FogNoise.zw + p.y * 0.021, 0).r;
                return d * lerp(1.0, n * 2.0, _FogNoise.x);
            }

            float4 March(Varyings i) : SV_Target
            {
                float depth = SampleSceneDepth(i.uv);
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
                #endif
                float3 cam = GetCameraPositionWS();
                float3 ray = ComputeWorldSpacePosition(i.uv, depth, UNITY_MATRIX_I_VP) - cam;
                float len = length(ray);
                float3 dir = ray / max(len, 1e-3);
                float reach = min(len, _FogShape.w);

                // the sun streams forward through the air: bright looking towards it, faint looking away
                Light sun = GetMainLight();
                float g = _FogSun.w;
                float c = dot(dir, sun.direction);
                float phase = (1.0 - g * g) / pow(max(1.0 + g * g - 2.0 * g * c, 1e-3), 1.5) * 0.5;
                float3 sunLight = _FogSun.rgb * phase;

                int steps = (int)_FogSky.w;
                float start = InterleavedGradientNoise(i.positionCS.xy, (int)_FogSeed);
                float3 light = 0.0;
                float through = 1.0, last = 0.0;
                UNITY_LOOP for (int k = 0; k < steps; k++)
                {
                    // short steps near the eye, longer ones further out
                    float f = (k + start) / steps;
                    float t = reach * f * (0.35 + 0.65 * f);
                    float dt = reach * (0.35 + 1.3 * f) / steps;
                    float3 p = cam + dir * t;
                    float d = Density(p);
                    #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                        float lit = GetMainLight(TransformWorldToShadowCoord(p)).shadowAttenuation;
                    #else
                        float lit = 1.0;
                    #endif
                    float3 here = sunLight * lit + _FogSky.rgb;
                    if (_BeamPos.w > 0.0)
                    {
                        float3 v = p - _BeamPos.xyz;
                        float r = max(length(v), 0.5);
                        float cone = smoothstep(_BeamDir.w, _BeamColour.w, dot(v / r, _BeamDir.xyz)) * saturate(1.0 - v.y / r * 9.0);
                        here += _BeamColour.rgb * cone * saturate(1.0 - r * _BeamPos.w) / (1.0 + r * r * 0.012);
                    }
                    float stopped = 1.0 - exp(-d * dt);
                    light += here * stopped * through;
                    through *= 1.0 - stopped;
                }

                // street lamps: the light a lamp throws into the air along this line, summed in closed form
                int lamps = (int)_LampColour.w;
                UNITY_LOOP for (int m = 0; m < lamps; m++)
                {
                    float3 q = cam - _LampPos[m].xyz;
                    float b = dot(dir, q);
                    float s = rsqrt(max(dot(q, q) - b * b, 0.04));
                    float sum = s * (atan((len + b) * s) - atan(b * s));
                    float3 nearest = q + dir * clamp(-b, 0.0, len);
                    float below = -nearest.y * rsqrt(max(dot(nearest, nearest), 0.04));
                    light += _LampColour.rgb * (_LampPos[m].w * sum * (0.3 + 0.7 * smoothstep(-0.1, 0.6, below)));
                }
                return float4(light, through);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Soften"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Soften

            float4 Soften(Varyings i) : SV_Target
            {
                // a 3 x 3 tent from four bilinear reads: takes the steps' grain out
                float2 o = _FogTexel.xy * 0.75;
                float4 c = SAMPLE_TEXTURE2D_LOD(_FogTex, sampler_FogTex, i.uv + float2(-o.x, -o.y), 0);
                c += SAMPLE_TEXTURE2D_LOD(_FogTex, sampler_FogTex, i.uv + float2(o.x, -o.y), 0);
                c += SAMPLE_TEXTURE2D_LOD(_FogTex, sampler_FogTex, i.uv + float2(-o.x, o.y), 0);
                c += SAMPLE_TEXTURE2D_LOD(_FogTex, sampler_FogTex, i.uv + float2(o.x, o.y), 0);
                return c * 0.25;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Lay over"
            Blend One SrcAlpha, Zero One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Over
            #pragma multi_compile_local_fragment _ _EDGES

            float4 _AirSun;           // the haze's colour towards the sun; w: how much of the far haze is coloured this way
            float4 _AirAway;          // and away from it; w: the scene's fog density

            float4 Over(Varyings i) : SV_Target
            {
                #if defined(_EDGES)
                    // the four small pixels round this one, those at its own depth counting most: no glow bleeding over the
                    // edge of a tree or a roof
                    float2 at = i.uv * _FogTexel.zw - 0.5;
                    float2 f = frac(at);
                    float2 base = (floor(at) + 0.5) * _FogTexel.xy;
                    float raw = SampleSceneDepth(i.uv);
                    float mine = LinearEyeDepth(raw, _ZBufferParams);
                    float4 sum = 0.0; float all = 1e-5;
                    for (int k = 0; k < 4; k++)
                    {
                        float2 step_ = float2(k & 1, k >> 1);
                        float2 uv = base + step_ * _FogTexel.xy;
                        float w = lerp(1.0 - f.x, f.x, step_.x) * lerp(1.0 - f.y, f.y, step_.y);
                        float other = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                        w *= 1.0 / (0.03 + abs(other - mine) / mine);
                        sum += SAMPLE_TEXTURE2D_LOD(_FogTex, sampler_FogTex, uv, 0) * w;
                        all += w;
                    }
                    float4 fog = sum / all;
                    // scattering: the far haze, as thick as the scene's own fog, in the colour that side of the sky has (the
                    // sky itself is drawn with it already)
                    #if UNITY_REVERSED_Z
                        float land = raw > 0.0 ? 1.0 : 0.0;
                    #else
                        float land = raw < 1.0 ? 1.0 : 0.0;
                        raw = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, raw);
                    #endif
                    float3 ray = ComputeWorldSpacePosition(i.uv, raw, UNITY_MATRIX_I_VP) - GetCameraPositionWS();
                    float len = length(ray), thick = len * _AirAway.w;
                    float share = (1.0 - exp(-thick * thick)) * _AirSun.w * land;
                    float side = saturate(dot(ray / max(len, 1e-3), _MainLightPosition.xyz) * 0.5 + 0.5);
                    float glow = side * side * side;
                    float3 air = lerp(_AirAway.rgb, _AirSun.rgb, glow) * (1.0 + 0.35 * glow * glow * glow);
                    return float4(fog.rgb + fog.a * share * air, fog.a * (1.0 - share));
                #else
                    return SAMPLE_TEXTURE2D_LOD(_FogTex, sampler_FogTex, i.uv, 0);
                #endif
            }
            ENDHLSL
        }
    }
    Fallback Off
}
