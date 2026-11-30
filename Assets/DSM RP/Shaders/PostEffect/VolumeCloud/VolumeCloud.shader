Shader "DSM RP/VolumeCloud"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 100

        HLSLINCLUDE
        #pragma multi_compile _FrameBlockOFF _FrameBlock2X2 _FrameBlock4X4
        #include "VolumeCloud.hlsl"
        ENDHLSL

        Pass
        {
            // 全分辨率体积云步进
            // RGB为预乘辐射 Alpha为剩余透射率
            Name "VolumeCloudRaymarch"
            Cull Off
            ZTest Always
            ZWrite Off
            Blend Off

            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex DefaultPostEffectVertex
            #pragma fragment fragVolumeCloud
            ENDHLSL
        }

        Pass
        {
            // 构建用于云剔除的低分辨率最大深度
            Name "VolumeCloudConservativeDepth"
            Cull Off
            ZTest Always
            ZWrite Off
            Blend Off

            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex DefaultPostEffectVertex
            #pragma fragment fragConservativeDepth
            ENDHLSL
        }

        Pass
        {
            // One/SrcAlpha执行场景乘透射率再加云辐射
            Name "VolumeCloudComposite"
            Cull Off
            ZTest Always
            ZWrite Off
            Blend One SrcAlpha
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex DefaultPostEffectVertex
            #pragma fragment fragCompositeCloud
            ENDHLSL
        }
    }

    Fallback Off
}
