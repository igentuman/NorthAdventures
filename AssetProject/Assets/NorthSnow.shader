Shader "NorthAdventures/Snow"
{
    Properties
    {
        _MainTex ("Surface", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Strength", Float) = 1
        _Cutoff ("Cutout", Float) = 0
        _Cull ("Cull", Float) = 2
        _Glossiness ("Gloss", Range(0,1)) = 0
        _Metallic ("Metal", Range(0,1)) = 0
        _SnowBias ("Frost on steep surfaces", Float) = 0
        _EmissiveTex ("Runes", 2D) = "black" {}
        [HDR] _EmissionColor ("Rune glow", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull [_Cull]
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex, _BumpMap, _EmissiveTex;
        half4 _Color, _EmissionColor;
        half _Cutoff, _Glossiness, _Metallic, _BumpScale, _SnowBias;
        struct Input
        {
            float2 uv_MainTex;
            float3 worldNormal;
            float3 worldPos;
            INTERNAL_DATA
        };
        float hashCell(float2 cell)
        {
            float3 p = frac(cell.xyx * float3(.1031, .1030, .0973));
            p += dot(p, p.yzx + 33.33);
            return frac((p.x + p.y) * p.z);
        }

        float noiseAt(float2 p)
        {
            float2 cell = floor(p);
            float2 t = frac(p);
            t = t * t * (3 - 2 * t);
            float a = lerp(hashCell(cell), hashCell(cell + float2(1,0)), t.x);
            float b = lerp(hashCell(cell + float2(0,1)), hashCell(cell + 1), t.x);
            return lerp(a, b, t.y);
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            half4 c = tex2D(_MainTex, i.uv_MainTex) * _Color;
            clip(c.a - _Cutoff);
            half3 normal = UnpackScaleNormal(tex2D(_BumpMap, i.uv_MainTex), _BumpScale);
            // Use the mesh slope for coverage so point-filtered normal maps don't stamp pixels into the edge.
            half up = normalize(WorldNormalVector(i, half3(0,0,1))).y;
            float2 p = i.worldPos.xz + i.worldPos.y * float2(.32, .19);
            float2 fine = float2(p.x + p.y, p.x - p.y) * 9;
            half detail = 1 - saturate(length(fwidth(fine)));
            half grain = .65 * (noiseAt(p * 3.2) - .5) + .35 * detail * (noiseAt(fine) - .5);
            half3 runes = tex2D(_EmissiveTex, i.uv_MainTex).rgb;
            half snow = smoothstep(.30, .71, up + _SnowBias + grain * .26);
            snow *= 1 - .6 * max(runes.r, max(runes.g, runes.b));
            half shade = .83 + .09 * grain + .08 * c.r;
            o.Albedo = lerp(c.rgb, half3(.36,.405,.45) * shade, snow);
            o.Normal = normalize(lerp(normal, half3(0,0,1), .95 * snow));
            o.Smoothness = lerp(_Glossiness, .12, snow);
            o.Metallic = _Metallic * (1 - snow);
            o.Emission = runes * _EmissionColor.rgb;
            o.Alpha = c.a;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
