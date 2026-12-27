Shader "NorthAdventures/Glow"
{
    Properties { _MainTex ("Emission", 2D) = "black" {} }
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
                // Keep the detail and peak intensity of the baked embers.
                if (c.r > c.b)
                    c.rgb = half3(c.b + .06 * (c.r - c.b), max(c.g, .55 * c.r), c.r);
                return c;
            }
            ENDCG
        }
    }
}
