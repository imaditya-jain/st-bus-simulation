// God rays (SunShafts): the open sky round the sun, seen small, drawn out away from the sun in two rounds; what stands
// before it - trees, poles, houses, the bus - leaves dark gaps between the rays. Added over the finished opaque picture,
// less on what is close to the eye (there is little air before it).
Shader "Hidden/STBus/SunShafts"
{
    HLSLINCLUDE
    #pragma target 3.0
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

    TEXTURE2D(_ShaftTex); SAMPLER(sampler_ShaftTex);
    float4 _ShaftSun;         // where the sun is in the picture, width / height, 1 / size of the bright sky round it (of the height)
    float4 _ShaftColour;      // light added; w: metres of air until they show in full
    float _ShaftStep;         // how far towards the sun this round reaches, 0..1

    struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
    Varyings Vert(uint id : SV_VertexID)
    {
        Varyings o;
        o.positionCS = GetFullScreenTriangleVertexPosition(id);
        o.uv = GetFullScreenTriangleTexCoord(id);
        return o;
    }

    float Raw(float2 uv) { return SampleSceneDepth(uv); }
    float Sky(float2 uv)
    {
        #if UNITY_REVERSED_Z
            return Raw(uv) <= 0.0 ? 1.0 : 0.0;
        #else
            return Raw(uv) >= 1.0 ? 1.0 : 0.0;
        #endif
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "Open sky"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float2 d = (i.uv - _ShaftSun.xy) * float2(_ShaftSun.z, 1.0);
                float near = saturate(1.0 - length(d) * _ShaftSun.w);
                return half4((near * near * Sky(i.uv)).xxx, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Draw out"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float2 way = (_ShaftSun.xy - i.uv) * _ShaftStep;
                float start = InterleavedGradientNoise(i.positionCS.xy, 0);
                half sum = 0.0, all = 0.0;
                UNITY_LOOP for (int k = 0; k < 8; k++)
                {
                    float f = (k + start) / 8.0;
                    half w = half(1.0 - 0.6 * f);
                    sum += SAMPLE_TEXTURE2D_LOD(_ShaftTex, sampler_ShaftTex, i.uv + way * f, 0).r * w;
                    all += w;
                }
                return half4((sum / all).xxx, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Lay over"
            Blend One One, Zero One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                half rays = SAMPLE_TEXTURE2D_LOD(_ShaftTex, sampler_ShaftTex, i.uv, 0).r;
                half air = half(saturate(LinearEyeDepth(Raw(i.uv), _ZBufferParams) / _ShaftColour.w));
                // half a step of the small picture's 8 bits: no bands in the sky
                rays += (half(InterleavedGradientNoise(i.positionCS.xy, 1)) - 0.5h) / 255.0h;
                return half4(max(rays, 0.0h) * lerp(0.12h, 1.0h, air) * _ShaftColour.rgb, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
