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

// abstract ： 判断射线与AABB盒是否相交
// return : 射线与包围盒是否相交,相交的近点和远点)
float3 VolumeCloudRayIntersectBox(float3 boxMin, float3 boxMax, float3 origin, float3 invDir)
{
    // 三个轴的 tEnter 和 tExit
    float3 tMins = (boxMin - origin) * invDir;    // invDir为(1/x,1/y,1/z)
    float3 tMaxs = (boxMax - origin) * invDir;
    for (int i = 0; i < 3; ++i) {
        if (invDir[i] < 0) {  // 若该轴为负从tMax进，tMin出,需要交换
            float tmp = tMins[i];
            tMins[i] = tMaxs[i];
            tMaxs[i] = tmp;
        }
    }
    float tMin = max(tMins.x, max(tMins.y, tMins.z));   // 取进入时间的最大值
    float tMax = min(tMaxs.x, min(tMaxs.y, tMaxs.z));   // 取离开时间的最小值

    if (tMin > tMax || tMax < 0) {
        return float3(0, tMin, tMax);
    }
    else{
        return float3(1, tMin, tMax);
    }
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

// Beer–Lambert law
// depth 为光学深度, 返回透射率
float VolumeCloudBeerLambert(float depth)
{
    return exp(-depth);
}

// 计算吸光率, A = t * d * l (t为消光系数,d为密度,l为距离)
float VolumeCloudAbsorbance(float t, float d, float l)
{
    return t * d * l;
}

// 计算某点的高度梯度
float VolumeCloudDensityHeightGradient(float3 pos, float min, float max)
{
    float height = max - min;
    if (height < 1e-6)
    {
        return 0;
    }

    float heightGradient = (pos.y - min) / height;
    return saturate(heightGradient);
}

// 改编自 Henyey-Greenstein 函数， 双 Henyey-Greenstein 相位函数 的 双参数版 (原双相位函数拥有3个参数, 要确定3个参数非常复杂)
// g : ( -0.75, -0.999 )
//      3 * ( 1 - g^2 )               1 + cos^2
// F = ----------------- * -------------------------------
//      <4pi> * 2 * ( 2 + g^2 )     ( 1 + g^2 - 2 * g * cos )^(3/2)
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
