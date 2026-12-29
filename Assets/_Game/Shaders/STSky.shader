// The sky over Vidarbha for ST Bus Sim: a gradient from the horizon to the zenith that DayNight sets for every moment
// of the day (night, blue hour, sunrise and sunset with a warm glow on the sun's side, golden hour, day), the sun and
// the moon with their halos, a star field that twinkles and turns slowly at night, and clouds drifting over a noise
// texture: thin and bright on a fair day, low, dark and complete in the rain, lit orange from below at sunset.
// Lightning lights the clouds from inside. Works with any render pipeline (no lighting is used).
Shader "STBus/Sky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.18, 0.42, 0.85, 1)
        _Horizon ("Horizon", Color) = (0.65, 0.78, 0.92, 1)
        _HorizonSun ("Horizon towards the sun", Color) = (0.95, 0.75, 0.5, 1)
        _Ground ("Below the horizon", Color) = (0.32, 0.30, 0.27, 1)
        _SunDir ("Direction to the sun", Vector) = (0, 0.7, 0.7, 0)
        _MoonDir ("Direction to the moon", Vector) = (0, -0.7, -0.7, 0)
        _SunColor ("Sun", Color) = (1, 0.95, 0.85, 1)
        _SunSize ("Sun size", Range(0.0005, 0.02)) = 0.0012
        _Glow ("Glow around the sun", Range(0, 2)) = 0.6
        _Night ("Night amount", Range(0, 1)) = 0
        _Stars ("Stars", Range(0, 2)) = 1
        _StarSpin ("Star rotation", Float) = 0
        _CloudTex ("Cloud noise (tileable)", 2D) = "gray" {}
        _CloudCover ("Cloud cover", Range(0, 1)) = 0.35
        _CloudDark ("Cloud darkness", Range(0, 1)) = 0.1
        _CloudLight ("Cloud light", Color) = (1, 1, 1, 1)
        _CloudShade ("Cloud shadow side", Color) = (0.6, 0.65, 0.72, 1)
        _CloudOffset ("Cloud drift", Vector) = (0, 0, 0, 0)
        _Flash ("Lightning", Range(0, 1)) = 0
        _Exposure ("Exposure", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Zenith, _Horizon, _HorizonSun, _Ground, _SunColor, _CloudLight, _CloudShade;
            float4 _SunDir, _MoonDir, _CloudOffset;
            float _SunSize, _Glow, _Night, _Stars, _StarSpin, _CloudCover, _CloudDark, _Flash, _Exposure;
            sampler2D _CloudTex;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float3 rotY(float3 d, float a) { float s = sin(a), c = cos(a); return float3(c * d.x + s * d.z, d.y, -s * d.x + c * d.z); }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 sun = normalize(_SunDir.xyz);
                float h = d.y;

                // gradient: horizon band, a warmer horizon on the sun's side, the zenith above
                float2 dh = normalize(d.xz + 1e-5);
                float2 sh = normalize(sun.xz + 1e-5);
                float sunSide = saturate(dot(dh, sh) * 0.5 + 0.5);
                float3 horizon = lerp(_Horizon.rgb, _HorizonSun.rgb, pow(sunSide, 3.0));
                float up = saturate(h);
                float3 col = lerp(horizon, _Zenith.rgb, pow(up, 0.45));
                // the thin bright band just above the horizon (scattering through more air)
                col += horizon * 0.25 * exp(-abs(h) * 18.0) * (1.0 - _Night);
                // below the horizon: haze into the ground colour
                col = lerp(col, _Ground.rgb, saturate(-h * 6.0));

                // sun: disc and glow (Mie scattering) that is bigger and warmer when the sun is low
                float cs = dot(d, sun);
                float lowSun = 1.0 - saturate(sun.y * 3.0);
                col += _SunColor.rgb * _Glow * (pow(saturate(cs), 8.0) * 0.25 + pow(saturate(cs), 64.0) * 0.6) * (0.6 + lowSun);
                float disc = smoothstep(1.0 - _SunSize * 1.6, 1.0 - _SunSize, cs) * step(-0.02, h);

                // moon: a soft white disc and a faint halo
                float3 moon = normalize(_MoonDir.xyz);
                float cm = dot(d, moon);
                float moonDisc = smoothstep(0.99955, 0.99975, cm) * step(0.0, moon.y);
                col += float3(0.6, 0.65, 0.8) * pow(saturate(cm), 200.0) * 0.12 * _Night;

                // stars: a fixed field that turns slowly, twinkling, only where it is dark and clear
                float3 sd = rotY(d, _StarSpin);
                float3 cell = floor(sd * 260.0);
                float star = hash(cell);
                float3 centre = (cell + 0.5) / 260.0;
                float dist = length(sd - normalize(centre));
                float twinkle = 0.65 + 0.35 * sin(_Time.y * (2.0 + star * 5.0) + star * 40.0);
                float starLight = step(0.985, star) * smoothstep(0.0028, 0.0, dist) * twinkle * (star - 0.985) * 70.0;
                col += starLight * _Stars * _Night * (1.0 - _CloudCover) * saturate(h * 4.0);

                // clouds: a dome projection of a tileable noise, two octaves drifting
                float2 uv = d.xz / (h + 0.18) * 0.32 + _CloudOffset.xy;
                float n = tex2D(_CloudTex, uv).r * 0.65 + tex2D(_CloudTex, uv * 2.3 + _CloudOffset.zw).r * 0.35;
                float cover = saturate((n - (1.0 - _CloudCover)) / max(0.05, _CloudCover * 0.6 + 0.08));
                cover *= smoothstep(-0.02, 0.12, h);
                float3 cloudCol = lerp(_CloudShade.rgb, _CloudLight.rgb, saturate(n * 1.3 - 0.1));
                cloudCol += _SunColor.rgb * pow(saturate(cs), 6.0) * 0.5 * (1.0 - _CloudDark);         // silver lining
                cloudCol *= 1.0 - _CloudDark * 0.75;
                cloudCol += _Flash * float3(0.8, 0.85, 1.0) * (0.6 + n);                                  // lightning inside the clouds
                col = lerp(col, cloudCol, cover);
                col += _Flash * 0.15;

                col += _SunColor.rgb * disc * 6.0 * (1.0 - cover);
                col += float3(0.95, 0.95, 0.9) * moonDisc * (1.0 - cover) * saturate(_Night * 1.5 + 0.2);
                return fixed4(col * _Exposure, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
