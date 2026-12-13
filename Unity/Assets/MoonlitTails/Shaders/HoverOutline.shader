// Unlit stencil-masked hover outline (URP, Quest & PCVR Single-Pass Instanced friendly).
// Extrudes along the rotation-only world normal so non-uniformly scaled UI cubes get uniform border thickness.
Shader "MoonlitBar/HoverOutline"
{
    Properties
    {
        _OutlineColor ("Outline Color", Color) = (1, 0.902, 0.6, 1)
        _OutlineWidth ("Outline Width (m at 1m)", Range(0, 0.02)) = 0.003
        _MinWidth ("Min Width (m)", Range(0, 0.02)) = 0.0018
        _MaxWidth ("Max Width (m)", Range(0, 0.03)) = 0.006
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+51" "IgnoreProjector"="True" }

        Pass
        {
            Name "HoverOutline"
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Cull Off

            Stencil
            {
                Ref 1
                Comp NotEqual
                Pass Keep
            }

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
                float _MinWidth;
                float _MaxWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float4x4 m = GetObjectToWorldMatrix();
                float3 axisX = SafeNormalize(float3(m[0].x, m[1].x, m[2].x));
                float3 axisY = SafeNormalize(float3(m[0].y, m[1].y, m[2].y));
                float3 axisZ = SafeNormalize(float3(m[0].z, m[1].z, m[2].z));
                float3 dirWS = SafeNormalize(axisX * v.normalOS.x + axisY * v.normalOS.y + axisZ * v.normalOS.z);

                float dist = distance(posWS, GetCameraPositionWS());
                float width = clamp(_OutlineWidth * max(dist, 0.5), _MinWidth, _MaxWidth);
                o.positionCS = TransformWorldToHClip(posWS + dirWS * width);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                return half4(_OutlineColor.rgb, 1.0h);
            }
            ENDHLSL
        }
    }
}
