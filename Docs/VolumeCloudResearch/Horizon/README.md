# Horizon / Decima Volumetric Cloud Collection

## 2015：Horizon Zero Dawn

标题：The Real-Time Volumetric Cloudscapes of Horizon Zero Dawn

作者：Andrew Schneider，Guerrilla Games
会议：SIGGRAPH 2015，Advances in Real-Time Rendering

本地文件：

- `2015_HorizonZeroDawn_Schneider.pdf`
- 99 页

官方来源：

- Guerrilla 页面：https://www.guerrilla-games.com/read/the-real-time-volumetric-cloudscapes-of-horizon-zero-dawn
- PDF：https://d3d3g8mu99pzk9.cloudfront.net/AndrewSchneider/The-Real-time-Volumetric-Cloudscapes-of-Horizon-Zero-Dawn.pdf
- 完整 PPT（约 967 MB）：https://d3d3g8mu99pzk9.cloudfront.net/AndrewSchneider/Siggraph15_Schneider_Real-Time_Volumetric_Cloudscapes_of_Horizon_Zero_Dawn.pptx

核心内容：

- 使用 3D Perlin-Worley 噪声建立云的基础形状。
- 使用额外 3D Worley 噪声侵蚀边缘和添加细节。
- 使用 Density Height Gradient 区分层云、层积云和积云。
- 使用 Weather Map 控制 coverage、precipitation 和 cloud type。
- 使用高度偏移、风场和多频率滚动产生云的流动。
- 使用 Beer-Lambert、Henyey-Greenstein 相位函数和 Beer's Powder 近似。
- 使用低分辨率、上采样、时间复用和早期退出降低光追步进成本。
- 目标是在 PS4 上以约 2 ms GPU 成本完成大范围云景。

对当前项目的直接启发：

- 当前 Shader 的 Perlin-Worley、Weather、Blue Noise 和二次光照步进来源于此方案。
- Beer's Powder、精细天气类型和高质量云影尚未完整迁移。

## 2017：Nubis / Decima

标题：Nubis: Authoring Real-Time Volumetric Cloudscapes with the Decima Engine

作者：Andrew Schneider，Guerrilla Games
会议：SIGGRAPH 2017，Advances in Real-Time Rendering

本地文件：

- `2017_Nubis_Decima_Schneider.pdf`
- 108 页

官方来源：

- Guerrilla 页面：https://www.guerrilla-games.com/read/nubis-authoring-real-time-volumetric-cloudscapes-with-the-decima-engine
- PDF：https://d3d3g8mu99pzk9.cloudfront.net/AndrewSchneider/Nubis-Authoring-Realtime-Volumetric-Cloudscapes-with-the-Decima-Engine-Final.pdf
- 完整 PPT（约 847 MB）：https://d3d3g8mu99pzk9.cloudfront.net/AndrewSchneider/Nubis+-+Authoring+Realtime+Volumetric+Cloudscapes+with+the+Decima+Engine+-+Final.pptx

核心内容：

- 从 HZD 的云渲染原型演化为 Decima 引擎中的可编辑云系统。
- 强调天气图、Cloud Type、覆盖率和美术可控的形态生成。
- 将建模、动画、光照和性能预算整合为完整生产流程。
- 讨论多次散射、云影、时间复用和云在开放世界中的尺度问题。

对当前项目的直接启发：

- 当前 Weather Map 和形状参数的命名沿用了该时期方案。
- 当前项目缺少同样的美术编辑层和云类型预设。

## 2022：Horizon Forbidden West

标题：Nubis, Evolved: Real-Time Volumetric Clouds for Skies, Environments, and Lighting

作者：Andrew Schneider，Guerrilla Games
会议：SIGGRAPH 2022，Advances in Real-Time Rendering

本地文件：

- `2022_NubisEvolved_HorizonForbiddenWest_Schneider.pdf`
- 207 页

官方来源：

- SIGGRAPH 2022 课程索引：https://advances.realtimerendering.com/s2022/index.html
- PDF（无内嵌视频）：https://advances.realtimerendering.com/s2022/SIGGRAPH2022-Advances-NubisEvolved-NoVideos.pdf
- 完整 PPT（约 1.53 GB）：https://d3d3g8mu99pzk9.cloudfront.net/AndrewSchneider/NubisEvolved-1080p.pptx

核心内容：

- 从 PS4 天空云扩展到 PS5 的天空、环境云和云内场景。
- 引入更适合游戏环境的云建模和渲染方法。
- 使用 Temporal Upscaling 降低高质量体积云成本。
- 讨论快速移动云和低成本云内部光照。
- 将天空云、体积环境和光照统一到新版 Nubis Cloud System。

对当前项目的直接启发：

- 当前项目的 Temporal Frame Block 只是最基础的时间复用，不具备完整重投影和上采样。
- 如果要继续向现代方案靠近，应优先补齐 Motion Vector 和高斯重建/上采样。

## 2023：Nubis 3 / Horizon Forbidden West DLC

标题：Nubis 3: Methods (and madness) to model and render immersive real-time voxel-based clouds

作者：Andrew Schneider，Guerrilla Games
会议：SIGGRAPH 2023，Advances in Real-Time Rendering

本地文件：

- `2023_Nubis3_SIGGRAPH_Schneider.pdf`
- 官方无视频 PDF

官方来源：

- SIGGRAPH 2023 课程索引：https://advances.realtimerendering.com/s2023/index.html
- PDF：https://advances.realtimerendering.com/s2023/Nubis%20Cubed%20(Advances%202023).pdf
- 1080p 完整 PPT（约 1.48 GB）：https://d3d3g8mu99pzk9.cloudfront.net/AndrewSchneider/Nubis%20Cubed%20-%201080.pptx
- 4K 完整 PPT：https://d3d3g8mu99pzk9.cloudfront.net/AndrewSchneider/Nubis%20Cubed%20-%204k.pptx

核心内容：

- 为“燃烧海岸”DLC 提供可进入、可编辑的三维体素云。
- 使用 NVDF 存储 Dimensional Profile、Detail Type 和 Density Scale。
- 使用全局 SDF、自适应步长和时间抖动跳过空区域。
- 密度与照明体素分离，降低 Ray March 的重复计算。
- 将体素云用于雷暴、云内通道和剧情战斗。

对当前项目的直接启发：

- 当前项目不需要立即引入全局体素云，但应优先实现空区域跳过。
- SDF、自适应步长和历史重投影必须作为一体设计。
- 云如果需要参与玩法，编辑器、天气和渲染数据结构不能分离设计。

## 知乎专题对照

中文解读和逐篇摘要见：

- `../Zhihu/HorizonSeries/README.md`

该专题包含用户指定的 NUBIS 3 知乎链接、已确认标题的西部禁地知乎条目，以及可公开访问的
微信公众号同题全文和机核粗读。知乎直连受验证限制，出处和作者状态在该目录中单独说明。

## 文件完整性

PDF SHA-256：

- `SHA256SUMS.txt`

下载日期：2026-11-28

## Horizon 四个时期的演进

```text
2015 Horizon Zero Dawn
  ├─ Perlin-Worley 3D noise
  ├─ Weather Map
  ├─ Beer / HG / Powder
  └─ PS4 2ms 目标

2017 Nubis / Decima
  ├─ 可编辑生产流程
  ├─ 云类型和天气控制
  ├─ 多次散射与云影
  └─ 开放世界部署

2022 Nubis Evolved / Horizon Forbidden West
  ├─ PS5 高质量云
  ├─ Temporal Upscaling
  ├─ 云内环境
  └─ 统一云与光照系统

2023 Nubis 3 / Burning Shores
  ├─ NVDF 体素云
  ├─ 全局 SDF 空区域跳过
  ├─ 密度/照明体素分离
  └─ 可进入、可参与玩法的云
```
