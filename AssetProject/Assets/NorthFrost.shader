Shader "NorthAdventures/Frost"
{
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" }
        // The native creature shader and the overlay round vertex depths differently.
        Offset -1, -1
        ZTest LEqual
        ZWrite Off
        CGPROGRAM
        #pragma surface surf Standard alpha:fade noforwardadd vertex:vert
        #pragma target 3.0
        struct Input
        {
            float2 grainUV;
            float3 worldNormal;
            float3 viewDir;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.grainUV = v.texcoord.xy * 192;
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            // UVs keep the flecks on the skin through movement and animation.
            float3 p = frac(floor(i.grainUV).xyx * float3(.1031, .1030, .0973));
            p += dot(p, p.yzx + 33.33);
            half grain = frac((p.x + p.y) * p.z) - .5;
            grain *= saturate(1 - length(fwidth(i.grainUV)));
            half3 n = normalize(i.worldNormal);
            half rim = 1 - saturate(dot(n, normalize(i.viewDir)));
            half top = smoothstep(.08, .95, n.y + grain * .45);
            o.Albedo = half3(.39, .53, .62);
            o.Smoothness = .48;
            o.Alpha = (.009 + .095 * top + .045 * rim * rim) * (1 + .85 * grain);
        }
        ENDCG
    }
}
