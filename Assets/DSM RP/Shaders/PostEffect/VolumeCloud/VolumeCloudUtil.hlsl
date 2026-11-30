#ifndef __VOLUMECLOUDUTIL__HLSL__
#define __VOLUMECLOUDUTIL__HLSL__

#ifndef M_PI
#define M_PI 3.14159265359
#endif

struct VolumeRay
{
    float3 startPos;
    float3 dir;
};

struct CloudDomainInterval
{
    bool hit;
    float enterDistance;
    float exitDistance;
};

// 计算射线与球形云壳的交点
// 结果再由水平高度带裁剪为单个连续可见区间
CloudDomainInterval IntersectSphereShell(
    float3 origin,
    float3 direction,
    float3 center,
    float innerRadius,
    float outerRadius,
    float minHeight,
    float maxHeight)
{
    CloudDomainInterval interval;
    interval.hit = false;
    interval.enterDistance = 0;
    interval.exitDistance = 0;

    float3 offset = origin - center;
    float projected = dot(offset, direction);
    float radialDistanceSq = dot(offset, offset);
    float outerDiscriminant =
        projected * projected - (radialDistanceSq - outerRadius * outerRadius);
    if (outerDiscriminant < 0)
    {
        return interval;
    }

    float outerSqrt = sqrt(max(outerDiscriminant, 0));
    float outerNear = -projected - outerSqrt;
    float outerFar = -projected + outerSqrt;
    if (outerFar <= 0)
    {
        return interval;
    }

    float enterDistance = outerNear;
    float exitDistance = outerFar;
    if (innerRadius > 1e-3)
    {
        // 用内球裁剪外球区间
        // 当前实现只返回一个区间 射线穿过内球空腔时不会单独返回远端球壳
        float innerDiscriminant =
            projected * projected -
            (radialDistanceSq - innerRadius * innerRadius);
        if (radialDistanceSq < innerRadius * innerRadius)
        {
            float innerFar =
                -projected + sqrt(max(innerDiscriminant, 0));
            enterDistance = max(enterDistance, innerFar);
        }
        else if (innerDiscriminant > 0)
        {
            float innerNear =
                -projected - sqrt(max(innerDiscriminant, 0));
            exitDistance = min(exitDistance, innerNear);
        }
    }

    enterDistance = max(0, enterDistance);
    if (exitDistance <= enterDistance)
    {
        return interval;
    }

    if (abs(direction.y) < 1e-6)
    {
        if (origin.y < minHeight || origin.y > maxHeight)
        {
            return interval;
        }
    }
    else
    {
        float heightNear = (minHeight - origin.y) / direction.y;
        float heightFar = (maxHeight - origin.y) / direction.y;
        float heightEnter = min(heightNear, heightFar);
        float heightExit = max(heightNear, heightFar);
        enterDistance = max(enterDistance, heightEnter);
        exitDistance = min(exitDistance, heightExit);
    }

    if (exitDistance <= enterDistance)
    {
        return interval;
    }

    interval.hit = true;
    interval.enterDistance = enterDistance;
    interval.exitDistance = exitDistance;
    return interval;
}

// 重映射函数，将 value 从 (lo, ho) 映射到 (ln, hn)
float VolumeCloudRemap(float value, float lo, float ho, float ln, float hn)
{
    float range = ho - lo;
    if (abs(range) < 1e-6)
    {
        return ln;
    }

    return ln + (value - lo) * (hn - ln) / range;
}

// 2015公式 beer=exp(-OD) powder=1-exp(-OD*2)
float VolumeCloudBeerPowder(float opticalDepth)
{
    float beer = exp(-opticalDepth);
    float powder = saturate(1.0 - exp(-2.0 * opticalDepth));
    return beer * powder;
}

// 计算某点的高度梯度
float VolumeCloudDensityHeightFraction(float3 pos, float min, float max)
{
    float height = max - min;
    if (height < 1e-6)
    {
        return 0;
    }

    float heightGradient = (pos.y - min) / height;
    return saturate(heightGradient);
}

float VolumeCloudDensityHeightGradient(float height, float cloudType)
{
    cloudType = saturate(cloudType);
    height = saturate(height);

    // 2015的三个高度密度预设
    // 0为层云 0.5为积云 1为积雨云
    float stratus = max(0.0, VolumeCloudRemap(height, 0, 0.1, 0.0, 1.0) *
        VolumeCloudRemap(height, 0.2, 0.3, 1.0, 0.0));
    float cumulus = max(0.0, VolumeCloudRemap(height, 0.0, 0.2, 0.0, 1.0) *
        VolumeCloudRemap(height, 0.5, 0.8, 1.0, 0.0));
    float cumulonimbus = max(0.0, VolumeCloudRemap(height, 0.0, 0.1, 0.0, 1.0) *
        VolumeCloudRemap(height, 0.6, 0.95, 1.0, 0.0));

    // 三个预设使用精确的分段权重
    float first = saturate(1.0 - cloudType * 2.0);
    float third = saturate((cloudType - 0.5) * 2.0);
    float middle = 1.0 - first - third;
    return saturate(
        stratus * first +
        cumulus * middle +
        cumulonimbus * third);
}

// 改编自 Henyey-Greenstein 函数， 双 Henyey-Greenstein 相位函数 的 双参数版 (原双相位函数拥有3个参数, 要确定3个参数非常复杂)
// g : ( -0.75, -0.999 )
//      3 * ( 1 - g^2 )               1 + cos^2
// F = ----------------- * -------------------------------
//      <4pi> * 2 * ( 2 + g^2 )     ( 1 + g^2 - 2 * g * cos )^(3/2)
// 这是修改后的HG波瓣 不是归一化的双波瓣云相函数
float VolumeCloudPhaseHG(float cos, float anisotropy)
{
    float g = clamp(anisotropy, -0.999, 0.999);
    float gg = g * g;

    float a = 3 * (1 - gg);
    float b = 8 * M_PI * (2 + gg);
    float c = 1 + cos * cos;
    float denominator = max(1 + gg - 2 * g * cos, 1e-4);
    float d = pow(denominator, 1.5);

    return a / b * c / d;
}

// 计算当前的像素在像素块中的索引,按对角线十字进行计算
// 交错顺序让相邻更新在空间上分散
// 避免时间累积在相邻帧解析同一区域
int VolumeCloudPixelIndex(float2 uv, int width, int height, int blockCount)
{
    int frameBlock2X2[] = {
        0, 2, 3, 1
    };

    int frameBlock4X4[] = {
        0, 8, 2, 10,
        12, 4, 14, 6,
        3, 11, 1, 9,
        15, 7, 13, 5
    };

    int x = floor(uv.x * width) % blockCount;
    int y = floor(uv.y * height) % blockCount;
    int index = x + y * blockCount;

    if(blockCount == 2){
        index = frameBlock2X2[index];
    }
    else if(blockCount == 4){
        index = frameBlock4X4[index];
    }

    return index;
}

#endif
