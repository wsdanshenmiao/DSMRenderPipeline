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
