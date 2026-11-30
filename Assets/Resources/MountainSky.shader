Shader "Wuxia/Mountain Sky"
{
    Properties
    {
        _Horizon ("Horizon", Color) = (.62, .69, .73, 1)
        _Zenith ("Zenith", Color) = (.30, .46, .61, 1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            struct SkyVertex
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            SkyVertex Vert(float4 position : POSITION)
            {
                SkyVertex output;
                output.position = UnityObjectToClipPos(position);
                output.direction = position.xyz;
                return output;
            }

            half4 _Horizon, _Zenith;

            half4 Frag(SkyVertex input) : SV_Target
            {
                half altitude = normalize(input.direction).y;
                half gradient = smoothstep(-0.65h, 0.60h, altitude);
                return half4(lerp(_Horizon.rgb, _Zenith.rgb, gradient), 1);
            }
            ENDCG
        }
    }
}
