Shader "Game/URP/PlayerSilhouette"
{
    Properties
    {
        _RimColor ("Rim Color", Color) = (0.35, 0.96, 1.0, 0.95)
        _CoreColor ("Core Color", Color) = (0.12, 0.72, 0.92, 0.34)
        _RimPower ("Rim Power", Range(0.5, 6.0)) = 2.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "PlayerOccludedSilhouette"

            ZTest Greater
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RimColor;
                half4 _CoreColor;
                half _RimPower;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 normalWS = normalize(input.normalWS);
                half3 viewDirWS = normalize(GetWorldSpaceViewDir(input.positionWS));
                half ndotv = saturate(dot(normalWS, viewDirWS));
                half rim = pow(1.0h - ndotv, max(0.01h, _RimPower));
                half4 col = lerp(_CoreColor, _RimColor, rim);
                col.a = saturate(max(_CoreColor.a, _RimColor.a * rim));
                return col;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
