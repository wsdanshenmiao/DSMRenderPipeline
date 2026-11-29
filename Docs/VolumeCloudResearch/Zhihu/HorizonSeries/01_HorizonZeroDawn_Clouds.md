# 《地平线：零之曙光》体积云方案

## 来源状态

- Zhihu 原始链接：尚未确认，不能用一个相邻文章 ID 或搜索结果中的无关链接代替。
- 机核全文对照：
  - https://www.gcores.com/articles/185926
  - https://www.gcores.com/articles/186226
- 官方 PDF：`../../Horizon/2015_HorizonZeroDawn_Schneider.pdf`
- 机核作者：Hakumen

本篇摘要依据官方 SIGGRAPH 2015 资料与机核上下两篇全文整理，不声称已经读取了
用户记忆中的那篇知乎原文。

## 问题背景

2015 年版本的约束是 PS4 性能预算。体积云需要：

- 在天空形成大尺度、可信的云景轮廓
- 支持云量、云类型、风向和天气变化
- 在物体前方、后方和穿过云层时保持一致的深度关系
- 具备直接光、透射、相函数和多次散射的近似
- 能适配相机抬头观察天空的性能预算

早期的预生成云资源、Billboard 和多边形云方案都曾尝试过，但存在不可动态变化、
内阴影无法快速重算、穿插效果差或内存和 Overdraw 过高等问题。

## 建模结构

最终方案使用 Ray Marching 加多层程序化噪声，而不是加载独立云模型：

- 128 x 128 x 128 四通道 3D 纹理：
  - R：Perlin-Worley 噪声
  - GBA：频率递增的 Worley 噪声
  - 用途：定义云的宏观形状
- 32 x 32 x 32 三通道 3D 纹理：
  - 三个频率递增的 Worley 噪声
  - 用途：侵蚀边缘、增加细节
- 128 x 128 三通道 2D 纹理：
  - Curl Noise
  - 用途：扰动云体并制造湍流和流动感
- Weather Map：
  - Coverage
  - Precipitation
  - Cloud Type
- Height Gradient / Height Density：
  - 控制云底、云顶和不同高度上的密度分布
  - 在层云、积云和层积云之间过渡

Perlin-Worley 用来同时保留 Perlin 噪声的连通性和 Worley 噪声的花椰菜状鼓包。
第二个 Worley 3D 纹理通过相减侵蚀基础云体，再叠加 Curl Noise 和风场动画。

## 光照与渲染

核心光照模型包括：

- Beer-Lambert 透射率
- Henyey-Greenstein 相函数
- Beer's Powder 近似
- 沿太阳方向进行次级光线步进，估计光学深度
- 环境光与多次散射的低成本补偿
- 低分辨率 Ray March、深度感知上采样和时间复用

这些处理的目标不是物理上完整的体积光传输，而是在主机预算内保留云体亮部、暗部、
银边和内部层次。

## 性能策略

- 先对射线与云层包围区域求交，限制步进区间
- 根据相机距离和噪声自适应调整步长
- 使用 Blue Noise/抖动打散步进起点
- 降低云渲染分辨率并上采样
- 在低密度区域提前退出
- 将光照与云密度分开优化，避免每个可见采样都执行完整太阳方向步进

## 对 DSM SRP 的映射

当前 DSM 体积云已经具备该时期最重要的基础：

- 3D Perlin-Worley / Worley 纹理
- Weather Map 与 Coverage
- Ray-AABB 包围体积求交
- Beer-Lambert 积分
- 太阳方向二次步进
- Blue Noise 和帧间累积

尚未完整迁移或需要继续核查的部分：

- Beer's Powder 是否与 URP 原实现一致
- 太阳方向步进是否支持空区域跳过
- 低分辨率上采样是否使用深度和法线
- 时间复用是否具有正确的历史拒绝和重投影
- 云影是否投射到场景物体
- 透明物体的深度和合成顺序

## 阅读结论

零之曙光方案的核心不是某一个昂贵函数，而是“有限性能预算下的组合”：

```text
Weather / Height Gradient
        +
Perlin-Worley 基础形状
        +
Worley 细节侵蚀
        +
Ray Marching
        +
Beer / HG / Powder
        +
低分辨率、抖动和时间复用
```

这条组合路径仍然是当前 DSM 实现的主要架构基础。
