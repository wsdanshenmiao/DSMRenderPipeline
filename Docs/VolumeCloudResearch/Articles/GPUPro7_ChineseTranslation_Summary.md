# GPU Pro 7《实时体积云》中文翻译摘要

原文：

https://blog.csdn.net/b8566679/article/details/123446496

该文是 Horizon Zero Dawn 官方实时体积云方案的中文翻译，并附带 Unity 工程。

## 建模

- 低层云和积雨云采用体积 Ray March。
- 高层薄云适合 2D Texture。
- 基础形状使用 Perlin-Worley Noise。
- 使用多个频率的 Worley FBM 增加圆润、花椰菜状边缘。
- 预生成两张 3D Texture：
  - 低频 Shape Noise
  - 高频 Detail Noise
- 使用 Weather Map 控制 coverage、rain 和 cloud type。
- 使用三个 Density Height Function 表示不同云类型。

## Density 采样

- 采样低频 Perlin-Worley。
- 用 Worley FBM 膨胀基础形状。
- 乘以 Height Gradient。
- 根据 Weather Coverage 扩展和衰减密度。
- 使用高频 Worley FBM 侵蚀边缘。
- 底部反转细节噪声，顶部正向侵蚀，形成翻滚感。
- 用风场和高度偏移制造剪切和上升运动。

## 光照

- Beer-Lambert 计算 Transmittance。
- Henyey-Greenstein Phase Function 表现前向散射和银边。
- Beer's Powder 改进多次散射和暗边表现。
- 降水属性可以增加云底厚度和暗度。
- 光照 Visibility 沿太阳方向做二次 Ray March。

## 优化

- 只对可能产生云的区间执行完整采样。
- 使用低分辨率、Temporal Reprojection 和 Upscaling。
- 蓝噪声消除低步数切片。
- 连续空区域增大步长或降低 Mip。
- 设计目标是 PS4 约 2 ms GPU 和 20 MB 内存预算。

## 与当前项目的关系

当前 Shader 是该方案的简化移植：

- 保留 Perlin-Worley/Worley、高度函数、Weather、Powder/Threshold 和二次光照步进。
- 未实现完整的云类型 Weighted Height Functions。
- 未实现可靠的 Temporal Reprojection。
- 未实现 Beer Shadow Map/TFM。
- 未实现低分辨率重建。
