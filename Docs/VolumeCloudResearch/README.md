# Volumetric Cloud Research Library

更新日期：2026-11-29

本目录收集实时体积云相关官方论文、演讲、引擎文档和技术文章。PDF 与官方课程索引已保存为
本地源文件；HTML 文章和知乎内容整理为 Markdown 摘要。

## 目录

| 目录 | 内容 |
| --- | --- |
| `Horizon/` | Guerrilla / Decima / Horizon 2015-2023 的官方体积云方案 |
| `Courses/` | SIGGRAPH Advances in Real-Time Rendering 课程索引 |
| `Unreal/` | Unreal Engine 官方体积云文档与本地 HTML 快照 |
| `Articles/` | 中文及英文技术文章摘要 |
| `Zhihu/` | 知乎文章和问题链接及摘要 |
| `Zhihu/HorizonSeries/` | Horizon 零之曙光、西之绝境、NUBIS 3 专题 |

## 实施计划

- `HorizonAlignmentImplementationPlan.md`

该文档列出当前项目与 Horizon 的差异、适合迁移项、需要修改的接口和变量，以及分阶段验收标准。

## 推荐阅读顺序

1. `Horizon/2015_HorizonZeroDawn_Schneider.pdf`
2. `Horizon/2017_Nubis_Decima_Schneider.pdf`
3. `Horizon/2022_NubisEvolved_HorizonForbiddenWest_Schneider.pdf`
4. `Horizon/2023_Nubis3_SIGGRAPH_Schneider.pdf`
5. `Unreal/README.md`
6. `Articles/README.md`
7. `Zhihu/README.md`
8. `Zhihu/HorizonSeries/README.md`

## 下载说明

- Horizon 2015-2023 四个时期均提供官方 PDF 和 PPT。
- 四份 PDF 已下载到 `Horizon/`。
- 完整 PPT 均内嵌大量视频，体积分别约为 967 MB、847 MB、1.53 GB 和 1.48 GB，因此未批量下载；
  官方链接和文件大小记录在 `Horizon/README.md`。
- Epic 官方文档是 HTML 页面，已保存原始 HTML 快照，并在 `Unreal/README.md` 中整理要点。
- 知乎有反爬验证，无法直接读取全文。`Zhihu/` 中的摘要基于公开搜索摘要、文章标题、
  可见目录信息和对应主题背景整理，并明确标注了访问限制。
- 资料版权归原作者和原发布方所有，本目录仅用于项目内部技术研究与来源追溯。

## 与当前 DSM SRP 的关系

当前项目的实现最接近 Horizon/Nubis 的基础结构：

- Perlin-Worley 3D 形状噪声
- Worley 3D 细节侵蚀
- Weather/Coverage 控制
- Ray marching
- Beer-Lambert 透射率
- 主光方向上的二次步进
- 蓝噪声与分帧更新
- 独立云纹理与场景颜色合成

暂未完整实现：

- 相机重投影和完整 Motion Vector
- 多次散射近似
- Transmittance Function Mapping / Beer Shadow Map
- 低分辨率 Temporal Upsampling
- 云对场景的投影和环境光精细耦合
- 透明物体与体积云的正确穿插
