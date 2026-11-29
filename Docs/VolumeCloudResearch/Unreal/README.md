# Unreal Engine Volumetric Cloud Official Documentation

## 官方文档

### Volumetric Cloud Component

英文：
https://dev.epicgames.com/documentation/en-us/unreal-engine/volumetric-cloud-component-in-unreal-engine

中文：
https://dev.epicgames.com/documentation/zh-cn/unreal-engine/volumetric-cloud-component-in-unreal-engine

本地快照：`SourcePages/volumetric-cloud-component.html`

要点：

- 体积云是材质驱动的物理近似系统。
- 使用 3D Volume 进行 Ray Marching。
- 支持动态时间、地面观察、飞行和进入太空的连续尺度。
- 使用 Multiple Scattering Octave 近似多次散射。
- 游戏项目建议优先使用 1 个多次散射 Octave，并通过 Contribution/Occlusion 调整外观。
- 支持 Ray-Marched Volume Shadow 和 Beer Shadow Map 两类云影。
- Ray-marched shadow 质量高、支持彩色自阴影，但距离和采样次数受限。
- Beer Shadow Map 更适合远景和低端主机，开销更低但精度较弱。
- Atmosphere Light 控制云投影、God Rays、云影贴图分辨率和云散射亮度。
- Sky Light Real Time Capture 可把云与大气共同用于动态天空环境光。
- Cloud Ambient Occlusion 用于表现云底和厚云区域的柔和遮蔽。

### Volumetric Cloud Material

英文：
https://dev.epicgames.com/documentation/en-us/unreal-engine/volumetric-cloud-material-in-unreal-engine

中文：
https://dev.epicgames.com/documentation/zh-cn/unreal-engine/volumetric-cloud-material-in-unreal-engine

本地快照：`SourcePages/volumetric-cloud-material.html`

要点：

- 默认材质位于 `Engine/EngineSky/VolumetricClouds`。
- 推荐从默认材质创建 Material Instance，不要直接修改 Engine Content。
- Cloud Layout 主要使用：
  - `Layout_CloudHeightProfile`
  - `Layout_CloudGlobalPattern`
  - `Layout_GlobalCloudMask`
- RGBA 通道分别对应不同类型云：
  - R：Stratocumulus
  - G：Altostratus
  - B：Cirrostratus
  - A：Nimbostratus
- Shape 区使用多层 3D Noise 拆分形状，控制 bias、contrast、scale 和 wind。
- Storm 区支持风暴云、闪电和额外密度/颜色控制。

### Volumetric Cloud Reference

英文：
https://dev.epicgames.com/documentation/en-us/unreal-engine/volumetric-cloud-reference-in-unreal-engine

本地快照：`SourcePages/volumetric-cloud-reference.html`

该页用于查询 Volumetric Cloud 组件、材质和大气光的完整属性。

### Sky Atmosphere Component

英文：
https://dev.epicgames.com/documentation/en-us/unreal-engine/sky-atmosphere-component-in-unreal-engine

本地快照：`SourcePages/sky-atmosphere-component.html`

体积云和天空大气需要联合观看，因为太阳透射率、环境光、Aerial Perspective、
God Rays 和实时天空捕获都发生在两者交叠的路径中。

## UE 方案与当前 DSM SRP 对照

| 能力 | Unreal Engine | 当前 DSM SRP |
| --- | --- | --- |
| 云体积 | 3D Volume + Ray March | AABB + Fullscreen Ray March |
| 材质驱动 | Volume Material | Shader + ScriptableObject 参数 |
| 多种云类型 | Height Profile + Global Pattern + Mask | Weather Map + Height Gradient |
| 多次散射 | Octave Approximation | 单次散射 + Darkness Threshold 近似 |
| 云影 | Ray March / Beer Shadow Map | 主光二次步进 |
| 环境光 | Sky Light / Atmosphere Light | 主光 + 简单环境项 |
| 时间复用 | Temporal Upscaling | 4/16 帧 Frame Block |
| Motion Vector | 引擎内建 | 尚未实现 |
| 透明穿插 | 受场景深度和材质限制 | 尚未完整处理 |

## 建议优先阅读

1. Volumetric Cloud Component
2. Volumetric Cloud Material
3. Sky Atmosphere Component
4. Volumetric Cloud Reference（实现参数时查阅）
