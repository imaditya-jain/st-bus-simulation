// Motion blur (MotionBlurFx): the road and the land smeared along the way they cross the screen, as a film camera's open
// shutter smears them. Each pixel's own path comes from its distance and how the camera moved since the last frame. What
// is inside the player's bus (_BlurBus: its box) moves with the camera and stays sharp, and does not smear into the road
// beside it either.
Shader "Hidden/STBus/MotionBlur"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            Name "Motion blur"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

            TEXTURE2D(_BlurSource); SAMPLER(sampler_BlurSource);
            float4x4 _BlurRepro;      // where a point of this picture was in the last one
            float4x4 _BlurBus;        // a point of this picture in the bus's box, -1..1 inside it
            float4 _Blur;             // how much of the way between two frames the shutter is open, longest smear (of the height), samples, width / height
            float4 _BlurSize;         // the picture's width and height in pixels, seed

            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                o.positionCS = GetFullScreenTriangleVertexPosition(id);
                o.uv = GetFullScreenTriangleTexCoord(id);
                return o;
            }

            /// The picture's rows run downwards when it is drawn the way up the screen has it on some graphics APIs.
            float RowsDown()
            {
                #if UNITY_UV_STARTS_AT_TOP
                    return _ProjectionParams.x > 0.0 ? -1.0 : 1.0;
                #else
                    return 1.0;
                #endif
            }

            /// A pixel as a point of the camera's view (x right, y up, z near -1 .. far 1).
            float4 Point(float2 uv, float way)
            {
                float d = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    d = 1.0 - 2.0 * d;
                #else
                    d = 2.0 * d - 1.0;
                #endif
                return float4((uv.x * 2.0 - 1.0), (uv.y * 2.0 - 1.0) * way, d, 1.0);
            }

            float OnBus(float4 p)
            {
                float4 b = mul(_BlurBus, p);
                float3 a = abs(b.xyz / b.w);
                return max(a.x, max(a.y, a.z)) < 1.0 ? 1.0 : 0.0;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float4 centre = SAMPLE_TEXTURE2D_LOD(_BlurSource, sampler_BlurSource, i.uv, 0);
                float way = RowsDown();
                float4 p = Point(i.uv, way);
                float4 q = mul(_BlurRepro, p);
                float2 move = (p.xy - q.xy / max(q.w, 1e-4)) * 0.5 * _Blur.x;
                move.y *= way;
                // no longer than a small part of the picture: a post close by must not become a bar across it
                float len = length(move * float2(_Blur.w, 1.0));
                move *= min(1.0, _Blur.y / max(len, 1e-5));
                if (len * _BlurSize.y < 0.8 || q.w <= 0.0 || OnBus(p) > 0.5) return centre;

                int count = (int)_Blur.z;
                float start = InterleavedGradientNoise(i.positionCS.xy, (int)_BlurSize.z);
                float3 sum = centre.rgb; float count_ = 1.0;
                UNITY_LOOP for (int k = 0; k < count; k++)
                {
                    float2 uv = i.uv + move * ((k + start) / count - 0.5);
                    float ok = (all(uv > 0.0) && all(uv < 1.0)) ? 1.0 - OnBus(Point(uv, way)) : 0.0;
                    sum += SAMPLE_TEXTURE2D_LOD(_BlurSource, sampler_BlurSource, uv, 0).rgb * ok;
                    count_ += ok;
                }
                return float4(sum / count_, centre.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
