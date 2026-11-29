# 知乎：RayMarching 实时体积云渲染入门（上）

原文：

https://zhuanlan.zhihu.com/p/248406797

公开摘要显示文章发布于 2021-10-13，主题是使用 Ray Marching 实现 Box Cloud，并通过
Post Process 框架接入体积云。

## 内容摘要

- 体积云以屏幕后处理方式运行，对最终 Camera Color 进行全屏处理。
- 在视线上构造或限定一个云体积 Box。
- 使用射线与 AABB 求交得到有效 Ray March 区间。
- 结合场景深度，将步进终点限制在最近的不透明物体之前。
- 每一步采样云密度，并使用 Beer-Lambert 累计 Transmittance。
- 将每个采样点的光照散射累加到最终 Cloud Color。
- 使用 3D Noise 或 2D Noise 组合生成基础云形状。
- 使用 Blue Noise/FBM 打散步进起点，降低切片感。
- 文章属于入门上篇，重点是 Box Cloud 和 Ray March 基础闭环。

## 对当前 DSM SRP 的对应

- 当前 `VolumeCloudRayIntersectBox()` 对应 Ray-AABB 求交。
- 当前 `VolumeCloudRaymarching()` 对应屏幕后处理 Ray March。
- 当前深度限制使用 `CameraDepthTexture + linearDepth`。
- 当前 Blue Noise 起点偏移与文章思路一致。

## 可继续补充

- 下篇或后续文章可补充光照步进、噪声侵蚀和时间复用。
- 当前项目比入门方案多了 Weather、Second Light Ray March 和 Frame Block。
