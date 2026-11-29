#ifndef __VOLUMECLOUD__HLSL__
#define __VOLUMECLOUD__HLSL__

#include "../../../ShaderLibrary/Common.hlsl"
#include "../PostEffectCommon.hlsl"
#include "VolumeCloudUtil.hlsl"

TEXTURE2D(_CloudBackTex);
TEXTURE2D(_CloudTexture);
TEXTURE2D(_WeatherNoiceTex);
TEXTURE2D(_BlueNoiceTex);

TEXTURE3D(_ShapeNoiceTex);
TEXTURE3D(_DetailNoiceTex);

SAMPLER(sampler_CloudBackTex);
SAMPLER(sampler_CloudTexture);
SAMPLER(sampler_WeatherNoiceTex);
SAMPLER(sampler_BlueNoiceTex);
SAMPLER(sampler_ShapeNoiceTex);
SAMPLER(sampler_DetailNoiceTex);

CBUFFER_START(UnityPerMaterial)
float4 _CloudBoxMin;
float4 _CloudBoxMax;

float4 _ShapeWeights;
float4 _DetailWeights;

float4 _SampleShapeOffset;
float _SampleShapeScale;

float4 _SampleDetailOffset;
float _SampleDetailScale;

int _ShapeMarchingCount;
int _LightMarchingCount;
int _LargeStepThreshold;

float _DarknessThreshold;

float _ExtinctionCoefficient;
float _CloudScatter;

float _BlueNoiceScale;

float4 _WindDirection;
float _WindSpeed;

float _DensityOffset;
float _DetailScale;
float _DensityThreshold;
float _DensityMultiplier;

float _CloudCoverage;

float4 _VolumeCloudMainLightDirection;
float4 _VolumeCloudMainLightColor;

int _TextureWidth;
int _TextureHeight;
int _CurrFrameCount;
float4x4 _PreviousViewMatrix;
float _HistoryValid;
CBUFFER_END

float3 VolumeCloudNormalizeWeights(float3 weights)
{
    weights = max(weights, 0);
    float sum = dot(weights, float3(1, 1, 1));
    return sum > 1e-5
        ? weights / sum
        : float3(1.0 / 3.0, 1.0 / 3.0, 1.0 / 3.0);
}

bool GetPreviousCloudUV(float2 uv, out float2 previousUV)
{
    previousUV = uv;
    if (_HistoryValid < 0.5)
    {
        return false;
    }

    float4 posCS = float4(uv * 2.0 - 1.0, 1.0, 1.0);
#if UNITY_UV_STARTS_AT_TOP
    posCS.y *= -1.0;
#endif

    float4 posVS = mul(Inverse(UNITY_MATRIX_P), posCS);
    if (abs(posVS.w) < 1e-6)
    {
        return false;
    }
    posVS /= posVS.w;

    float3 worldDir = mul((float3x3)UNITY_MATRIX_I_V, posVS.xyz);
    if (dot(worldDir, worldDir) < 1e-8)
    {
        return false;
    }
    worldDir = normalize(worldDir);

    // The volumetric cloud history is treated as an infinitely distant layer.
    float3 previousViewDir = mul((float3x3)_PreviousViewMatrix, worldDir);
    float4 previousClip = mul(UNITY_MATRIX_P, float4(previousViewDir, 1.0));
    if (previousClip.w <= 1e-5)
    {
        return false;
    }

    previousUV = previousClip.xy / previousClip.w * 0.5 + 0.5;
#if UNITY_UV_STARTS_AT_TOP
    previousUV.y = 1.0 - previousUV.y;
#endif

    return all(previousUV >= 0.0) && all(previousUV <= 1.0);
}

float2 SampleDensity(float3 currPos, bool enableDetail)
{
    const float densityScale = 0.01;

    float density = 0;
    // 复原体积云的范围信息
    float3 cloudCenter = (_CloudBoxMin + _CloudBoxMax).xyz * 0.5;
    float3 cloudSize = (_CloudBoxMax - _CloudBoxMin).xyz;

    float3 windOffset = _WindDirection.xyz * _WindSpeed * _Time.y * 0.001;
    float3 uvw = currPos * 0.0001 + windOffset * 0.5;

    // 获取体积云的基本形状
    float3 sampleShapeUV = uvw * _SampleShapeScale + _SampleShapeOffset.xyz;
    // 获取低频 Perlin-Worley 和 Worley 噪声
    float4 shapeNoice = SAMPLE_TEXTURE3D(_ShapeNoiceTex, sampler_ShapeNoiceTex, sampleShapeUV);
    // 计算不同频率 Worley 噪声所构成的 FBM 为基础形状添加细节
    // FBM 是一系列噪声的叠加，每一个噪声都有更高的频率和更低的幅度。
    float shapeFBM = dot(
        shapeNoice.gba,
        VolumeCloudNormalizeWeights(_ShapeWeights.rgb));
    // 使用 FBM 重映射体积云的密度
    density = VolumeCloudRemap(shapeNoice.r, saturate(1 - shapeFBM), 1, 0, 1);

    // 获取高度百分比
    float heightGradient = VolumeCloudDensityHeightGradient(
        currPos,
        _CloudBoxMin.y,
        _CloudBoxMax.y);

    // 形状变化因子
    // 圆化云的底部
    float roundButton = saturate(VolumeCloudRemap(heightGradient, 0, 0.07, 0, 1));
    // 圆化云的顶部
    float roundTop = saturate(VolumeCloudRemap(heightGradient, 0.2, 1, 1, 0));
    float roundFac = roundButton * roundTop;
    // 密度变化因子
    float densityOffset = clamp(_DensityOffset, 0.001, 1);
    float densityButton = heightGradient * saturate(
        VolumeCloudRemap(heightGradient, 0, densityOffset, 0, 1));
    float densityTop = saturate(
        VolumeCloudRemap(heightGradient, 1 - densityOffset, 1, 1, 0));
    float densityFac = densityButton * densityTop * 2;

    density *= roundFac * densityFac;

    if(density > 0) {
        // 为体积云添加天气属性
        float2 weatherUV = (currPos.xz - cloudCenter.xz) / max(cloudSize.x, cloudSize.z);
        weatherUV += windOffset;
        // 获取天气纹理, r 通道存取体积云的覆盖百分比，g 通道存取云层降雨的可能性， b 通道存取云的类型
        float4 weatherTex = SAMPLE_TEXTURE2D(_WeatherNoiceTex, sampler_WeatherNoiceTex, weatherUV);
        // 云层覆盖率
        float cloudCoverage = weatherTex.r;
        cloudCoverage = lerp(cloudCoverage, 1, _CloudCoverage);
        cloudCoverage = lerp(0, cloudCoverage, _CloudCoverage);
        density *= cloudCoverage;

        if(density > 0 && enableDetail){
            // 为云添加细节
            float3 sampleDetailUV = uvw * _SampleDetailScale + _SampleDetailOffset.xyz;
            // 获取高频的 Worley 噪声
            float3 detailNoice = SAMPLE_TEXTURE3D(_DetailNoiceTex, sampler_DetailNoiceTex, sampleDetailUV).rgb;
            // 计算 Worley 噪声的FBM
            float detailFBM = dot(
                detailNoice,
                VolumeCloudNormalizeWeights(_DetailWeights.xyz));
            float detailErode = (1 - detailFBM) * densityScale * _DetailScale;
            density -= detailErode;
        }
    }

    density = max(0, density - _DensityThreshold * densityScale) * _DensityMultiplier;

    return density * 0.5;
}

// 从采样点出发，沿光照方向进行raymarching
float LightMarching(float3 currPos, float3 lightDir)
{
    // 总密度
    float sumDensity = 0;
    float transmittance = 1;

    float3 invDir = 1 / lightDir;

    float3 insertInfo = VolumeCloudRayIntersectBox(
        _CloudBoxMin.xyz,
        _CloudBoxMax.xyz,
        currPos,
        invDir);
    int lightMarchingCount = max(_LightMarchingCount, 1);
    float stepSize = insertInfo.z / lightMarchingCount;
    float3 rayStep = lightDir * stepSize;
    if(insertInfo.x != 0){
        [loop]
        for(int i = 0; i < lightMarchingCount; currPos += rayStep, ++i){
            float density = SampleDensity(currPos, true);
            sumDensity += density;
        }
    }

    // 计算透光率
    float absorbance = VolumeCloudAbsorbance(
        _ExtinctionCoefficient,
        sumDensity,
        stepSize);
    // 可选择加入糖粉效应
    transmittance = VolumeCloudBeerLambert(absorbance);

   	// 添加一个阈值来控制亮度
    return _DarknessThreshold + (1 - _DarknessThreshold) * transmittance;
}

// 从相机出发，沿观察方向进行raymarching
float4 VolumeCloudRaymarching(VolumeRay viewRay, float3 lightDir, float linearDepth, float blueNoice)
{
    // 总密度
    float sumDensity = 0;
    // 透光率
    float transmittance = 1;
    // 光照强度
    float3 lightIntensity = 0;

    float3 currPos = viewRay.startPos;
    float3 rayDir = viewRay.dir;

    float cos = dot(rayDir, lightDir);
    float phase = VolumeCloudPhaseHG(cos, _CloudScatter);

    // 相机视线与包围盒相交
    float3 invDir = 1 / rayDir;
    float3 insertInfo = VolumeCloudRayIntersectBox(
        _CloudBoxMin.xyz,
        _CloudBoxMax.xyz,
        currPos,
        invDir);

    // 未相交直接返回 0 光照强度
    if(insertInfo.x == 0 || _ShapeMarchingCount <= 0) {
        return float4(lightIntensity, transmittance);
    }

	// 需要考虑再云内部的情况
    float enterPos = max(0, insertInfo.y);
    // 物体到相机的距离
    currPos += rayDir * enterPos;
    // 考虑物体遮挡情况，选取最小距离
    float marchingLimit = min(linearDepth, insertInfo.z) - enterPos;
    if (marchingLimit <= 0) {
        return float4(lightIntensity, transmittance);
    }

    float stepSize = marchingLimit / _ShapeMarchingCount;
    float3 rayStep = rayDir * stepSize;

    // 蓝噪声优化
    float3 startOffset = (blueNoice - 0.5) * 2 * rayStep;
    currPos += startOffset * _BlueNoiceScale;

    // rayMarching优化
    float densityTest = 0;
    float preDensity = 0;
    int zeroDensityCount = 0;
    [loop]
    for(int i = 0; i < _ShapeMarchingCount; ++i){
        currPos += rayStep;

        // 检测是否进入大步进, 第一次进入大步进
        if(densityTest <= 0){   // 大步进
            densityTest = SampleDensity(currPos, false);

            if(densityTest > 0){
                currPos -= rayStep; // 回退一步，防止漏采样
                --i;
            }
            else{
                currPos += rayStep; // 额外步进一次
                ++i;
            }
        }
        else{   // 普通步进
            // 计算当前点的密度
            float density = SampleDensity(currPos, true);

            if(density > 0){
                zeroDensityCount = 0;

                float lightTransmittance = LightMarching(currPos, lightDir);
                lightIntensity += density * stepSize * transmittance * lightTransmittance;
                // 计算吸光率
                float absorbance = VolumeCloudAbsorbance(
                    _ExtinctionCoefficient,
                    density,
                    stepSize);
                transmittance *= VolumeCloudBeerLambert(absorbance);
                sumDensity += density * stepSize;

                if(transmittance < 0.01) break;
            }
            else if(preDensity <= 0){
                ++zeroDensityCount;
            }

            // 0 密度次数达到阈值清空累计次数，进入大步进
            if(zeroDensityCount >= _LargeStepThreshold){
                zeroDensityCount = 0;
                densityTest = 0;
            }

            preDensity = density;
        }
    }

    lightIntensity *= phase;

    return float4(lightIntensity, transmittance);
}


float4 fragVolumeCloud(Varyings i) : SV_Target
{
    if (any(_CloudBoxMax.xyz <= _CloudBoxMin.xyz)) {
        return float4(0, 0, 0, 1);
    }

#ifndef _FrameBlockOFF
    #ifdef _FrameBlock2X2
    int blockCount = 2;
    #elif _FrameBlock4X4
    int blockCount = 4;
    #else
    int blockCount = 2;
    #endif

    int index = VolumeCloudPixelIndex(
        i.uv,
        _TextureWidth,
        _TextureHeight,
        blockCount);

    if(index != _CurrFrameCount % (blockCount * blockCount))
    {
        float2 previousUV;
        if(GetPreviousCloudUV(i.uv, previousUV))
        {
            return SAMPLE_TEXTURE2D(
                _CloudBackTex,
                sampler_CloudBackTex,
                previousUV);
        }
    }
#endif

    float linearDepth = GetCameraLinearDepth(i.uv);
    float3 posW = GetWorldPosition(i.uv);

    float3 lightDir = _VolumeCloudMainLightDirection.xyz;
    float3 lightColor = _VolumeCloudMainLightColor.rgb;
    lightDir = dot(lightDir, lightDir) > 1e-6
        ? normalize(lightDir)
        : float3(0, 1, 0);

    float blueNoiceOffset = SAMPLE_TEXTURE2D(_BlueNoiceTex, sampler_BlueNoiceTex, i.uv).r;

    float3 cameraPosW = GetCameraPos();
    VolumeRay ray;
    ray.startPos = cameraPosW;
    float3 rayVector = posW.xyz - cameraPosW;
    if (dot(rayVector, rayVector) <= 1e-8) {
        return float4(0, 0, 0, 1);
    }
    ray.dir = normalize(rayVector);
    float4 cloud = 0;
    cloud = VolumeCloudRaymarching(ray, lightDir, linearDepth, blueNoiceOffset);
    if(lightDir.y < 0.1){
        float cos = dot(lightDir, float3(0, -1, 0));
        cloud *= saturate(0.4 - cos);
    }
    cloud.rgb *= lightColor;

    return cloud;
}

float4 fragCompositeCloud(Varyings i) : SV_Target
{
    return SAMPLE_TEXTURE2D(_CloudTexture, sampler_CloudTexture, i.uv);
}

#endif
