Shader "NorthAdventures/Frost"
{
    Properties
    {
        _MainTex ("Creature texture", 2D) = "white" {}
        _Cutoff ("Alpha cutoff", Float) = 0
        _GlowMap ("Creature emission", 2D) = "black" {}
        _GlowColor ("Creature emission color", Color) = (0, 0, 0, 0)
        _Strength ("Strength", Range(0, 1)) = 1
        [ToggleUI] _SnowOnly ("Settled snow only", Float) = 0
        _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        // The game draws creatures into the G-buffer. A decal over them shares their shadows
        // and torch light, which a transparent layer would miss.
        Tags { "Queue"="AlphaTest+20" "RenderType"="TransparentCutout" "ForceNoShadowCasting"="True" }
        // The native creature shader and the overlay round vertex depths differently.
        Offset -1, -1
        ZTest LEqual
        ZWrite Off
        Cull [_Cull]
        // The alpha channels hold occlusion and smoothness of the creature.
        ColorMask RGB
        CGPROGRAM
        // Small creatures dissolve in the distance, and the frost has to dissolve with them.
        #pragma target 3.0
        #pragma surface surf Standard decal:blend vertex:vert dithercrossfade
        sampler2D _MainTex;
        sampler2D _GlowMap;
        half4 _GlowColor;
        half _Cutoff;
        half _Strength;
        half _SnowOnly;

        struct Input
        {
            float2 uv_MainTex;
            float3 frostUV;
            float3 worldNormal;
            float3 viewDir;
            fixed facing : VFACE;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            // Keep settled snow fixed to the hat when the wearer tilts their head.
            o.frostUV = float3(v.texcoord.xy, v.normal.y);
        }

        half hash(float2 cell)
        {
            float3 p = frac(cell.xyx * float3(.1031, .1030, .0973));
            p += dot(p, p.yzx + 33.33);
            return frac((p.x + p.y) * p.z);
        }

        half noise(float2 p)
        {
            float2 i = floor(p);
            float2 f = p - i;
            f *= f * (3 - 2 * f);
            return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x),
                lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            half4 skin = tex2D(_MainTex, i.uv_MainTex);
            clip(skin.a - _Cutoff);

            // UVs keep the frost on the skin through movement and animation. The grid matches or
            // divides the texels of the creature, so the frost looks like part of its texture.
            float2 cell = floor(i.frostUV.xy * 256);
            float2 uv = cell / 256;
            half grain = lerp(hash(cell), .5, saturate(length(fwidth(i.frostUV.xy * 256)) - .5));
            // Turned against the grid, the noise does not line up into camouflage squares.
            half mottle = .3 * noise(mul(float2x2(.8, -.6, .6, .8), uv) * 29) +
                .35 * noise(mul(float2x2(.6, .8, -.8, .6), uv) * 71 + 7) + .35 * grain;

            if (_SnowOnly > .5)
            {
                half deposit = smoothstep(.44, .91, i.frostUV.z + (mottle - .5) * 1.4);
                o.Albedo = half3(.78, .88, .96);
                o.Smoothness = .3;
                o.Alpha = .8 * deposit * smoothstep(.37, .61, mottle) * _Strength;
                return;
            }

            half3 n = normalize(i.worldNormal) * i.facing;
            half rim = 1 - saturate(dot(n, normalize(i.viewDir)));
            // Snow settles on the back and shoulders, rime grows in patches everywhere else.
            half snow = smoothstep(.5, 1.05, n.y + (mottle - .5) * 1.3);
            half rime = smoothstep(.25, .85, mottle + .12 * n.y + .2 * Luminance(skin.rgb));
            half cover = max(.12 + .4 * rime + .15 * rim * rim, .8 * snow);

            // Keep the gaps between patches as the layer fades.
            cover *= smoothstep(.5, .61, mottle);

            half3 glow = tex2D(_GlowMap, i.uv_MainTex).rgb * _GlowColor.rgb;
            cover *= 1 - saturate(max(glow.r, max(glow.g, glow.b)));

            half3 ice = lerp(half3(.12, .43, .76), half3(.42, .78, 1), rim * rim);
            o.Albedo = lerp(ice, half3(.78, .88, .96), snow);
            o.Smoothness = lerp(.85, .3, snow);
            o.Alpha = .5 * cover * _Strength;
        }
        ENDCG
    }
}
