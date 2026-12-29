// Depth of field (DepthOfFieldFx): the land far behind what the camera looks at goes soft, as through a camera's lens. Only
// what is further than the focus blurs, and nothing sharp smears into it: the bus, the road ahead, the cab and its
// instruments stay clear.
Shader "Hidden/STBus/DepthOfField"
{
    HLSLINCLUDE
    #pragma target 3.0
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

    TEXTURE2D(_LensTex); SAMPLER(sampler_LensTex);
    TEXTURE2D(_LensSoft); SAMPLER(sampler_LensSoft);
    float4 _Lens;             // sharp up to (m), fully soft from (m), largest blur (of the height), width / height
    float4 _LensTexel;        // 1 / width, 1 / height of the picture that is read

    struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
    Varyings Vert(uint id : SV_VertexID)
    {
        Varyings o;
        o.positionCS = GetFullScreenTriangleVertexPosition(id);
        o.uv = GetFullScreenTriangleTexCoord(id);
        return o;
    }

    float Soft(float2 uv)
    {
        float d = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
        return saturate((d - _Lens.x) / max(_Lens.y - _Lens.x, 0.1));
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "Half size"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                // the nearest of the four: an edge belongs to what is in front
                float2 o = _LensTexel.xy * 0.5;
                float s = min(min(Soft(i.uv + o), Soft(i.uv - o)), min(Soft(i.uv + float2(o.x, -o.y)), Soft(i.uv + float2(-o.x, o.y))));
                half3 c = SAMPLE_TEXTURE2D_LOD(_LensTex, sampler_LensTex, i.uv, 0).rgb;
                return half4(min(c, 8.0h), s);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Blur"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D_LOD(_LensTex, sampler_LensTex, i.uv, 0);
                float r = _Lens.z * c.a;
                float turn = InterleavedGradientNoise(i.positionCS.xy, 0) * 6.2832;
                half3 sum = c.rgb * (c.a + 0.02h); half all = c.a + 0.02h;
                UNITY_LOOP for (int k = 0; k < 14; k++)
                {
                    float a = k * 2.39996 + turn, far = sqrt((k + 0.7) / 14.0) * r;
                    half4 s = SAMPLE_TEXTURE2D_LOD(_LensTex, sampler_LensTex, i.uv + float2(cos(a) / _Lens.w, sin(a)) * far, 0);
                    sum += s.rgb * s.a; all += s.a;          // sharp things do not smear into the soft ones
                }
                return half4(sum / all, c.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Together"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                half4 sharp = SAMPLE_TEXTURE2D_LOD(_LensTex, sampler_LensTex, i.uv, 0);
                half3 soft = SAMPLE_TEXTURE2D_LOD(_LensSoft, sampler_LensSoft, i.uv, 0).rgb;
                return half4(lerp(sharp.rgb, soft, half(smoothstep(0.02, 0.45, Soft(i.uv)))), sharp.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
