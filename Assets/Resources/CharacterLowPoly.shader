// Flat-shaded, vertex-coloured shader for the procedural low-poly characters.
// Soft half-lambert from the main light with a generous ambient floor, so the characters
// still read in the dim lobby. Single-pass-instanced / multiview safe (Quest).
Shader "CommodoreCircuit/CharacterLowPoly"
{
    Properties
    {
        _Ambient ("Ambient Floor", Range(0, 1)) = 0.5
        _Tint ("Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Ambient;
                half4 _Tint;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                Light light = GetMainLight();
                half3 n = normalize(input.normalWS);
                half ndl = saturate(dot(n, light.direction) * 0.5h + 0.5h);
                half shade = lerp(_Ambient, 1.0h, ndl * ndl);
                // Keep a little of the light's tint, but never let a dark lobby black the character out.
                half3 tint = lerp(half3(1, 1, 1), saturate(light.color), 0.35h);
                return half4(input.color.rgb * _Tint.rgb * shade * tint, 1.0h);
            }
            ENDHLSL
        }
    }
}
