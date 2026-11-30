# Horizon 体积云对齐实施计划

更新日期：2026-11-29

## 1. 目标

当前 DSM SRP 的体积云是全屏后处理、单个 AABB Cloud Box、3D Perlin-Worley 噪声和
Light Marching 架构，最接近 Horizon 2015，并具备实施 Horizon 2017 部分优化的基础。

本计划的目标是：

```text
视觉核心对齐 Horizon 2015
性能与可见性优化对齐 Horizon 2017
选择性吸收 Horizon 2022 的云型数据和时间重投影
不迁移 Horizon 2023 的完整体素 NVDF 系统
```

本计划只覆盖以下已判断适合当前项目的修改：

- Weather Map 的 G/B 通道语义
- 删除 AABB 云域，统一替换为相机周围的大型球壳云域
- 多套高度密度曲线和 Cloud Type 混合
- 2D Curl Noise 扰动
- Beer-Powder 与 Direct/Ambient/Secondary 光照拆分
- 只在云内执行 Light March，并增加 Transmittance 提前退出
- 距离自适应步长、地平线剔除和保守深度剔除
- 分帧等级随相机运动自适应
- 参数、投影和太阳变化时重置历史

不包含：

- Nubis 3 的 NVDF、SDF 体素和 Houdini 生产链
- 飞行穿云、雷暴云和剧情级云内空间
- 完整 Nubis 编辑器
- 全场景云影体素

## 2. 实施状态与原始基线

### 实施状态

截至 2026-11-29：

| 阶段 | 状态 | 说明 |
| --- | --- | --- |
| A 接口和兼容层 | 已完成 | Settings Hash、投影/太阳/参数变化重置已接入 |
| B 云体模型 | 已完成 | AABB 已删除，球壳、Weather R/G/B、Cloud Profile、Curl 已完成 |
| C 光照模型 | 已完成 | Beer-Powder、Direct/Ambient/Secondary 已拆分 |
| D View March 与可见性 | 已完成 | 自适应步长、球壳地平线和低分辨率深度 Mask 已完成 |
| E 自适应 FrameBlock | 已完成 | 4x4、2x2、Off 根据角速度和位移切换 |
| F 历史重置 | 已完成 | Settings、Projection、太阳、球壳参数变化会失效历史 |
| G 完整云重投影 | 未开始 | Cloud Distance、风场重投影、历史年龄和上采样仍待实现 |

### 2026-11-29 纹理迁移

- Shape改为128x128x128 RGBA Horizon参考噪声
- Detail改为32x32x32 RGB Horizon参考噪声
- Weather改为R低频覆盖、G高频覆盖、B云型
- Curl改为128x128参考Turbulence纹理
- Profile改为256x1三云型高度曲线
- 移除Precipitation兼容参数和CloudTypeSharpness
- 纹理来源和MIT许可见`Assets/VolumeCloud/Textures/Horizon/README.md`

Unity D3D11 批量验证已通过：

```text
Off        changedRatio=0.5279 cloudStdDev=0.08843
TwoByTwo   changedRatio=0.5279 cloudStdDev=0.08843
FourByFour changedRatio=0.5279 cloudStdDev=0.08843
```

验证截图：

- `Logs/VolumeCloudValidation_Control.png`
- `Logs/VolumeCloudValidation_Off.png`
- `Logs/VolumeCloudValidation_4Frames.png`
- `Logs/VolumeCloudValidation_16Frames.png`

### 原始基线

| 模块 | 修改前实现 |
| --- | --- |
| 配置 | `Assets/Settings/PostEffect/VolumeCloud Setting.asset` |
| 配置类 | `VolumeCloudSetting.cs` |
| 渲染 Pass | `VolumeCloudPass.cs` |
| Shader | `VolumeCloud.hlsl`、`VolumeCloudUtil.hlsl`、`VolumeCloud.shader` |
| 云域 | 固定世界空间单个 AABB |
| 云体 | `_ShapeNoiceTex`、`_DetailNoiceTex` 程序化密度 |
| 天气 | 只读取 Weather Map 的 R 通道作为 Coverage |
| 密度 | 单套高度曲线、底部和顶部圆化、Worley 侵蚀 |
| 光照 | Beer-Lambert、HG 风格相位函数、统一 `_DarknessThreshold` |
| Light March | 沿太阳方向的单条均匀步进，最多 `_LightMarchingCount` 次 |
| View March | 固定步数、低频到高频切换、低 Transmittance 提前退出 |
| 时间复用 | 2x2/4x4 分帧、上一帧 View 矩阵重投影 |
| 历史有效 | 只看屏幕坐标、相机方向和全局 `_HistoryValid` |

### 修改前已知限制

- `SampleDensity()` 的返回类型是 `float2`，调用方和返回值实际都按标量密度使用。
- 云域只有 AABB，缺少随相机大范围移动的球形连续覆盖和自然的水平线裁剪。
- Weather Map 的 G/B 通道尚未参与云密度。
- 没有独立的 Curl Noise 输入。
- 没有 Beer-Powder、Ambient Scattering 和 Secondary Scattering。
- 没有云影、分层云和低分辨率回退。
- 没有云的代表深度、风场速度或云对象运动重投影。
- 没有根据相机运动调整 FrameBlock。

## 3. 差异与处理策略

| Horizon 能力 | 当前差距 | 当前是否适合 | 处理策略 |
| --- | --- | --- | --- |
| 球形云域 | 单个固定 AABB | 适合 | 删除 AABB，统一替换为球壳 |
| Weather R/G/B | 只使用 R | 适合 | 完整定义 Coverage、Precipitation、Cloud Type |
| 多 Height Gradient | 单套高度曲线 | 适合 | 使用 Cloud Type 混合三条剖面 |
| Curl Noise | 缺失 | 适合 | 新增 2D Curl 纹理和 Detail UV 扰动 |
| Beer-Powder | 缺失 | 适合 | 加入 Powder 项和参数 |
| Direct/Ambient/Secondary | 只有直接项 | 适合 | 拆分光照评估结构 |
| 仅在云内 Light March | 所有密度点都可能执行 | 适合 | 先在 Shape Density 命中后采样，并提前退出 |
| LOD/自适应步长 | 当前步长固定 | 适合 | 按距离和密度调整步长 |
| 地平线/深度剔除 | 只限制场景深度 | 适合 | 增加快速视锥/地平线测试和保守深度 Mask |
| 运动自适应 FrameBlock | 固定 2x2/4x4 | 适合 | CPU 根据角速度和位移选择质量 |
| 参数变化重置历史 | 条件不完整 | 适合 | 加入 Settings Hash、投影和太阳变化检测 |
| World-Space 云重投影 | 只有 View 方向 | 需要改造 | 后续增加云代表深度和风场位移 |
| 低分辨率回退/上采样 | 全分辨率历史 | 需要改造 | 后续独立 Pass |
| 分层 Stratus/Cirrus | 单层 | 可延后 | 云体核心稳定后加入 |
| NDF/NVDF/体素云 | 无数据管线 | 暂不适合 | 不纳入当前计划 |

## 4. 新增和修改的接口

### 4.1 VolumeCloudSetting

保留现有字段，不进行全量重命名。新字段使用正确的 `Noise` 拼写，旧字段的 `Noice`
拼写暂不批量修改，避免产生无关资源迁移。

新增云域字段：

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `m_CloudShellFollowCameraXZ` | `bool` | 球壳中心是否跟随相机水平位置 |
| `m_CloudShellCenter` | `Vector3` | 非跟随模式下的球壳世界中心 |
| `m_CloudShellInnerRadius` | `float` | 球壳内半径，设为 0 时退化为实心球 |
| `m_CloudShellOuterRadius` | `float` | 球壳外半径 |
| `m_CloudShellMinHeight` | `float` | 云域最低高度 |
| `m_CloudShellMaxHeight` | `float` | 云域最高高度 |
| `m_CloudWeatherTileSize` | `float` | Weather Map 的世界空间平铺尺寸 |

球壳中心跟随相机时，只改变渲染包围域的位置，不改变 World-Space Noise 和 Weather
采样坐标。否则云会错误地跟随相机移动。

新增天气与云型字段：

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `m_CloudProfileLut` | `Texture2D` | 256x1 剖面 LUT，R/G/B 分别为三种云型 |
| `m_CloudTypeSharpness` | `float` | Cloud Type 权重混合锐度 |
| `m_PrecipitationDensity` | `float` | G 通道对密度的增强 |
| `m_PrecipitationExtinction` | `float` | G 通道对消光系数的增强 |

新增 Curl 字段：

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `m_CurlNoiseTex` | `Texture2D` | 可平铺 Curl Noise |
| `m_CurlNoiseScale` | `float` | Curl 空间尺度 |
| `m_CurlNoiseStrength` | `float` | Detail 位置扰动强度 |
| `m_CurlNoiseSpeed` | `Vector2` | XZ 滚动速度 |

`m_CloudProfileLut` 和 `m_CurlNoiseTex` 是可选资产。未配置时
`VolumeCloudPass` 会生成线性、可平铺的运行时默认纹理，避免缺少资产导致云消失。

新增光照字段：

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `m_PowderStrength` | `float` | Powder 强度 |
| `m_PowderExponent` | `float` | Powder 曲线指数 |
| `m_AmbientTopColor` | `Color` | 云顶环境光 |
| `m_AmbientBottomColor` | `Color` | 云底环境光 |
| `m_MultipleScatteringStrength` | `float` | Secondary Scattering 强度 |
| `m_MultipleScatteringExtinction` | `float` | Secondary 的消光缩放 |
| `m_LightTransmittanceCutoff` | `float` | Light March 提前退出阈值 |

新增步进与剔除字段：

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `m_NearStepSize` | `float` | 近处基础步长 |
| `m_FarStepSize` | `float` | 远处最大步长 |
| `m_StepDistanceScale` | `float` | 距离到步长的转换尺度 |
| `m_MaxViewMarchDistance` | `float` | View Ray 最大有效距离 |
| `m_ViewTransmittanceCutoff` | `float` | View March 提前退出阈值 |
| `m_DepthCullBias` | `float` | 保守深度偏移 |

新增 FrameBlock 自适应字段：

| 字段 | 类型 | 用途 |
| --- | --- | --- |
| `m_AdaptiveFrameBlock` | `bool` | 是否启用自适应分帧 |
| `m_FourByFourAngleThreshold` | `float` | 使用 4x4 的最大每帧角速度 |
| `m_FourByFourTranslationThreshold` | `float` | 使用 4x4 的最大每帧位移 |
| `m_TwoByTwoAngleThreshold` | `float` | 使用 2x2 的最大每帧角速度 |
| `m_TwoByTwoTranslationThreshold` | `float` | 使用 2x2 的最大每帧位移 |

### 4.2 Shader 常量

在 `VolumeCloud.hlsl` 的全局纹理区新增：

```hlsl
TEXTURE2D(_CloudProfileLut);
TEXTURE2D(_CurlNoiseTex);

SAMPLER(sampler_CloudProfileLut);
SAMPLER(sampler_CurlNoiseTex);
```

在 `UnityPerMaterial` CBUFFER 中新增：

```hlsl
float4 _CloudShellCenter;
float _CloudShellInnerRadius;
float _CloudShellOuterRadius;
float _CloudShellMinHeight;
float _CloudShellMaxHeight;
float _CloudWeatherTileSize;

float _CloudTypeSharpness;
float _PrecipitationDensity;
float _PrecipitationExtinction;

float _CurlNoiseScale;
float _CurlNoiseStrength;
float2 _CurlNoiseSpeed;

float _PowderStrength;
float _PowderExponent;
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
```

保留当前 `_WeatherNoiceTex`、`_CloudCoverage`、`_DensityThreshold`、
`_DensityMultiplier`、`_CloudScatter`、`_DarknessThreshold`、
`_ShapeMarchingCount`、`_LightMarchingCount`、`_LargeStepThreshold`。

`_DarknessThreshold` 在光照拆分阶段保留为兼容参数，完成迁移后再标记为弃用。

### 4.3 VolumeCloudPass

新增 Material Property ID：

```text
_CloudShellCenter
_CloudShellInnerRadius
_CloudShellOuterRadius
_CloudShellMinHeight
_CloudShellMaxHeight
_CloudWeatherTileSize
_CloudProfileLut
_CurlNoiseTex
_CloudTypeSharpness
_PrecipitationDensity
_PrecipitationExtinction
_CurlNoiseScale
_CurlNoiseStrength
_CurlNoiseSpeed
_PowderStrength
_PowderExponent
_CloudAmbientTopColor
_CloudAmbientBottomColor
_MultipleScatteringStrength
_MultipleScatteringExtinction
_LightTransmittanceCutoff
_NearStepSize
_FarStepSize
_StepDistanceScale
_MaxViewMarchDistance
_ViewTransmittanceCutoff
```

扩展 `CameraState`：

| 字段 | 用途 |
| --- | --- |
| `PreviousProjectionMatrix` | 检测 FOV/投影变化 |
| `PreviousLightDirection` | 检测太阳方向变化 |
| `PreviousLightColor` | 检测太阳颜色变化 |
| `PreviousCameraPosition` | 计算相机位移 |
| `PreviousCameraRotation` | 计算相机角速度 |
| `SettingsHash` | 检测云参数变化 |
| `EffectiveFrameBlock` | 当前帧实际使用的分帧等级 |

扩展 `RaymarchPassData`：

```text
EffectiveFrameBlock
SettingsHash
CurrentProjectionMatrix
PreviousProjectionMatrix
LightDirection
LightColor
```

### 4.4 废弃与删除清单

不能直接删除所有旧字段。ScriptableObject 中已经序列化的字段需要先迁移、验证，再移除。

| 旧字段或接口 | 替换项 | 删除时机 | 处理方式 |
| --- | --- | --- | --- |
| `float2 SampleDensity(...)` | `CloudDensitySample SampleDensity(...)` | 阶段 B | 迁移所有调用后立即替换，避免截断警告 |
| `m_DensityOffset`、`_DensityOffset` | Cloud Profile LUT 与 Precipitation | 阶段 B 完成后 | 先停止上传，再隐藏，最后删除 |
| `roundButton`、`roundTop`、`densityFac` 旧局部逻辑 | `SampleCloudProfile()` | 阶段 B | 删除旧高度轮廓逻辑，不保留双份分支 |
| `LightMarching(position, lightDir)` | `LightMarching(position, lightDir, out opticalDepth)` | 阶段 C | 完成调用迁移后删除旧签名 |
| `m_DarknessThreshold`、`_DarknessThreshold` | Ambient、Secondary、Powder | 阶段 C 完成后 | 先用 0 值验证兼容，再隐藏并删除 |
| `IsRayPotentiallyVisible(boxMin, boxMax)` | `IntersectCloudDomain(origin, dir)` | 阶段 B/D | 删除 box-only 接口，直接使用球壳云域接口 |
| `VolumeCloudRayIntersectBox()` | `IntersectSphereShell()` | 阶段 B | 迁移 View Ray 和 Light Ray 后删除 |
| `m_CloudBoxCenter`、`m_CloudBoxSize` | 球壳中心和高度范围 | 阶段 B | 迁移配置后从 Setting 删除 |
| `_CloudBoxMin`、`_CloudBoxMax` | 球壳半径和高度范围 | 阶段 B | 从 Pass 上传、CBUFFER 和 Shader 中删除 |
| `_ShapeMarchingCount` | 自适应最大步数上限 | 不删除 | 语义从固定步数改为最大循环上限 |
| `_LightMarchingCount` | Light March 最大采样上限 | 不删除 | 仍然用于限制开销 |
| `_LargeStepThreshold` | 空区域大步进 | 不删除 | 与自适应步长共同工作 |
| `_CloudCoverage` | 全局 Coverage 修正 | 不删除 | Weather R 之外的总体美术偏置 |
| `_PreviousViewMatrix` | 云距离与 World-Space 重投影 | 阶段 G | 当前 A-F 阶段保留 |

序列化字段删除流程：

```text
新增替代字段
    -> 迁移旧配置值
    -> 隐藏旧字段
    -> 停止上传旧 Uniform
    -> 对比验证
    -> 删除字段、Material Property ID、Shader 常量
```

`_PreviousViewMatrix` 只在完成云代表深度、风场位移和 World-Space 重投影后才替换为
上一帧 View-Projection 或专门的 Reprojection Matrix。当前阶段不能提前删除。

## 5. 实施阶段

### 阶段 A：接口和兼容层

修改文件：

- `VolumeCloudSetting.cs`
- `VolumeCloudPass.cs`
- `VolumeCloud.hlsl`

新增逻辑：

- 注册所有新增 Material Property ID。
- 在 `RenderRaymarch()` 中上传新增 Uniform 和纹理。
- 每帧根据相机位置计算球壳中心，并上传半径、高度范围和 Weather 平铺参数。
- 给 `VolumeCloudSetting` 增加 `ComputeSettingsHash()`。
- 计算关键参数的稳定 Hash，包括纹理 InstanceID、球壳中心、半径、高度、Weather 平铺、
  密度、风场和光照参数。
- 在 `CameraState.Prepare()` 中比较 Settings Hash、Projection、太阳方向与颜色。
- 任意关键状态改变时设置 `ResetHistory = true`。
- 添加 shader keyword 或 Debug Mode，用于逐项 A/B 对比。

验收：

- 修改 Coverage、Density、Wind、Cloud Domain、FOV 或太阳后，历史立即失效。
- 不改参数时历史正常连续。
- 新增参数不会改变旧配置的最终画面。

### 阶段 B：云体模型

修改文件：

- `VolumeCloud.hlsl`
- `VolumeCloudSetting.cs`
- `VolumeCloudPass.cs`
- `VolumeCloud Setting.asset`

新增数据结构：

```hlsl
struct CloudDomainInterval
{
    bool hit;
    float enterDistance;
    float exitDistance;
};

struct CloudWeather
{
    float coverage;
    float precipitation;
    float cloudType;
};

struct CloudDensitySample
{
    float density;
    float extinctionScale;
};
```

新增函数：

```hlsl
CloudDomainInterval IntersectCloudDomain(
    float3 origin,
    float3 direction);
CloudDomainInterval IntersectSphereShell(
    float3 origin,
    float3 direction,
    float3 center,
    float innerRadius,
    float outerRadius);
CloudWeather SampleCloudWeather(float3 position);
float3 GetCloudTypeWeights(float cloudType);
float SampleCloudProfile(float heightGradient, float3 profileWeights);
float3 ApplyCurlDistortion(float3 samplePosition);
CloudDensitySample SampleDensity(float3 position, bool enableDetail);
```

云域修改：

- 删除 `CloudDomainMode`，项目只保留球壳云域。
- 使用二次方程求 outer radius 的进入和离开距离。
- `innerRadius > 0` 时再求内球交点，得到真正的球壳区间。
- 球壳区间再与 `CloudShellMinHeight/MaxHeight` 的高度范围求交。
- View Ray 和 Light Ray 都使用 `CloudDomainInterval`。
- 球壳中心跟随相机 XZ 只用于扩大包围域；Noise 和 Weather 仍按绝对世界坐标采样。
- Weather UV 使用 `m_CloudWeatherTileSize` 做周期平铺，不能在相机移动时整体拖走。
- 删除 `VolumeCloudRayIntersectBox()`、`_CloudBoxMin`、`_CloudBoxMax` 以及所有
  `m_CloudBoxCenter/m_CloudBoxSize` 引用。
- 高度梯度改为使用 `_CloudShellMinHeight/_CloudShellMaxHeight`。
- Weather UV 改为使用绝对 XZ 坐标和 `_CloudWeatherTileSize`，不能再用 Cloud Box 尺寸归一化。

修改 `SampleDensity()`：

- 返回类型从当前错误的 `float2` 改为明确的 `CloudDensitySample`。
- Weather R 作为 Coverage。
- Weather G 作为 Precipitation。
- Weather B 作为 Cloud Type。
- 采样 `_CloudProfileLut.rgb`，使用 Cloud Type 权重混合三种垂直剖面。
- Precipitation 通过 `density` 提高云体密度，通过 `extinctionScale` 提高消光，但不得直接替代 Coverage。
- Curl Noise 只扰动 Detail 采样坐标，不扰动 Weather 和整体 Cloud Domain 坐标。
- Detail Erosion 保持在 Shape Density 命中后执行。

Cloud Profile LUT 约定：

```text
U = Height Gradient
R = Stratus Profile
G = Cumulus Profile
B = Stratocumulus Profile
```

Cloud Type 权重：

```text
0.0 - 0.5：Stratus -> Cumulus
0.5 - 1.0：Cumulus -> Stratocumulus
```

验收：

- 同一 Weather 配置下能明确得到三种云型。
- G 通道增强降水云形态，B 通道改变高度轮廓。
- Curl 只改变边缘和 Detail，不改变天气覆盖范围。
- View Ray 和 Light Ray 都使用 `density` 与 `extinctionScale`，Unity 不再出现
  `float2` 到 `float` 的截断警告。
- 从相机原点向四周观察时没有方形边界或远角。
- 相机水平移动时球壳包围域继续跟随，但云体在 World Space 中保持固定。
- 项目中不再存在 AABB 云域、AABB 参数或 AABB 求交调用。

### 阶段 C：光照模型

修改文件：

- `VolumeCloudUtil.hlsl`
- `VolumeCloud.hlsl`
- `VolumeCloudSetting.cs`
- `VolumeCloudPass.cs`

新增结构：

```hlsl
struct CloudLighting
{
    float3 direct;
    float3 ambient;
    float3 secondary;
};
```

新增函数：

```hlsl
float BeerPowder(float opticalDepth, float powderFactor);
float SampleCloudAmbient(float heightGradient, float density);
float3 EvaluateSecondaryScattering(
    float phase,
    float opticalDepth,
    float3 sunColor);
CloudLighting EvaluateCloudLighting(
    float3 position,
    float3 viewDirection,
    float3 lightDirection,
    float3 lightColor,
    float density);
```

Direct Light 组成：

```text
sunColor
* HG phase
* lightTransmittance
* Beer-Powder
* precipitation extinction
```

Ambient Light 组成：

```text
lerp(ambientBottom, ambientTop, heightGradient)
* ambient visibility
```

Secondary Scattering：

```text
multipleScatteringStrength
* secondaryPhase
* reduced optical depth
```

修改 `LightMarching()` 的接口：

```hlsl
float LightMarching(
    float3 position,
    float3 lightDirection,
    out float opticalDepth);
```

Light March 规则：

- 只有当前 View Density 大于零才调用。
- 先使用 Shape-only Density 探测，命中后才采样 Detail。
- 只沿 `CloudDomainInterval` 内剩余距离执行。
- 当 Light Transmittance 低于 `_LightTransmittanceCutoff` 时退出。
- `_DarknessThreshold` 不再直接加到最终 Transmittance；迁移期间可以保留为最终兼容补偿。

验收：

- 顺光、侧光、逆光的结果有可见差异。
- 逆光云体不依赖单一 `_DarknessThreshold` 才可见。
- Powder 在薄边缘和受光面生效，不污染整个云体。
- Light March 的循环次数和 GPU 时间低于当前版本。

### 阶段 D：View March 与可见性

修改文件：

- `VolumeCloud.hlsl`
- `VolumeCloudPass.cs`

新增函数：

```hlsl
float GetAdaptiveViewStep(
    float distanceFromCamera,
    float nearStepSize,
    float farStepSize,
    float distanceScale);

CloudDomainInterval IntersectCloudDomain(
    float3 cameraPosition,
    float3 rayDirection);
```

View March 修改：

- 将固定 `stepSize` 替换为距离相关步长。
- 保留 `_ShapeMarchingCount` 作为最大循环上限。
- 将 `_MaxViewMarchDistance`、`CloudDomainInterval.exitDistance` 和场景深度共同作为停止条件。
- 当射线与球壳无交点，或相机位于最高云层上方且射线向上时，直接判定无云。
- 当 Transmittance 低于 `_ViewTransmittanceCutoff` 时提前退出。

保守深度剔除：

- 在 `VolumeCloud.shader` 新增轻量 `VolumeCloudConservativeDepth` 栅格 Pass。
- 输入 `_CameraDepthTexture`，输出 1/8 分辨率 `R32_SFloat` 最大深度。
- `VolumeCloudPass.RecordDepthCull()` 在 Ray March 前调度该 Pass。
- 深度 Mask 分辨率固定为 1/8，并对邻域取最大值。
- `m_DepthCullBias` 用于向相机方向扩展安全距离。
- 保守深度 Mask 用于判断当前屏幕像素是否值得启动 View Ray March，不能直接使用低分辨率
  采样点的单个深度。
- Light March 继续使用 `IntersectCloudDomain()` 和太阳方向计算有效距离，不把 View Depth
  当作太阳方向距离。

验收：

- 相机靠近云层时仍保持近景细节。
- 相机远离或仰视时，空区域跳过明显减少步骤。
- 树枝等薄物体移动时，不因过度保守的深度 Mask 出现明显空洞。

### 阶段 E：自适应 FrameBlock

修改文件：

- `VolumeCloudSetting.cs`
- `VolumeCloudPass.cs`

新增接口：

```csharp
VolumeCloudSetting.FrameBlock ResolveFrameBlock(
    VolumeCloudSetting setting,
    CameraState state,
    Camera camera,
    float deltaTime);
```

CPU 新逻辑：

```text
angularDelta = Quaternion.Angle(previousRotation, currentRotation)
translationDelta = Distance(previousPosition, currentPosition)

4x4：相机几乎静止
2x2：缓慢旋转或缓慢平移
Off：快速旋转、快速平移或穿越云层
```

实现要求：

- 保留手动 FrameBlock 作为固定模式。
- 开启 `m_AdaptiveFrameBlock` 后，实际等级存入 `CameraState.EffectiveFrameBlock`。
- shader keyword、`RaymarchPassData.FrameBlock` 和 shader 分帧索引使用同一个有效等级。
- 质量切换不能每帧反复抖动，至少加入一次滞回或最小保持帧数。

验收：

- 静态镜头可以使用 4x4。
- 旋转镜头自动进入 2x2。
- 高速平移或飞入球壳云域内部时自动关闭分帧。
- 切换质量时不产生明显闪帧或历史错位。

### 阶段 F：历史重置和后续重投影

修改文件：

- `VolumeCloudPass.cs`
- `VolumeCloud.hlsl`

本阶段先完成历史失效逻辑：

```text
SettingsHash 改变
Projection/FOV 改变
太阳方向或颜色改变
球壳中心、半径、高度或 Weather 平铺参数改变
FrameBlock 改变
分辨率改变
帧序列中断
```

任一条件成立：

```csharp
state.ResetHistory = true;
state.PreviousViewMatrix = camera.worldToCameraMatrix;
state.PreviousProjectionMatrix = camera.projectionMatrix;
```

当前阶段不做：

- 完整 Motion Vector
- 每像素历史年龄
- 云距离重投影
- 低分辨率历史回退

这些在阶段 G 再处理。

验收：

- 修改参数后的第一帧不会复用旧光照或旧云型。
- 相机 FOV 改变后不出现拉伸历史。
- 太阳旋转后不出现一帧旧颜色残留。

### 阶段 G：需要独立设计的后续项

以下内容适合加入项目，但不应和本计划的 A-F 阶段混在一起：

- Ray March 输出代表云深度。
- 风场和 Cloud Domain 变换后的 World-Space 重投影。
- 逐像素历史年龄、历史有效性和内容拒绝。
- 低分辨率历史回退和深度感知上采样。
- Stratus/Cirrus 分层。
- 低分辨率 Cloud Shadow/Transmittance Volume。
- 简化 NDF 编辑。

## 6. 依赖关系

```text
A 接口和兼容层
  |
  +-> B 云体模型
  |     |
  |     +-> C 光照模型
  |
  +-> D View March 与可见性
  |
  +-> E 自适应 FrameBlock
  |
  +-> F 历史重置

B + C + D + E + F
  |
  +-> G 深度重投影、分层、云影和上采样
```

不得在 B/C 尚未稳定时直接加入 G 的复杂时间复用，否则无法区分密度错误、光照错误和
重投影错误。

## 7. 验证矩阵

| 场景 | 检查内容 |
| --- | --- |
| 静止镜头，Wind=0 | 2x2/4x4 不应出现网格和闪烁 |
| 相机水平旋转 | 历史跟随旋转，不粘屏 |
| 相机前后/左右平移 | 记录当前已知视差风险，等待 G 阶段修复 |
| Wind>0，相机静止 | 不应长时间复用旧云密度 |
| 修改 Coverage/G/B | 云型、降水和密度立即变化 |
| 修改太阳方向 | 光照立即变化，无旧历史残留 |
| 修改 FOV | 历史重置，无拉伸 |
| 云层背光 | Powder、Ambient、Secondary 有可见效果 |
| 树枝遮挡和解除遮挡 | 深度剔除不产生大块误剔 |
| 飞入球壳云域 | Off 或 2x2 自适应生效 |
| 相机水平移动，球壳跟随 | 无方形边界，云体不跟随相机漂移 |

性能记录至少包含：

```text
GPU Frame Time
VolumeCloud.Raymarch
VolumeCloud.Composite
Light March 平均循环次数
View March 平均循环次数
2x2 / 4x4 / Off 各自耗时
```

不使用固定的 PS4 2 ms 作为 PC 端验收值。验收标准是：

- 相同画质下 GPU 成本低于修改前。
- 快速运动时不出现肉眼可见历史拖影。
- 关闭新增 Curl、Ambient、Secondary 后可回退到旧画面。

## 8. 建议提交拆分

| 提交 | 内容 |
| --- | --- |
| 1 | 新增 Settings、Property ID、Uniform 和兼容默认值 |
| 2 | 删除 AABB，统一 CloudDomain 接口和球壳云域 |
| 3 | Weather G/B、Cloud Profile LUT 和 `SampleDensity` 重构 |
| 4 | Curl Noise 和 Detail 扰动 |
| 5 | Beer-Powder 和光照结构拆分 |
| 6 | Light March 提前退出和云内采样 |
| 7 | 自适应 View Step、球壳地平线剔除 |
| 8 | 保守深度 Mask |
| 9 | 自适应 FrameBlock |
| 10 | Settings Hash、Projection 和太阳变化重置 |
| 11 | 隐藏并删除确认废弃的字段和旧签名 |

每一步都必须可编译、可单独关闭，并保留旧配置的回退路径。

## 9. 最终复审结论

本轮实施中已经修正的问题：

- Unity D3D11 不允许在动态循环中隐式使用依赖导数的纹理采样，因此 Weather、Profile、
  Curl、Shape 和 Detail 均改为显式 LOD0。
- Weather Map 旧资产按 sRGB 制作，不能在没有重制资产时直接改为 Linear，否则
  Coverage/Precipitation 会被错误放大。
- 4x4 分帧只检测角速度不足，已经补充每帧位移阈值。
- 原验证只看云开关前后的差异，全屏均匀色也会误报；现已增加控制图、亮度方差检查，
  并将验证相机放到云层下方。
- 批量验证会创建空场景，现已恢复验证前场景。
- 深度 Mask 最终采用同 Shader 的低分辨率栅格 Pass，而不是计划初稿中的独立
  Compute Shader；功能和分辨率保持不变。

当前仍然存在的限制：

- 历史重投影仍只使用上一帧 View Matrix。相机平移视差、风场位移、云域移动和动态
  遮挡仍可能产生错误历史，需要在阶段 G 增加云代表深度和 World-Space 重投影。
- 没有逐像素历史年龄、亮度拒绝和低分辨率历史回退。
- `CloudDomainInterval` 当前返回一个连续区间。默认 `InnerRadius=0` 不受影响；
  若使用较大的内半径，球壳远端第二段不会参与积分。
- 没有场景云影、Transmittance Function Mapping 或 Beer Shadow Map。
- Cloud Profile LUT 和 Curl Noise 在未指定资产时使用运行时默认纹理，后续应提供
  可编辑资产和预览。
- 批量验证只覆盖独立验证场景的 Off、2x2、4x4 静止相机，没有覆盖实际场景性能、
  快速相机、动态遮挡和透明物体。
