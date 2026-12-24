Shader "NorthAdventures/Leaves"
{
    Properties { _MainTex ("Leaves", 2D) = "white" {} }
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
            half4 frag(v2f_img i) : SV_Target
            {
                half4 c = tex2D(_MainTex, i.uv);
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
