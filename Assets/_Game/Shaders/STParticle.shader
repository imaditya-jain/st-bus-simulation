// Dust, smoke, spray, sparks and insects (VehicleFx, AirFx): soft pictures lit by the sky and the sun, so smoke at night is
// dark and spray under a grey sky is grey (URP's unlit particles had glowed white in the dark). _Glow gives sparks a light
// of their own, added to the picture instead of covering it. Premultiplied, one blend for all of them.
Shader "STBus/Particle"
{
    Properties
    {
        [MainTexture] _BaseMap ("Picture", 2D) = "white" {}
        [MainColor] [HDR] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Glow ("Own light (0 lit by the scene, 1 glows)", Range(0, 1)) = 0
        _NearFade ("Fades out nearer to the eye than (m)", Float) = 1.5
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Glow;
                float _NearFade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 colour : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 colour : COLOR; float3 uvFog : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(p);
                o.uvFog = float3(TRANSFORM_TEX(v.uv, _BaseMap), ComputeFogFactorZ0ToFar(max(-TransformWorldToView(p).z - _ProjectionParams.y, 0.0)));
                half4 c = v.colour * _BaseColor;
                // a puff is lit from all round: the sky above and the ground below, and the sun through it
                half3 light = (SampleSH(half3(0, 1, 0)) + SampleSH(half3(0, -0.3, 0.95))) * 0.5h + GetMainLight().color * 0.33h;
                c.rgb *= lerp(min(light, 1.6h), half3(1, 1, 1), _Glow);
                c.a *= half(saturate((distance(p, GetCameraPositionWS()) - _NearFade * 0.35) / max(_NearFade, 0.01)));
                o.colour = c;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uvFog.xy);
                half a = c.a * saturate(i.colour.a);
                half3 rgb = c.rgb * i.colour.rgb * a;
                rgb = MixFogColor(rgb, unity_FogColor.rgb * (a * (1.0h - _Glow)), i.uvFog.z);
                return half4(rgb, a * (1.0h - _Glow));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
