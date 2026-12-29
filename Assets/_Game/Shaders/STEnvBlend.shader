// One face and one level of the world's reflection cube (HdriLighting): two photographed skies mixed for the moment of the
// day, turned so their sun stands where the game's does, coloured as the sky dome is, with the land below the horizon and
// a line of trees and roofs on it. Each level is the sky as a surface that rough would mirror it (GGX, as URP reads it).
Shader "Hidden/STBus/EnvBlend"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_SkyA); TEXTURE2D(_SkyB);
            SAMPLER(sampler_SkyA);
            float4 _EnvFace;          // face 0..5, its size in pixels, perceptual roughness, samples
            float4 _EnvMix;           // how much of B, brightness, tree line's height, haze over the land
            float4 _EnvTurn;          // cos and sin of the turn about the vertical: A, B
            float4 _EnvTopA, _EnvTopB, _EnvLowA, _EnvLowB;      // each sky's colour correction at the zenith and at the horizon
            float4 _EnvGround, _EnvHaze;

            float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id); }

            /// The direction a pixel of a cube's face looks in (the layout every graphics API shares).
            float3 FaceDirection(float2 st, int face)
            {
                float2 p = st * 2.0 - 1.0;
                float3 d;
                if (face == 0) d = float3(1.0, -p.y, -p.x);
                else if (face == 1) d = float3(-1.0, -p.y, p.x);
                else if (face == 2) d = float3(p.x, 1.0, p.y);
                else if (face == 3) d = float3(p.x, -1.0, -p.y);
                else if (face == 4) d = float3(p.x, -p.y, 1.0);
                else d = float3(-p.x, -p.y, -1.0);
                return normalize(d);
            }

            float3 Photo(TEXTURE2D_PARAM(tex, smp), float3 d, float2 turn, float lod)
            {
                float3 r = float3(d.x * turn.x - d.z * turn.y, d.y, d.x * turn.y + d.z * turn.x);
                float2 uv = float2(atan2(r.x, r.z) * 0.1591549 + 0.5, asin(clamp(r.y, -1.0, 1.0)) * 0.3183099 + 0.5);
                return SAMPLE_TEXTURE2D_LOD(tex, smp, uv, lod).rgb;
            }

            float3 Sky(float3 d, float lod)
            {
                float3 up = float3(d.x, max(d.y, 0.012), d.z);
                up = normalize(up);
                float high = smoothstep(0.0, 0.65, up.y);
                float3 a = Photo(TEXTURE2D_ARGS(_SkyA, sampler_SkyA), up, _EnvTurn.xy, lod) * lerp(_EnvLowA.rgb, _EnvTopA.rgb, high);
                float3 b = Photo(TEXTURE2D_ARGS(_SkyB, sampler_SkyA), up, _EnvTurn.zw, lod) * lerp(_EnvLowB.rgb, _EnvTopB.rgb, high);
                float3 c = lerp(a, b, _EnvMix.x) * _EnvMix.y;
                // trees and roofs along the horizon, hazy; a blurred look (a high level) blurs their edge
                float az = atan2(d.x, d.z);
                float line_ = _EnvMix.z * (0.55 + 0.2 * sin(az * 7.0 + 1.3) + 0.14 * sin(az * 19.0) + 0.11 * sin(az * 43.0 + 0.7));
                float soft = 0.006 + 0.02 * lod;
                float3 trees = lerp(_EnvGround.rgb * 0.45, _EnvHaze.rgb, 0.35 + 0.5 * _EnvMix.w);
                c = lerp(c, trees, 1.0 - smoothstep(line_ - soft, line_ + soft, d.y));
                // the land, into the haze towards the horizon
                float3 land = lerp(_EnvGround.rgb, trees, exp(min(d.y, 0.0) * 14.0));
                return lerp(c, land, smoothstep(0.004 + soft * 0.3, -0.01 - soft * 0.3, d.y));
            }

            float4 Frag(float4 position : SV_POSITION) : SV_Target
            {
                float3 n = FaceDirection(position.xy / _EnvFace.y, (int)_EnvFace.x);
                float3 sum;
                float rough = _EnvFace.z * _EnvFace.z;
                if (rough < 0.002) sum = Sky(n, 0.0);
                else
                {
                    float3 side = normalize(cross(abs(n.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0), n));
                    float3 fwd = cross(n, side);
                    int count = (int)_EnvFace.w;
                    float weight = 0.0, a2 = rough * rough;
                    float texels = 6.2831853 * 3.1415927 / (512.0 * 256.0);      // solid angle of the photograph's pixel, on average
                    sum = 0.0;
                    for (int i = 0; i < count; i++)
                    {
                        // half vectors spread evenly over the lobe (golden-angle spiral)
                        float u = (i + 0.5) / count;
                        float phi = i * 2.3999632;
                        float cosH = sqrt((1.0 - u) / (1.0 + (a2 - 1.0) * u));
                        float sinH = sqrt(max(0.0, 1.0 - cosH * cosH));
                        float3 h = side * (cos(phi) * sinH) + fwd * (sin(phi) * sinH) + n * cosH;
                        float3 l = 2.0 * cosH * h - n;
                        float nl = dot(n, l);
                        if (nl <= 0.0) continue;
                        float dd = cosH * cosH * (a2 - 1.0) + 1.0;
                        float pdf = a2 / (3.1415927 * dd * dd) * 0.25;           // N.H / V.H is 1: we look straight along n
                        float lod = max(0.0, 0.5 * log2(1.0 / (count * pdf * texels)) + 1.0);
                        sum += Sky(l, min(lod, 7.0)) * nl;
                        weight += nl;
                    }
                    sum /= max(weight, 1e-4);
                }
                #if defined(UNITY_COLORSPACE_GAMMA)
                    sum = pow(max(sum, 0.0), 1.0 / 2.2);       // the game's shaders work in display values: so must their mirror
                #endif
                return float4(min(sum, 60.0), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
