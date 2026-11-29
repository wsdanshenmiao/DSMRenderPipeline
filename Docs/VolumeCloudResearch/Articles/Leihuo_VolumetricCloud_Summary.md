# 《体积云效果的实现，游戏世界的云合雾集》摘要

原文：

https://leihuo.163.com/institution/news/20230719/38423_1099592.html

来源：网易游戏雷火事业群

## 1. 建模

- 使用 3D 纹理保存程序化云密度场。
- 主参考包括 Horizon、Red Dead Redemption 2、Frostbite 和 Unity HDRP。
- Shape Noise 使用分形 Perlin-Worley。
- Detail Noise 使用分形 Perlin/Worley，用于侵蚀形状边缘。
- 3D Noise 必须 Tileable，才能支持无限滚动。
- Cloud Map 用 RGBA 保存：
  - R：Cloud Coverage
  - G：Cloud Type
  - B：Cloud Erosion
  - A：Cloud Wetness
- Cloud LUT 根据 Cloud Type 和高度提供 Density、Erosion、Ambient Occlusion。
- 复杂积雨云可通过高度控制 coverage 和 erosion，不必完全依赖 LUT 插值。

## 2. 动画

- 分为全局流动和局部流动。
- 全局流动为 Shape Noise 和 Detail Noise 使用独立速度和方向。
- Shape Noise 的 Y 轴滚动可以改变整体云分布。
- 局部流动使用 Flow Map。
- Flow Map 长时间滚动会拉伸纹理，常用双相位 Flow：
  - 采样 `fract(time)`
  - 采样 `fract(time + 0.5)`
  - 对两次结果插值

## 3. 光照

- 单散射由 Sun Transmittance、Phase Function、Visibility 和 Density 构成。
- 相位函数常用 Dual Henyey-Greenstein 近似前后向散射。
- 自阴影有两条主要路线：
  - 每个云采样点向太阳 Ray March。
  - Transmittance Function Mapping / Beer Shadow Map。
- TFM 把透射率曲线投影为傅里叶或基函数系数，成本明显低于高步数 Ray March。
- 多次散射通常用多次 Octave 单散射叠加近似。
- Beer's Powder 可近似云边缘和裂缝的暗边/糖粉效果。
- 环境光来自 Sky Light LUT、Probe 或 SH。
- 云底 AO、天空饱和度和 Aerial Perspective 需要单独调参。

## 4. 渲染流程

- Editor：
  - 笔刷绘制 Cloud Map
  - 绘制 Flow Map
  - 预生成 3D Noise 和 LUT
- Runtime：
  - 生成太阳透射率/TFM
  - 降分辨率 Ray March
  - 蓝噪声 Dither
  - Temporal Upsampling/滤波
  - 全分辨率混合与 Aerial Perspective

## 5. 性能优化

- 半分辨率或更低分辨率 Ray March。
- 4 帧或更高分帧更新。
- Blue Noise 抖动起点。
- Temporal Upsampling 去噪。
- 连续空密度时扩大步长并提升 Mip Level。
- 低步数 TFM 替代高成本自阴影 Ray March。

## 6. 对当前 DSM SRP 的启示

- 当前项目已有 3D Shape/Detail Noise、Weather、主光步进和 Frame Block。
- 缺少低分辨率上采样、TFM、多次散射和完整云影。
- 透明物与云的穿插仍是难题，需要专门深度或体积交互方案。
- 如果优先提升性能，半分辨率 Ray March 加可靠 Temporal Upsample 比继续增加步进更有效。
