# Volume Cloud Handoff

更新日期：2026-11-30

## 1. 当前目标

当前项目是 `E:\Unity\Unity Project\DSMRenderPipeline`，目标是把现有 SRP 体积云
对齐用户指定的这篇文章：

https://zhuanlan.zhihu.com/p/638440336

这份文章对应 Horizon Zero Dawn 2015 方案。不要再默认套用 2017 Nubis 的
Low/High Coverage Weather Map 语义。

用户当前要求：

- 复刻 Horizon 2015 体积云效果
- Weather Map 的 R 为 Coverage
- Weather Map 的 G 为 Precipitation
- Weather Map 的 B 为 Cloud Type
- Shape R 使用真正的 Perlin-Worley
- Detail 最终应使用 Remap 侵蚀
- 优先解决当前全黑、没有基础云形状的问题

## 2. 工作区状态

- Git 分支：`main`
- HEAD：`b550d9a`
- 工作区有大量未提交修改
- 当前 `tmp/` 为未跟踪目录，包含研究资料和临时生成器
- 不要回退用户已有修改
- 没有创建 commit

当前修改文件：

```text
Assets/DSM RP/Editor/VolumeCloud/VolumeCloudMigrationVerifier.cs
Assets/DSM RP/Runtime/PostEffect/VolumeCloud/VolumeCloudPass.cs
Assets/DSM RP/Runtime/PostEffect/VolumeCloud/VolumeCloudSetting.cs
Assets/DSM RP/Shaders/PostEffect/VolumeCloud/VolumeCloud.hlsl
Assets/DSM RP/Shaders/PostEffect/VolumeCloud/VolumeCloud.shader
Assets/DSM RP/Shaders/PostEffect/VolumeCloud/VolumeCloudUtil.hlsl
Assets/Settings/PostEffect/VolumeCloud Setting.asset
Assets/VolumeCloud/Textures/Weather_No3DTex2.png.meta
Docs/VolumeCloudResearch/README.md
```

新增目录：

```text
Assets/VolumeCloud/Textures/Horizon/
Docs/VolumeCloudResearch/HorizonAlignmentImplementationPlan.md
tmp/
```

## 3. 用户偏好和操作约束

- 不要直接操控电脑，除非用户明确要求
- 用户要求截图检查时可以查看 Unity 画面
- 修改代码使用 `apply_patch`
- 注释使用中文
- 注释不要加句号
- 不要给简单表达式乱换行，例如：

```csharp
m_Material.SetFloat(m_WindHeightShearId, setting.m_WindHeightShear);
```

- 不要回退无关改动
- 不要继续把 2015、2017 和旧 URP 语义混在一条链里

## 4. 已生成纹理

目录：

```text
Assets/VolumeCloud/Textures/Horizon/
```

包含：

- `Horizon_ShapeNoise.asset`
  - 128x128x128
  - R 已通过 TileableVolumeNoise 生成 Perlin-Worley
  - GBA 保留 Horizon 参考 Worley 通道
- `Horizon_DetailNoise.asset`
  - 32x32x32
  - RGB Worley
- `Horizon_CurlNoise.png`
  - 128x128 RGB Turbulence
- `Horizon_ProfileLut.png`
  - 256x1
  - R Stratus
  - G Stratocumulus
  - B Cumulus
- `Horizon_WeatherMap.png`
  - 来自 2017 参考实现
  - R Low Coverage
  - G High Coverage
  - B Cloud Type
  - 这个语义与当前用户文章不一致

许可证：

```text
LICENSE-realtime-clouds.txt
LICENSE-TileableVolumeNoise.md
```

参考说明：

```text
Assets/VolumeCloud/Textures/Horizon/README.md
```

重要：如果继续使用用户文章中的 2015 语义，`Horizon_WeatherMap.png`
不能作为 Precipitation Map 使用。应改用旧项目的
`Assets/VolumeCloud/Textures/Weather_No3DTex2.png`，或重新制作：

```text
R Coverage
G Precipitation
B Cloud Type
```

## 5. 当前 Shader 状态

主要文件：

```text
Assets/DSM RP/Shaders/PostEffect/VolumeCloud/VolumeCloud.hlsl
Assets/DSM RP/Shaders/PostEffect/VolumeCloud/VolumeCloudUtil.hlsl
```

用户最近重构了 `SampleDensity`，引入了：

- 独立 `SampleShapeNoises`
- 独立 `SampleDetailNoise`
- 解析式高度密度函数 `VolumeCloudDensityHeightGradient`
- 根据高度切换 Detail 噪声极性

这些拆分方向合理，但当前实现有严重问题。

## 6. 当前已知错误

### P1 Shape 和 Detail UV 没有归一化

`SampleDensity` 当前使用世界坐标：

```hlsl
float3 uvw = currPos;
uvw += windDir * heightFraction * 500.0;
uvw += (windDir + float3(0.0, 0.1, 0.0)) * _Time.y * _WindSpeed;
```

随后直接传给 `SampleShapeNoises` 和 `SampleDetailNoise`。

但 Texture3D 采样坐标应在重复域中，例如：

```hlsl
float3 shapeUV = uvw / _CloudWeatherTileSize;
```

世界坐标是几千米量级，直接采样会造成高频混叠、碎片化或全黑。

### P1 Weather Map 通道语义错误

当前代码使用：

```hlsl
weather.lowCoverage = weatherTex.r;
weather.highCoverage = weatherTex.g;
weather.cloudType = weatherTex.b;
```

这是 2017 Nubis 语义，不是用户文章中的 2015 语义。

目标语义必须是：

```hlsl
weather.coverage = weatherTex.r;
weather.precipitation = weatherTex.g;
weather.cloudType = weatherTex.b;
```

### P1 Coverage 双重侵蚀

当前代码：

```hlsl
float cloudCoverage = pow(
    weather.lowCoverage,
    VolumeCloudRemap(heightFraction, 0.7, 0.8, 1.0, 0.75));

density = VolumeCloudRemap(
    density,
    cloudCoverage,
    1.0,
    0.0,
    1.0);

density *= cloudCoverage;
```

Coverage 同时作为 Remap 阈值和密度乘数，容易把密度压成零。

### P1 Detail 高度使用动画世界坐标

当前 Detail 内重新用 `uvw` 计算高度：

```hlsl
heightFraction = VolumeCloudDensityHeightFraction(
    uvw,
    _CloudShellMinHeight,
    _CloudShellMaxHeight);
```

`uvw` 包含风场和时间偏移，不是实际云层高度。应使用 `currPos`。

### P2 Cloud Type 插值不精确

`VolumeCloudDensityHeightGradient` 当前使用双重 lerp：

```hlsl
float a = lerp(stratus, stratocumulus, ...);
float b = lerp(stratocumulus, cumulus, ...);
return lerp(a, b, cloudType);
```

中间类型权重会非线性偏移。建议直接计算三点权重后 dot：

```hlsl
float first = saturate(1.0 - cloudType * 2.0);
float third = saturate((cloudType - 0.5) * 2.0);
float middle = 1.0 - first - third;

return
    stratus * first +
    stratocumulus * middle +
    cumulus * third;
```

如果严格按用户文章，Cloud Type 顺序应确认是：

```text
Stratus
Cumulus
Cumulonimbus
```

而不是当前 2017 风格的：

```text
Stratus
Stratocumulus
Cumulus
```

### P2 重复且失效的 Profile 路径

当前同时存在：

- `VolumeCloudDensityHeightGradient` 解析高度曲线
- `_CloudProfileLut`
- `GetCloudTypeWeights`
- `SampleCloudProfile`

但 `SampleDensity` 只使用解析曲线，Profile LUT 路径已经不再影响结果。

必须二选一：

```text
解析曲线
或
Profile LUT
```

不能两条路径同时保留却只使用一条。

### P2 失效参数

当前这些参数已经不再参与有效计算：

```text
_CloudCoverage
_WindHeightShear
_DensityMultiplier
```

风切变被硬编码为 `500.0`，应接回 `_WindHeightShear`。

## 7. 当前全黑问题

用户已确认：

- 移除 Detail 仍没有基础形状
- 经过 Coverage 计算后密度变为零
- Shape R 已替换成 Perlin-Worley

最重要的下一步不是继续调光照，而是：

1. 修正 World UV 归一化
2. 恢复 Weather R/G/B 语义
3. 去掉 Coverage 双重侵蚀
4. 输出 Shape、Coverage、Height Profile 的 Debug View
5. 确认基础密度后再恢复 Detail

## 8. 2015 文章的预期数据流

推荐目标结构：

```text
World Position
  -> Shape/Weather/Detail UV normalization
  -> Perlin-Worley base shape
  -> Height Function by Cloud Type
  -> Coverage from Weather R
  -> Precipitation from Weather G
  -> Detail Remap erosion
  -> Density
```

Weather：

```text
R Coverage
G Precipitation
B Cloud Type
```

Precipitation 预期作用：

- 转向 Cumulonimbus
- Coverage 向约 70% 过渡
- 增加密度和吸收
- 压暗云底

不要把 G 当作 High Coverage。

## 9. 当前光照已知问题

即使密度恢复，当前光照仍不是完整 Horizon：

- Phase 仍是 Cornette-Shanks，不是标准 HG
- 缺少双 HG Silver Lining
- 缺少低 LOD In-Scattering
- `m_LightMarchingCount` 只有 13
- Ambient 仍是低成本近似

密度问题解决前不要继续调光照。

## 10. 验证命令

C#：

```powershell
dotnet build DSMRenderPipeline.sln --no-restore
```

Shader：

```powershell
dxc -T ps_6_0 -E fragVolumeCloud `
  -D_FrameBlockOFF `
  -DSHADER_API_D3D11 `
  -DUNITY_COMPILER_DXC=1 `
  -I 'tmp\dxc' `
  -Fo NUL `
  'Assets\DSM RP\Shaders\PostEffect\VolumeCloud\VolumeCloud.hlsl'
```

把 `_FrameBlockOFF` 替换为 `_FrameBlock2X2` 和 `_FrameBlock4X4` 验证其他变体。

Unity 当前可能锁住项目。不要在编辑器打开时强行运行同一项目的 batchmode。

## 11. 新对话建议第一步

先阅读本文档，然后按以下顺序工作：

1. 把 Weather Map 恢复为 R Coverage、G Precipitation、B Cloud Type
2. 把 Shape/Detail UV 恢复为归一化坐标
3. 修正 Coverage，避免双重侵蚀
4. 恢复基础 Shape 可见性
5. 再处理 Cloud Type 三套高度曲线
6. 再恢复 Detail Remap
7. 最后处理 HG、Silver Lining、Low-LOD In-Scattering

不要在基础密度仍为零时继续调整光照参数。

## 12. 2026-12-03 对齐状态

当前实现已完成：

- 云域改为行星同心球壳
- 内球半径为行星半径加云底高度
- 外球半径为行星半径加云顶高度
- 相机进入 Shader 时沿Y轴增加行星半径
- 高度分数使用到行星中心的径向距离
- 默认云层高度为1500到4000米
- Shape和Detail恢复到归一化采样域
- Weather使用R Coverage、G Precipitation、B Cloud Type
- Precipitation驱动Cloud Type向Cumulonimbus和Coverage向70%过渡
- 移除了Coverage双重侵蚀
- Detail改用更宽的底部极性过渡并降低侵蚀强度
- View March使用64到128个潜在样本
- Shape-only粗采样步长为Full步长的两倍
- Shape命中后回退一个粗步长并切换Full采样
- 连续Full空样本后恢复Shape-only粗采样
- Light March改为5个太阳方向锥形样本
- 天气图已重制为稀疏降水分布

当前剩余差距：

- Phase仍不是标准双Henyey-Greenstein
- 缺少低LOD In-Scattering
- 缺少Beer Shadow Map
- 历史重投影仍以无限远云层近似
- 还没有云代表深度

## 13. 深度资源职责

当前`VolumeCloudConservativeDepth`是1/8分辨率的场景保守深度Mask：

- 数据来源为场景不透明深度
- 用于整块射线是否被场景几何遮挡
- 不是云代表深度
- 不能用于云历史重投影

项目中已有SSR使用的Hi-Z，但它由SSR内部临时创建：

- 生成时机晚于VolumeCloud
- 仅在SSR启用时存在
- 目前没有暴露为共享Renderer资源

后续合理方向是在体积云和SSR之前统一生成共享Hi-Z。共享Hi-Z仍然只表示场景几何深度，不能替代云代表深度。

云代表深度需要从Cloud Ray March单独输出，并与云颜色、透射率和上一帧View/Projection一起保存。

