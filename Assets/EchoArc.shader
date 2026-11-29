Shader "Echo/Stun Arc"
{
    Properties
    {
        _MainTex ("Arc atlas", 2D) = "black" {}
        _Frame ("Frame scale and offset", Vector) = (.25,.25,0,.75)
        _Tint ("Discharge color", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Frame, _Tint;
            struct Vertex { float4 position : POSITION; float2 uv : TEXCOORD0; };
            struct Fragment { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            Fragment vert(Vertex input)
            {
                Fragment output;
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv * _Frame.xy + _Frame.zw;
                return output;
            }
            fixed4 frag(Fragment input) : SV_Target
            {
                return tex2D(_MainTex, input.uv) * _Tint;
            }
            ENDCG
        }
    }
}
