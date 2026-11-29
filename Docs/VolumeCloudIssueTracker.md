# Volume Cloud Issue Tracker

更新日期：2026-11-28

## 问题状态

| 编号 | 严重度 | 问题 | 状态 |
| --- | --- | --- | --- |
| 1 | 中 | Henyey-Greenstein 指数与分母数值稳定性 | 已修复 |
| 2 | 中 | 体积云主光未遵循 LightingPass 的 Rendering Layer 过滤 | 待修复 |
| 3 | 中 | Remap、权重归一化和参数范围存在除零/NaN 风险 | 已修复 |
| 4 | 中 | Temporal 历史纹理没有相机重投影 | 待实现 |
| 5 | 中 | 透明物体不能正确遮挡体积云 | 待设计 |
| 6 | 低 | C# 默认值与测试资产序列化值不一致 | 已修复 |
| 7 | 低 | 相机历史 RTHandle 不会主动清理失效相机 | 待修复 |

## 1. 相函数数值稳定性

状态：已修复。

文件：

- `Assets/DSM RP/Shaders/PostEffect/VolumeCloud/VolumeCloudUtil.hlsl`

处理：

- 相位函数指数使用浮点 `1.5`。
- `anisotropy` 限制在 `[-0.999, 0.999]`。
- 相位函数分母最小值为 `1e-4`。

## 2. 主方向光层过滤

状态：待修复。

当前 `VolumeCloudPass.GetMainDirectionalLight()` 选择第一个可见方向光，而
`LightingPass.SetupLights()` 会按照 `light.renderingLayerMask & renderLayerMask` 过滤。

推荐修复：

1. 在 `LightingPass` 选主光时同步输出主光方向和颜色。
2. 将主光数据加入 `LightResources`。
3. `PostEffectManager` 或体积云 Pass 读取相同 `LightResources`。
4. 删除体积云内部独立选灯逻辑。

## 3. 除零和 NaN

状态：已修复。

文件：

- `Assets/DSM RP/Shaders/PostEffect/VolumeCloud/VolumeCloudUtil.hlsl`
- `Assets/DSM RP/Shaders/PostEffect/VolumeCloud/VolumeCloud.hlsl`
- `Assets/DSM RP/Runtime/PostEffect/VolumeCloud/VolumeCloudSetting.cs`

处理：

- `VolumeCloudRemap()` 对退化区间返回目标下界。
- 高度范围无效时返回 0。
- 形状和细节权重增加安全归一化；全零权重回退到等权。
- `DensityOffset` 在 Shader 内限制到 `[0.001,1]`。
- Inspector 限制 `DensityOffset` 和 `CloudScatter` 的有效范围。

## 4. Temporal 重投影

状态：待实现。

当前历史纹理直接按当前屏幕 UV 采样。相机移动会产生拖影。

方案文档：

- `Docs/VolumeCloudMotionVectorPlan.md`

## 5. 透明物体遮挡

状态：待设计。

当前体积云步进读取不透明深度，透明物体通常不写深度，无法限制云层步进。

可选方案：

- 对指定透明物体执行写入深度的 ColorMask 0 Prepass。
- 使用 `OccludesVolumetric` 专用 Layer。
- 将透明深度与不透明深度组合后再执行体积云步进。
- 对云前、云后的透明物体进行分层或 Stencil 合成。

## 6. 默认值与资产值

状态：已修复。

`VolumeCloudSetting` 字段默认值与 `VolumeCloud Setting.asset` 已同时对齐到
URP 源工程的有效配置：

- 形状步进 `200`
- 光照步进 `50`
- 4 帧模式
- 云盒中心 `(0,1500,0)`
- 云盒尺寸 `(8000,1500,8000)`

后续新增参数时仍应增加 `Reset()` 或版本迁移，避免再次出现默认值与资产值分叉。

## 7. 相机历史资源清理

状态：待修复。

当前 `VolumeCloudPass` 按相机 Instance ID 保存历史纹理，只在 Pass Dispose 时统一释放。

处理建议：

- 为 `CameraState` 增加 `LastUsedFrame`。
- 每帧标记仍在使用的相机。
- 渲染结束后清理连续多帧未使用的相机状态并释放 RTHandle。
- 管线销毁时保留最终 Dispose 兜底。

## 验证

- C#：`dotnet build Assembly-CSharp.csproj` 通过，0 错误。
- Unity：项目已加载，未发现新的 Shader、脚本或运行时异常。
- 本轮只修复问题 1 和 3；Motion Vector 进入方案设计阶段，尚未修改渲染管线资源。
