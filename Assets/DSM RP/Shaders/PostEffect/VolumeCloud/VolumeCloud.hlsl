#ifndef __VOLUMECLOUD__HLSL__
#define __VOLUMECLOUD__HLSL__

#include "../../../ShaderLibrary/Common.hlsl"
#include "../PostEffectCommon.hlsl"
#include "VolumeCloudUtil.hlsl"

/*
 * 全屏体积云渲染
 * RGB保存沿视线积分后的云辐射
 * Alpha保存剩余透射率
 * 合成Pass依赖该布局
 * 当前实现借鉴Horizon但不是Nubis的直接移植
 */
TEXTURE2D(_CloudBackTex);
TEXTURE2D(_CloudTexture);
TEXTURE2D(_WeatherNoiceTex);
TEXTURE2D(_BlueNoiceTex);
TEXTURE2D(_ConservativeDepthTexture);
TEXTURE2D(_CloudProfileLut);
TEXTURE2D(_CurlNoiseTex);

TEXTURE3D(_ShapeNoiceTex);
TEXTURE3D(_DetailNoiceTex);

SAMPLER(sampler_CloudBackTex);
SAMPLER(sampler_CloudTexture);
SAMPLER(sampler_WeatherNoiceTex);
SAMPLER(sampler_BlueNoiceTex);
SAMPLER(sampler_CloudProfileLut);
SAMPLER(sampler_CurlNoiseTex);
SAMPLER(sampler_ShapeNoiceTex);
SAMPLER(sampler_DetailNoiceTex);

CBUFFER_START(UnityPerMaterial)
float4 _CloudShellCenter;
float _CloudShellInnerRadius;
float _CloudShellOuterRadius;
float _CloudShellMinHeight;
float _CloudShellMaxHeight;
float _CloudWeatherTileSize;

float4 _ShapeWeights;
float4 _DetailWeights;

float4 _SampleShapeOffset;
float _SampleShapeScale;

float4 _SampleDetailOffset;
float _SampleDetailScale;

int _ShapeMarchingCount;
int _LightMarchingCount;
int _LargeStepThreshold;

float _ExtinctionCoefficient;
float _CloudScatter;

float _BlueNoiceScale;
float _CurlNoiseScale;
float _CurlNoiseStrength;
float2 _CurlNoiseSpeed;

float4 _WindDirection;
float _WindSpeed;
float _WindHeightShear;

float _DensityMultiplier;
float _CloudCoverage;

float4 _VolumeCloudMainLightDirection;
float4 _VolumeCloudMainLightColor;
float4 _CloudAmbientTopColor;
float4 _CloudAmbientBottomColor;
float _MultipleScatteringStrength;
float _MultipleScatteringExtinction;
float _LightTransmittanceCutoff;

float _NearStepSize;
float _FarStepSize;
float _StepDistanceScale;
float _MaxViewMarchDistance;
float _ViewTransmittanceCutoff;
float _DepthCullBias;

int _TextureWidth;
int _TextureHeight;
int _CurrFrameCount;
float4x4 _PreviousViewMatrix;
float _HistoryValid;
float _TemporalBlend;
float4 _DepthCullSourceSize;
float _DepthTileSize;
CBUFFER_END

float3 VolumeCloudNormalizeWeights(float3 weights)
{
    weights = max(weights, 0);
    float sum = dot(weights, float3(1, 1, 1));
    return sum > 1e-5
        ? weights / sum
        : float3(1.0 / 3.0, 1.0 / 3.0, 1.0 / 3.0);
}

float3 GetPreviousCloudUV(float2 uv)
{
    if (_HistoryValid < 0.5)
    {
        return float3(0, uv);
    }

    float4 posCS = float4(uv * 2.0 - 1.0, 1.0, 1.0);
#if UNITY_UV_STARTS_AT_TOP
    posCS.y *= -1.0;
#endif

    float4 posVS = mul(Inverse(UNITY_MATRIX_P), posCS);
    if (abs(posVS.w) < 1e-6)
    {
        return float3(0, uv);
    }
    posVS /= posVS.w;

    float3 worldDir = mul((float3x3)UNITY_MATRIX_I_V, posVS.xyz);
    if (dot(worldDir, worldDir) < 1e-8)
    {
        return float3(0, uv);
    }
    worldDir = normalize(worldDir);

    // 历史纹理没有云代表深度
    // 这里根据当前UV重建射线并旋转到上一帧视图
    // 等价于把云层视作无限远
    // 因此该重投影无法补偿相机平移
    float3 previousViewDir = mul((float3x3)_PreviousViewMatrix, worldDir);
    float4 previousClip = mul(UNITY_MATRIX_P, float4(previousViewDir, 1.0));
    if (previousClip.w <= 1e-5)
    {
        return float3(0, uv);
    }

    float2 previousUV = previousClip.xy / previousClip.w * 0.5 + 0.5;
#if UNITY_UV_STARTS_AT_TOP
    previousUV.y = 1.0 - previousUV.y;
#endif

    bool valid =
        all(previousUV >= 0.0) &&
        all(previousUV <= 1.0);
    return float3(valid ? 1.0 : 0.0, previousUV);
}

struct CloudWeather
{
    float coverage;
    float precipitation;
    float cloudType;
};

struct CloudDensitySample
{
    float density;
};

struct CloudLighting
{
    float3 direct;
    float3 ambient;
    float3 secondary;
};

CloudDomainInterval IntersectCloudDomain(
    float3 origin,
    float3 direction)
{
    return IntersectSphereShell(
        origin,
        direction,
        _CloudShellCenter.xyz,
        _CloudShellInnerRadius,
        _CloudShellOuterRadius,
        _CloudShellMinHeight,
        _CloudShellMaxHeight);
}

CloudWeather SampleCloudWeather(float3 position)
{
    float3 windOffset = _WindDirection.xyz * _WindSpeed * _Time.y * 0.001;
    // 天气按绝对世界XZ坐标采样
    // 移动相机球壳不会拖动天气图案
    float2 weatherUV =
        position.xz / max(_CloudWeatherTileSize, 1.0) +
        windOffset.xz * 0.5;
    float4 weatherTex = SAMPLE_TEXTURE2D_LOD(
        _WeatherNoiceTex,
        sampler_WeatherNoiceTex,
        weatherUV,
        0);

    CloudWeather weather;
    // R为覆盖率 G为降水量 B为云型
    weather.coverage = saturate(weatherTex.r);
    weather.precipitation = saturate(weatherTex.g);
    weather.cloudType = saturate(weatherTex.b);
    return weather;
}

float3 GetCloudTypeWeights(float cloudType)
{
    float t = saturate(cloudType);
    // 0为层云 0.5为积云 1为积雨云
    float first = saturate(1.0 - t * 2.0);
    float third = saturate((t - 0.5) * 2.0);
    float middle = 1.0 - first - third;
    return float3(first, middle, third);
}

float SampleCloudProfile(float heightFraction, float3 profileWeights)
{
    // X取归一化高度 Y固定为0.5
    // R G B分别存储三种垂直廓线
    float4 profiles = SAMPLE_TEXTURE2D_LOD(
        _CloudProfileLut,
        sampler_CloudProfileLut,
        float2(saturate(heightFraction), 0.5),
        0);
    return dot(profiles.rgb, profileWeights);
}

float3 ApplyCurlDistortion(float3 normalizedSamplePosition)
{
    // Curl只扰动细节采样坐标
    // 形状和天气保持稳定避免整团云刚体式滑动
    float2 curlUV =
        normalizedSamplePosition.xy *
        _CurlNoiseScale +
        _Time.y * _CurlNoiseSpeed;
    float2 curl = SAMPLE_TEXTURE2D_LOD(
        _CurlNoiseTex,
        sampler_CurlNoiseTex,
        curlUV,
        0).rg;
    curl = curl * 2.0 - 1.0;
    return float3(curl.x, 0, curl.y) * _CurlNoiseStrength;
}

float SampleShapeNoises(float3 uvw)
{
    float3 sampleShapeUV = uvw * _SampleShapeScale + _SampleShapeOffset.xyz;
    float4 shapeNoise = SAMPLE_TEXTURE3D_LOD(
        _ShapeNoiceTex,
        sampler_ShapeNoiceTex,
        sampleShapeUV,
        0);
    // GBA的Worley通道侵蚀R的Perlin-Worley
    // Remap把侵蚀结果转换为基础密度并将空白区域截断为零
    float shapeFBM = dot(shapeNoise.gba, VolumeCloudNormalizeWeights(_ShapeWeights.rgb));
    return saturate(VolumeCloudRemap(shapeNoise.r, shapeFBM - 1.0, 1, 0, 1));
}

float SampleDetailNoise(float3 uvw)
{
    // 基础形状产生密度后才计算细节
    // 光照步进探测可以走更便宜的仅形状路径
    float3 curlOffset = ApplyCurlDistortion(uvw);
    float3 detailSamplePosition = uvw;
    detailSamplePosition.xy += curlOffset.xy * 0.1;
    float3 detailUV =
        detailSamplePosition * _SampleDetailScale +
        _SampleDetailOffset.xyz;
    float3 detailNoise = SAMPLE_TEXTURE3D_LOD(
        _DetailNoiceTex,
        sampler_DetailNoiceTex,
        detailUV,
        0).rgb;
    return dot(detailNoise, VolumeCloudNormalizeWeights(_DetailWeights.xyz));
}


CloudDensitySample SampleDensity(float3 currPos, bool enableDetail)
{
    CloudDensitySample result;
    result.density = 0;

    float heightFraction = VolumeCloudDensityHeightFraction(
        currPos,
        _CloudShellMinHeight,
        _CloudShellMaxHeight);

    // 3D纹理在水平重复域内采样
    // 垂直方向直接使用云层高度避免世界Y坐标只覆盖纹理的一小段
    float2 windOffset =
        _WindDirection.xz * heightFraction * _WindHeightShear +
        _WindDirection.xz * _Time.y * _WindSpeed;
    float3 normalizedSamplePosition = float3(
        (currPos.xz + windOffset) / max(_CloudWeatherTileSize, 1.0),
        heightFraction);

    float density = SampleShapeNoises(normalizedSamplePosition);

    CloudWeather weather = SampleCloudWeather(currPos);
    // 降水量把天气推向2015中的积雨云和约70%覆盖率
    float coverage = saturate(weather.coverage * saturate(_CloudCoverage));
    coverage = lerp(coverage, 0.7, weather.precipitation);
    float cloudType = lerp(weather.cloudType, 1.0, weather.precipitation);
    float heightGradient = VolumeCloudDensityHeightGradient(heightFraction, cloudType);
    density *= heightGradient;
    density *= coverage;

    if (density > 0 && enableDetail)
    {
        // 采样高频噪声并构建 FBM
        float highFreqFBM = SampleDetailNoise(normalizedSamplePosition);

        // 依据高度从纤细的形状过渡到波浪形状
        float highFreqNoiseModifier = lerp(highFreqFBM, 1.0 - highFreqFBM, saturate(heightFraction * 10.0));

        // 使用Remap让高频Worley噪声从云体边缘侵蚀基础形状
        density = saturate(VolumeCloudRemap(
            density,
            saturate(highFreqNoiseModifier * 0.5),
            1.0,
            0.0,
            1.0));
    }

    result.density = saturate(density * max(_DensityMultiplier, 0.0));
    return result;
}

float3 EvaluateAmbientLighting(
    float heightFraction,
    float density)
{
    // 环境光不进行光线步进
    // 这里使用低成本垂直渐变和密度遮蔽
    float3 ambientColor = lerp(
        _CloudAmbientBottomColor.rgb,
        _CloudAmbientTopColor.rgb,
        saturate(heightFraction));
    float ambientOcclusion = saturate(1.0 - density * 0.75);
    return ambientColor * (0.35 + 0.65 * ambientOcclusion);
}

CloudLighting EvaluateCloudLighting(
    float3 position,
    float3 viewDirection,
    float3 lightDirection,
    float density,
    float lightOpticalDepth)
{
    CloudLighting lighting;
    float cosTheta = dot(viewDirection, lightDirection);
    float phase = VolumeCloudPhaseHG(cosTheta, _CloudScatter);
    float opticalDepth = lightOpticalDepth * _ExtinctionCoefficient;
    float powder = VolumeCloudBeerPowder(opticalDepth);
    // Direct项使用2015的Beer-Powder
    lighting.direct =
        _VolumeCloudMainLightColor.rgb *
        phase *
        powder;

    float heightFraction = VolumeCloudDensityHeightFraction(
        position,
        _CloudShellMinHeight,
        _CloudShellMaxHeight);
    lighting.ambient = EvaluateAmbientLighting(heightFraction, density);

    // 2017使用两段Beer-Lambert的max近似多次散射
    float singleScatterEnergy = exp(-opticalDepth);
    float reducedScatterEnergy =
        exp(-opticalDepth * _MultipleScatteringExtinction) *
        _MultipleScatteringStrength;
    float multipleScatterEnergy = max(
        singleScatterEnergy,
        reducedScatterEnergy);
    float viewAngleFade = saturate(1.0 - cosTheta);

    // 只增加超过单次散射的部分 避免重复累加
    lighting.secondary =
        _VolumeCloudMainLightColor.rgb *
        phase *
        (multipleScatterEnergy - singleScatterEnergy) *
        viewAngleFade;
    return lighting;
}

float LightMarching(
    float3 currPos,
    float3 lightDir,
    out float opticalDepth)
{
    opticalDepth = 0;
    CloudDomainInterval domain = IntersectCloudDomain(currPos, lightDir);
    if (!domain.hit)
    {
        return 1;
    }

    int lightMarchingCount = max(_LightMarchingCount, 1);
    float enterDistance = max(0, domain.enterDistance);
    float exitDistance = max(enterDistance, domain.exitDistance);
    float stepSize =
        (exitDistance - enterDistance) / lightMarchingCount;
    if (stepSize <= 1e-4)
    {
        return 1;
    }

    float transmittance = 1;
    [loop]
    for (int i = 0; i < lightMarchingCount; ++i)
    {
        float sampleDistance =
            enterDistance + (i + 0.5) * stepSize;
        float3 samplePosition =
            currPos + lightDir * sampleDistance;
        // 仅形状探测先排除空样本
        // 命中后才支付细节噪声的采样成本
        CloudDensitySample sample = SampleDensity(samplePosition, false);
        if (sample.density > 0)
        {
            sample = SampleDensity(samplePosition, true);
            opticalDepth +=
                sample.density *
                stepSize;
            // 太阳路径接近不透明时提前退出
            // 返回值仅用于判断 调用方实际使用opticalDepth
            transmittance = exp(
                -_ExtinctionCoefficient * opticalDepth);
            if (transmittance < _LightTransmittanceCutoff)
            {
                break;
            }
        }
    }

    return saturate(transmittance);
}

float GetAdaptiveViewStep(
    float distanceFromCamera,
    float nearStepSize,
    float farStepSize,
    float distanceScale)
{
    // 从近处短步长过渡到远处长步长
    // 视线步进仍会把单步限制在剩余长度内
    float blend = saturate(distanceFromCamera / max(distanceScale, 1.0));
    return lerp(
        max(nearStepSize, 1.0),
        max(farStepSize, nearStepSize),
        blend);
}

float4 VolumeCloudRaymarching(
    VolumeRay viewRay,
    float3 lightDir,
    float linearDepth,
    float conservativeDepth,
    float blueNoise)
{
    float3 lightIntensity = 0;
    float transmittance = 1;
    CloudDomainInterval domain = IntersectCloudDomain(viewRay.startPos, viewRay.dir);
    if (!domain.hit || _ShapeMarchingCount <= 0)
    {
        return float4(lightIntensity, transmittance);
    }

    // 这是保守的屏幕空间剔除
    // 如果云入口位于深度瓦片最远场景深度之后 该射线不会产生贡献
    float enterDistance = max(0, domain.enterDistance);
    if (enterDistance >= conservativeDepth + _DepthCullBias)
    {
        return float4(lightIntensity, transmittance);
    }

    float marchingEnd = min(linearDepth, min(domain.exitDistance, _MaxViewMarchDistance));
    float marchingLimit = marchingEnd - enterDistance;
    if (marchingLimit <= 0)
    {
        return float4(lightIntensity, transmittance);
    }

    float initialStep = GetAdaptiveViewStep(
        enterDistance,
        _NearStepSize,
        _FarStepSize,
        _StepDistanceScale);
    // 蓝噪声偏移首个采样位置
    // 把规则步进条带转换为可由时间累积隐藏的高频噪声
    float travelDistance =
        (blueNoise - 0.5) * initialStep * _BlueNoiceScale;
    int zeroDensityCount = 0;

    [loop]
    for (int i = 0; i < _ShapeMarchingCount; ++i)
    {
        if (travelDistance >= marchingLimit)
        {
            break;
        }

        float sampleDistanceFromCamera = enterDistance + max(0, travelDistance);
        float stepSize = GetAdaptiveViewStep(
            sampleDistanceFromCamera,
            _NearStepSize,
            _FarStepSize,
            _StepDistanceScale);
        stepSize = max(1.0, min(stepSize, marchingLimit - travelDistance));
        float sampleDistance = enterDistance + max(0, travelDistance) + stepSize * 0.5;
        float3 samplePosition = viewRay.startPos + viewRay.dir * sampleDistance;
        CloudDensitySample densitySample = SampleDensity(samplePosition, false);

        if (densitySample.density <= 0)
        {
            ++zeroDensityCount;
            travelDistance += stepSize;
            // 连续出现空样本后额外跳过一个步长
            // 这是保守的空域加速但不保证绝不漏采样
            if (zeroDensityCount >= _LargeStepThreshold)
            {
                zeroDensityCount = 0;
                travelDistance += stepSize;
            }
            continue;
        }

        zeroDensityCount = 0;
        densitySample = SampleDensity(samplePosition, true);
        if (densitySample.density <= 0)
        {
            travelDistance += stepSize;
            continue;
        }

        float lightOpticalDepth;
        LightMarching(
            samplePosition,
            lightDir,
            lightOpticalDepth);
        CloudLighting lighting = EvaluateCloudLighting(
            samplePosition,
            viewRay.dir,
            lightDir,
            densitySample.density,
            lightOpticalDepth);
        float3 scattering = lighting.direct + lighting.ambient + lighting.secondary;
        float extinction = _ExtinctionCoefficient * densitySample.density;
        // 按单段均匀介质求解体积渲染方程
        // 当前段产生辐射 随后被当前段和之前累计的云衰减
        float sampleTransmittance = exp(-extinction * stepSize);
        float integratedScattering = 1.0 - sampleTransmittance;
        lightIntensity += transmittance * integratedScattering * scattering;
        transmittance *= sampleTransmittance;
        travelDistance += stepSize;

        if (transmittance < _ViewTransmittanceCutoff)
        {
            break;
        }
    }

    return float4(lightIntensity, transmittance);
}


float4 fragVolumeCloud(Varyings i) : SV_Target
{
    if (_CloudShellOuterRadius <= _CloudShellInnerRadius ||
        _CloudShellMaxHeight <= _CloudShellMinHeight)
    {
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

    float3 history = GetPreviousCloudUV(i.uv);

    // 每帧只负责NxN像素块中的一个交错像素
    // 非负责像素复用重投影历史 历史无效时回退到完整步进
    if(index != _CurrFrameCount % (blockCount * blockCount) &&
       history.x > 0.5)
    {
        return SAMPLE_TEXTURE2D(
            _CloudBackTex,
            sampler_CloudBackTex,
            history.yz);
    }
#endif

    float linearDepth = GetCameraLinearDepth(i.uv);
    float conservativeDepth = SAMPLE_TEXTURE2D(
        _ConservativeDepthTexture,
        sampler_point_clamp,
        i.uv).r;
    float3 posW = GetWorldPosition(i.uv);

    float3 lightDir = _VolumeCloudMainLightDirection.xyz;
    lightDir = dot(lightDir, lightDir) > 1e-6
        ? normalize(lightDir)
        : float3(0, 1, 0);

    float blueNoiceOffset = SAMPLE_TEXTURE2D(_BlueNoiceTex, sampler_BlueNoiceTex, i.uv).r;
#ifndef _FrameBlockOFF
    // 每次更新使用不同的蓝噪声相位
    // 时间混合才能把不同抖动样本真正累积起来
    float temporalPhase = frac((_CurrFrameCount + 1) * 0.61803398875);
    blueNoiceOffset = frac(blueNoiceOffset + temporalPhase);
#endif

    float3 cameraPosW = GetCameraPos();
    VolumeRay ray;
    ray.startPos = cameraPosW;
    // 世界位置用于确定射线方向
    // 场景深度随后限制云射线的最大步进距离
    float3 rayVector = posW.xyz - cameraPosW;
    if (dot(rayVector, rayVector) <= 1e-8) {
        return float4(0, 0, 0, 1);
    }
    ray.dir = normalize(rayVector);
    float4 cloud = 0;
    cloud = VolumeCloudRaymarching(
        ray,
        lightDir,
        linearDepth,
        conservativeDepth,
        blueNoiceOffset);

#ifndef _FrameBlockOFF
    // 活跃像素与重投影历史混合 非活跃像素已经在前面直接复制历史
    if (history.x > 0.5)
    {
        float4 historyCloud = SAMPLE_TEXTURE2D(
            _CloudBackTex,
            sampler_CloudBackTex,
            history.yz);
        cloud = lerp(historyCloud, cloud, saturate(_TemporalBlend));
    }
#endif

    return cloud;
}

float4 fragConservativeDepth(Varyings i) : SV_Target
{
    // 一个输出像素代表8x8的源深度瓦片
    // 下面的4x4网格按2像素间隔采样并保存最远深度
    float2 sourceSize = max(_DepthCullSourceSize.xy, 1.0);
    float tileSize = max(_DepthTileSize, 1.0);
    float2 tileOrigin =
        floor(i.uv * sourceSize / tileSize) * tileSize;
    float maxDepth = 0;

    [unroll]
    for (int y = 0; y < 4; ++y)
    {
        [unroll]
        for (int x = 0; x < 4; ++x)
        {
            float2 samplePixel =
                tileOrigin + (float2(x, y) + 0.5) * tileSize * 0.25;
            float2 sampleUV = samplePixel / sourceSize;
            float depth = LinearEyeDepth(
                SAMPLE_DEPTH_TEXTURE(
                    _CameraDepthTexture,
                    sampler_point_clamp,
                    sampleUV),
                _ZBufferParams);
            maxDepth = max(maxDepth, depth);
        }
    }

    return maxDepth;
}

float4 fragCompositeCloud(Varyings i) : SV_Target
{
    // 合成Pass使用Blend One SrcAlpha
    // 场景先乘以云透射率再加上云辐射
    return SAMPLE_TEXTURE2D(_CloudTexture, sampler_CloudTexture, i.uv);
}

#endif
