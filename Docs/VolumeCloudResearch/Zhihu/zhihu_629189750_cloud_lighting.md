# 知乎：体积云实时渲染光照简单原理

原文：

https://zhuanlan.zhihu.com/p/629189750

公开摘要显示文章发布于 2023-05-14，核心结论是：

> 计算 Transmittance 和 Scattering 即可实现体积云渲染。

## 内容摘要

- 体积云最终颜色由背景透射和云内散射组成。
- Transmittance 使用 Beer-Lambert 定律计算。
- 沿光线进行离散采样，每步根据密度计算吸收和透射率。
- 每一步累加受当前 Transmittance 调制的 Scattering。
- 光照项通常包括：
  - 太阳光颜色
  - Phase Function
  - Sun Visibility/Shadowing
  - 云密度
- 简单方案通常只做单散射，画面容易背光偏黑。
- 进一步可增加 HG 相位、Powder、环境光和多次散射近似。
- Blue Noise、低步数和时间复用用于控制噪点和性能。

## 对当前 DSM SRP 的对应

- 当前 Shader 正是“Transmittance + Scattering”的积分结构。
- `VolumeCloudBeerLambert()` 对应 Beer-Lambert。
- `lightIntensity` 是逐步累计的 Scattering。
- `LightMarching()` 计算太阳方向 Visibility。
- `DarknessThreshold` 是简化的亮度/多次散射补偿。

## 推荐结合阅读

- `Articles/QiuTang_CloudLighting_Summary.md`
- `Articles/Leihuo_VolumetricCloud_Summary.md`
- `Horizon/2015_HorizonZeroDawn_Schneider.pdf`
