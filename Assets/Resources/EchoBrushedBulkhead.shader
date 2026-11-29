Shader "Echo/Brushed Bulkhead"
{
    Properties
    {
        _Color ("Steel Tint", Color) = (.5,.53,.56,1)
        _Metallic ("Metallic", Range(0,1)) = .55
        _Glossiness ("Smoothness", Range(0,1)) = .48
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 250

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:bulkheadVertex
        #pragma target 3.0

        fixed4 _Color;
        half _Metallic;
        half _Glossiness;

        struct Input
        {
            float3 partPosition;
            float3 partNormal;
        };

        void bulkheadVertex(inout appdata_full vertex, out Input data)
        {
            UNITY_INITIALIZE_OUTPUT(Input, data);
            data.partPosition = vertex.vertex.xyz;
            data.partNormal = vertex.normal;
        }

        float grainHash(float2 cell)
        {
            return frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
        }

        float brushGrain(float2 position, float2 frequency)
        {
            float2 uv = position * frequency;
            float2 cell = floor(uv);
            float2 blend = frac(uv);
            blend = blend * blend * (3 - 2 * blend);
            float low = lerp(grainHash(cell), grainHash(cell + float2(1, 0)), blend.x);
            float high = lerp(grainHash(cell + float2(0, 1)), grainHash(cell + 1), blend.x);
            float2 footprint = fwidth(uv);
            float visibility = 1 - smoothstep(.35, 1.25, max(footprint.x, footprint.y));
            return (lerp(low, high, blend.y) - .5) * visibility;
        }

        void surf(Input data, inout SurfaceOutputStandard surface)
        {
            float3 axis = abs(normalize(data.partNormal));
            float3 p = data.partPosition;
            // X-facing and Z-facing walls both use the vertical coordinate across the grain.
            float2 plate = float2(p.x + p.z, lerp(p.y, p.z, step(.9, axis.y)));
            float grain = brushGrain(plate, float2(6, 108)) * .66
                        + brushGrain(plate, float2(14, 410)) * .34;
            half bevel = saturate((1 - max(axis.x, max(axis.y, axis.z))) * 3);

            // Keep the geometric normal intact. Brushing varies tint and gloss only.
            surface.Albedo = _Color.rgb * (1 + .17 * grain + .10 * bevel);
            surface.Metallic = _Metallic;
            surface.Smoothness = saturate(_Glossiness + .13 * grain + .11 * bevel);
            surface.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
