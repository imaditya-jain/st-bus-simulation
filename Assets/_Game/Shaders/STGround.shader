// The ground near the camera, raised for real (GroundPatch): a fine grid laid over the terrain, each point lifted by the
// height of the soil, stones, tufts or leaves in the layers painted there. It is shaded exactly as URP's terrain shades the
// same place (same pictures, tiling, weights and normals), so where the patch ends nothing shows. Drawn just before the
// terrain, which it hides, so the ground is not shaded twice; where nothing may rise (paving, buildings, rivers) and at
// its rim it sinks under the terrain instead of ending.
Shader "STBus/Ground"
{
    Properties
    {
        [NoScaleOffset] _Raise ("Heights of the four layers", 2D) = "gray" {}
        [NoScaleOffset] _Control ("Layer weights (from the terrain)", 2D) = "red" {}
        [NoScaleOffset] _Splat0 ("Layer 0", 2D) = "gray" {}
        [NoScaleOffset] _Splat1 ("Layer 1", 2D) = "gray" {}
        [NoScaleOffset] _Splat2 ("Layer 2", 2D) = "gray" {}
        [NoScaleOffset] _Splat3 ("Layer 3", 2D) = "gray" {}
        [NoScaleOffset] _Normal0 ("Normal 0", 2D) = "bump" {}
        [NoScaleOffset] _Normal1 ("Normal 1", 2D) = "bump" {}
        [NoScaleOffset] _Normal2 ("Normal 2", 2D) = "bump" {}
        [NoScaleOffset] _Normal3 ("Normal 3", 2D) = "bump" {}
        [NoScaleOffset] _HeightMap ("Terrain heights", 2D) = "black" {}
        [NoScaleOffset] _LandNormal ("Terrain normals", 2D) = "gray" {}
        [NoScaleOffset] _Free ("Where the ground may rise", 2D) = "black" {}
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float4 _Patch;          // the grid's middle x, z; 1 / width of the _Free picture (m); level of _Raise to read
        float4 _Tile;           // the terrain tile: x, lowest height, z, size
        float4 _TileInfo;       // metres for a full height value, heights per side, weights per side, 0
        float4 _Tiling;         // 1 / metres one picture of each layer covers
        float4 _Amount;         // metres each layer rises at most
        float4 _BumpScales;
        half4 _Tint0, _Tint1, _Tint2, _Tint3;       // colour of the layer, its smoothness
    CBUFFER_END

    TEXTURE2D(_Raise);      SAMPLER(sampler_Raise);
    TEXTURE2D(_Control);    SAMPLER(sampler_Control);
    TEXTURE2D(_Free);       SAMPLER(sampler_Free);
    TYPED_TEXTURE2D(float4, _HeightMap);

    float LandAt(int2 c) { return UnpackHeightmap(_HeightMap.Load(int3(c, 0))); }

    float2 WeightsUv(float2 tile) { return (tile * (_TileInfo.z - 1.0) + 0.5) / _TileInfo.z; }
    half4 Even(half4 w) { return w / (dot(w, half4(1, 1, 1, 1)) + 1e-4h); }

    /// The raised ground at a point of the grid (x, z metres from its middle; y 1 inside, 0 at the rim).
    float3 Ground(float3 v, out float2 tile, out half relief, out half show)
    {
        // a grid reaching over two tiles is drawn once for each, the points beyond a tile drawn in to its edge
        float2 xz = clamp(_Patch.xy + v.xz, _Tile.xz, _Tile.xz + _Tile.w);
        tile = (xz - _Tile.xz) / _Tile.w;
        float2 g = tile * (_TileInfo.y - 1.0);
        float2 c = min(floor(g), _TileInfo.y - 2.0), f = g - c;
        int2 k = int2(c);
        float4 h = float4(LandAt(k), LandAt(k + int2(1, 0)), LandAt(k + int2(0, 1)), LandAt(k + int2(1, 1))) * _TileInfo.x;
        // the terrain cuts each cell along one diagonal or the other: the higher of the two is never under it
        float a = f.x > f.y ? h.x + (h.y - h.x) * f.x + (h.w - h.y) * f.y : h.x + (h.z - h.x) * f.y + (h.w - h.z) * f.x;
        float b = f.x + f.y < 1.0 ? h.x + (h.y - h.x) * f.x + (h.z - h.x) * f.y : h.w + (h.z - h.w) * (1.0 - f.x) + (h.y - h.w) * (1.0 - f.y);
        float twist = abs(h.x + h.w - h.y - h.z) * 0.5;

        half free = half(SAMPLE_TEXTURE2D_LOD(_Free, sampler_Free, xz * _Patch.z, 0).r * saturate(1.6 - twist * 8.0) * saturate(v.y));
        show = smoothstep(0.30h, 0.95h, free);
        half4 w = Even(SAMPLE_TEXTURE2D_LOD(_Control, sampler_Control, WeightsUv(tile), 0));
        float2 m = tile * _Tile.w;
        half4 rise = half4(SAMPLE_TEXTURE2D_LOD(_Raise, sampler_Raise, m * _Tiling.x, _Patch.w).r, SAMPLE_TEXTURE2D_LOD(_Raise, sampler_Raise, m * _Tiling.y, _Patch.w).g,
                           SAMPLE_TEXTURE2D_LOD(_Raise, sampler_Raise, m * _Tiling.z, _Patch.w).b, SAMPLE_TEXTURE2D_LOD(_Raise, sampler_Raise, m * _Tiling.w, _Patch.w).a);
        relief = dot(w, rise);
        float up = dot(w * rise, half4(_Amount)) * show + 0.01 - 0.4 * (1.0 - smoothstep(0.02, 0.30, free));
        return float3(xz.x, _Tile.y + max(a, b) + up, xz.y);
    }

    /// Its place on the screen, its depth drawn a little towards the eye: the terrain is drawn coarser with distance and
    /// would show through (2 % of the distance is worth about 7 cm of height, whatever the distance).
    float4 Place(float3 p, half show)
    {
        float4 c = TransformWorldToHClip(p);
        float4 q = TransformWorldToHClip(lerp(p, GetCameraPositionWS(), 0.02 * saturate(show * 4.0)));
        if (q.w > 0.1) c.z = q.z / q.w * c.w;
        return c;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry-101" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Splat0);     SAMPLER(sampler_Splat0);
            TEXTURE2D(_Splat1);
            TEXTURE2D(_Splat2);
            TEXTURE2D(_Splat3);
            TEXTURE2D(_Normal0);    SAMPLER(sampler_Normal0);
            TEXTURE2D(_Normal1);
            TEXTURE2D(_Normal2);
            TEXTURE2D(_Normal3);
            TEXTURE2D(_LandNormal); SAMPLER(sampler_LandNormal);
            TEXTURE2D(_Mask0);      SAMPLER(sampler_Mask0);      // the layers' own masks: here only how dark their hollows are, on average
            TEXTURE2D(_Mask1);
            TEXTURE2D(_Mask2);
            TEXTURE2D(_Mask3);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 tile : TEXCOORD0;             // place in the tile 0..1; height of the relief 0..1, how much of it there is
                float4 positionFog : TEXCOORD1;
                half4 hollow : TEXCOORD2;            // each layer's average ambient occlusion: as bright as the terrain beside it
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings o;
                half relief, show;
                float2 tile;
                float3 p = Ground(positionOS, tile, relief, show);
                o.positionCS = Place(p, show);
                o.tile = float4(tile, relief, show);
                o.hollow = half4(SAMPLE_TEXTURE2D_LOD(_Mask0, sampler_Mask0, float2(0.5, 0.5), 12).g, SAMPLE_TEXTURE2D_LOD(_Mask1, sampler_Mask0, float2(0.5, 0.5), 12).g,
                                 SAMPLE_TEXTURE2D_LOD(_Mask2, sampler_Mask0, float2(0.5, 0.5), 12).g, SAMPLE_TEXTURE2D_LOD(_Mask3, sampler_Mask0, float2(0.5, 0.5), 12).g);
                o.positionFog = float4(p, ComputeFogFactorZ0ToFar(max(-TransformWorldToView(p).z - _ProjectionParams.y, 0.0)));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 pos = i.positionFog.xyz;
                float2 m = i.tile.xy * _Tile.w;
                float2 u0 = m * _Tiling.x, u1 = m * _Tiling.y, u2 = m * _Tiling.z, u3 = m * _Tiling.w;
                half4 w = Even(SAMPLE_TEXTURE2D(_Control, sampler_Control, WeightsUv(i.tile.xy)));
                half3 albedo = SAMPLE_TEXTURE2D(_Splat0, sampler_Splat0, u0).rgb * _Tint0.rgb * w.r + SAMPLE_TEXTURE2D(_Splat1, sampler_Splat0, u1).rgb * _Tint1.rgb * w.g
                             + SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, u2).rgb * _Tint2.rgb * w.b + SAMPLE_TEXTURE2D(_Splat3, sampler_Splat0, u3).rgb * _Tint3.rgb * w.a;
                half3 bump = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal0, sampler_Normal0, u0), half(_BumpScales.x)) * w.r
                           + UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal1, sampler_Normal0, u1), half(_BumpScales.y)) * w.g
                           + UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2, sampler_Normal0, u2), half(_BumpScales.z)) * w.b
                           + UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal3, sampler_Normal0, u3), half(_BumpScales.w)) * w.a;
                bump.z += 0.01h;
                bump = normalize(bump);
                half3 n = normalize(half3(SAMPLE_TEXTURE2D(_LandNormal, sampler_LandNormal, (i.tile.xy * (_TileInfo.y - 1.0) + 0.5) / _TileInfo.y).rgb * 2.0 - 1.0));
                half3 t = cross(half3(0, 0, 1), n);
                half3 normal = normalize(bump.x * -t + bump.y * cross(n, t) + bump.z * n);

                // the hollows between clods and stones are darker, their tops lighter; the same brightness on average
                half relief = half(i.tile.z), show = half(i.tile.w);
                albedo *= lerp(1.0h, clamp(0.66h + 0.68h * relief, 0.6h, 1.2h), show);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo; s.smoothness = dot(w, half4(_Tint0.a, _Tint1.a, _Tint2.a, _Tint3.a)); s.occlusion = dot(w, i.hollow); s.normalTS = half3(0, 0, 1); s.alpha = 1.0h;
                InputData d = (InputData)0;
                d.positionWS = pos;
                d.positionCS = i.positionCS;
                d.normalWS = normal;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(pos);
                d.shadowCoord = TransformWorldToShadowCoord(pos);
                d.bakedGI = SampleSH(normal);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);
                half3 colour = half3(UniversalFragmentPBR(d, s).rgb);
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
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Vert(float3 positionOS : POSITION) : SV_POSITION
            {
                half relief, show; float2 tile;
                float3 p = Ground(positionOS, tile, relief, show);
                return Place(p, show);
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    Fallback Off
}
