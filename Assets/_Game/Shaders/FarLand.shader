// The far land on the horizon (FarTerrain): unlit, its colour from the vertex (fields, scrub, wooded hills), lit by a
// simple wrap of the sun and the sky's ambient, with its own aerial haze - much lighter than the scene's fog, so hills
// 2-6 km away stand as blue-grey shapes against the sky instead of vanishing into it.
Shader "STBus/FarLand"
{
    Properties
    {
        _HazeDistance ("Haze distance (m)", Float) = 5000
        _HazeMax ("Haze at most", Range(0, 1)) = 0.8
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _HazeDistance;
                float _HazeMax;
            CBUFFER_END

            struct A { float4 pos : POSITION; float3 n : NORMAL; float4 col : COLOR; };
            struct V { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float4 col : COLOR; float dist : TEXCOORD1; };

            V vert(A i)
            {
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(w);
                o.n = TransformObjectToWorldNormal(i.n);
                o.col = i.col;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    o.col.rgb = SRGBToLinear(o.col.rgb);                // vertex colours are display values
                #endif
                o.dist = distance(w.xz, _WorldSpaceCameraPos.xz);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                Light sun = GetMainLight();
                float3 n = normalize(i.n);
                float wrap = saturate(dot(n, sun.direction) * 0.6 + 0.4);
                half3 lit = i.col.rgb * (sun.color * wrap * 0.75 + SampleSH(n) * 0.6);
                float haze = saturate(1.0 - exp(-i.dist / _HazeDistance)) * _HazeMax;
                return half4(lerp(lit, unity_FogColor.rgb, haze), 1);
            }
            ENDHLSL
        }
    }
}
