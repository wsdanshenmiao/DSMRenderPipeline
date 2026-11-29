#ifndef __LIGHTINPUT__HLSL__
#define __LIGHTINPUT__HLSL__

#define MAX_DIRECTIONAL_LIGHT_COUNT 4
#define MAX_OTHER_LIGHT_COUNT 256

CBUFFER_START(_DSMLight)
    int _DirectionalLightCount;
    int _OtherLightCount;
CBUFFER_END

struct DirectionalLightData
{
    float4 color;
    float4 direction;
    float4 shadowData;
};

struct OtherLightData
{
    float4 color;
    float4 direction;
    float4 positionAndRange;
    float4 shadowData;
    float4 spotAngle;
};

StructuredBuffer<DirectionalLightData> _DirectionalLightDatas;
StructuredBuffer<OtherLightData> _OtherLightDatas;

#endif
