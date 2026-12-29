// Small painted things: road studs, guide posts, manhole covers, the bus's marker lamps and reflectors (RoadDetail,
// BusDetail). One material for all of them, the colour in the vertices; their alpha says how they answer light:
//   0          plain paint, plastic or metal
//   0.1 - 0.5  a reflector: throws the headlamps' light back where it came from, so it shines to the driver and is dull
//              from anywhere else
//   0.6 - 1    a lamp, lit while the bus's lamps are on
Shader "STBus/Reflector"
{
    Properties { _Smoothness ("Smoothness", Range(0, 1)) = 0.35 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half _Smoothness;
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
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float4 _STBeamAt;       // the headlamps: where, how strong (0 off)
            float4 _STBeamDir;      // which way, the cosine of the cone's half angle
            float4 _STLamps;        // x: the bus's lamps are on

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 colour : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 colour : COLOR; float4 positionFog : TEXCOORD0; half4 normalGlow : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(p);
                o.positionFog = float4(p, ComputeFogFactorZ0ToFar(max(-TransformWorldToView(p).z - _ProjectionParams.y, 0.0)));
                o.colour = v.colour;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    o.colour.rgb = o.colour.rgb * (o.colour.rgb * (o.colour.rgb * 0.305306011h + 0.682171111h) + 0.012522878h);     // vertex colours are display values
                #endif
                // a reflector's glow: in the beam, facing the lamps, the eye close to the line back to them; it falls off
                // slower than the light (the lamps reach it at a flat angle and all of it comes back)
                float3 fromLamp = p - _STBeamAt.xyz;
                float far = max(length(fromLamp), 0.5);
                fromLamp /= far;
                half spot = half(smoothstep(_STBeamDir.w - 0.06, _STBeamDir.w + 0.12, dot(fromLamp, _STBeamDir.xyz)));
                half facing = half(saturate(-dot(n, fromLamp) * 2.5));
                half back = half(saturate((dot(fromLamp, normalize(p - GetCameraPositionWS())) - 0.90) * 12.0));
                half reflector = v.colour.a > 0.05h && v.colour.a < 0.55h ? v.colour.a * 2.0h : 0.0h;
                half lamp = v.colour.a >= 0.55h ? half(_STLamps.x) : 0.0h;
                o.normalGlow = half4(half3(n), reflector * spot * facing * back * half(_STBeamAt.w) / (1.0h + half(far * far) * 0.00025h) + lamp * 2.4h);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 pos = i.positionFog.xyz;
                SurfaceData s = (SurfaceData)0;
                s.albedo = i.colour.rgb; s.smoothness = _Smoothness; s.occlusion = 1; s.normalTS = half3(0, 0, 1); s.alpha = 1;
                s.emission = i.colour.rgb * i.normalGlow.w;
                InputData d = (InputData)0;
                d.positionWS = pos;
                d.positionCS = i.positionCS;
                d.normalWS = NormalizeNormalPerPixel(i.normalGlow.xyz);
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(pos);
                d.shadowCoord = TransformWorldToShadowCoord(pos);
                d.bakedGI = SampleSH(d.normalWS);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);
                return half4(MixFog(half3(UniversalFragmentPBR(d, s).rgb), i.positionFog.w), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    Fallback Off
}
