Shader "NorthAdventures/StoveFlame"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 local : TEXCOORD0;
            };

            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(vertex);
                o.local = vertex.xyz;
                return o;
            }

            // Evaluate the fire in stove space so the draft follows the runners on a slope.
            float flame(float3 p, float t)
            {
                float h = p.y;
                float rise = h * 6.0 - t * 7.0;
                float x = 4.65 * p.x + .21 * sin(t * 3.2 + p.x * 8.0)
                    + h * (.45 * sin(rise + p.x * 15.0) + .24 * sin(rise * 1.8 + p.z * 5.0));
                float strand = floor(x);
                float phase = strand * 2.4 + t * 5.0;
                float height = .68 + .23 * sin(phase) + .14 * sin(phase * 1.71 + strand);
                float z = p.z - .5 + .13 * sin(strand * 4.0 + rise * .7);
                float2 offset = float2(frac(x) - .5, z * 1.7);
                float taper = h / height;
                float curl = .09 * sin(41.0 * p.x + 2.4 * rise + 4.0 * sin(p.z * 5.0 + rise));
                float core = 1.0 - length(offset) * 1.55 - taper * taper + curl;
                float edge = min(p.x, 1.0 - p.x);
                return saturate(core * 1.65) * smoothstep(.005, .085, edge) * (1.0 - smoothstep(.84, 1.0, h));
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 eye = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1)).xyz;
                float3 ray = normalize(i.local - eye);
                float3 start = saturate(i.local + .5);
                float3 farFace = step(0, ray);
                float3 exits = abs(farFace - start) / max(abs(ray), .00001);
                float distance = min(exits.x, min(exits.y, exits.z));
                float3 delta = ray * (distance / 12.0);
                float3 p = start + delta * .5;
                float density = 0;
                const float3 grid = float3(80, 40, 32);
                [loop]
                for (int j = 0; j < 12; ++j)
                {
                    density += flame((floor(p * grid) + .5) / grid, _Time.y);
                    p += delta;
                }
                float heat = saturate(density * distance * .144);
                float3 color = float3(1.05 * heat, .37 * heat * heat, .042 * pow(heat, 4));
                return half4(color, 0);
            }
            ENDCG
        }
    }
}
