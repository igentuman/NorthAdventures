Shader "NorthAdventures/Leaves"
{
    Properties
    {
        _MainTex ("Leaves or bark", 2D) = "white" {}
        [ToggleUI] _Bark ("Yggdrasil bark", Float) = 0
    }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half _Bark;
            half4 frag(v2f_img i) : SV_Target
            {
                half4 c = tex2D(_MainTex, i.uv);
                if (_Bark > .5)
                {
                    // Frost catches the light ridges of the bark and leaves the cracks dark.
                    half ridge = sqrt(Luminance(c.rgb));
                    half3 rime = half3(.72,.86,.97) * saturate(.38 + 1.5 * ridge);
                    c.rgb = lerp(c.rgb, rime, smoothstep(.17, .32, ridge));
                    return c;
                }
                // Pine needles and bark share an atlas. Preserve bark, twigs and alpha.
                half leaf = smoothstep(0.01, 0.18, (c.g - c.r) / max(c.g, 0.001));
                half light = saturate(sqrt(c.g) * 1.65);
                half3 frost = lerp(half3(.15,.21,.24), half3(.88,.93,.97), light);
                c.rgb = lerp(c.rgb, frost, leaf);
                return c;
            }
            ENDCG
        }
    }
}
