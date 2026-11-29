# 《地平线：西之绝境》中的体积云渲染

## 来源

- 知乎标题（公开搜索索引已确认）：
  - 《地平线：西之绝境》中的体积云渲染
  - https://zhuanlan.zhihu.com/p/638496071
- 同题公开全文：
  - https://mp.weixin.qq.com/s/AN0zGQdF3q35jbseGr8cZQ
- 微信公众号正文署名：
  - Angelou Lv，腾讯互动娱乐技术美术
  - 发布账号：腾讯游戏学堂
- 机核补充全文：
  - https://www.gcores.com/articles/192369
  - https://www.gcores.com/articles/192613
  - https://www.gcores.com/articles/192965
- 官方 PDF：`../../Horizon/2022_NubisEvolved_HorizonForbiddenWest_Schneider.pdf`

知乎页面无法直接读取正文，因此本篇按标题完全一致的微信公众号文章和官方资料整理，
不把微信公众号署名直接认定为知乎页面的作者字段。

## 2022 版本的变化

相较 2015/2017 版本，Nubis Evolved 主要解决：

- 云层的分层渲染
- 地形对云的影响
- 特殊气象与剧情玩法需求
- 可在开放世界中持续编辑的云系统

## 1. 分层云系统

2022 版本把对流层云拆成两个主要子层：

- Stratus Sub-Layer：层积云、积云和对流云主体
- Cirrus Sub-Layer：卷云

两个子层使用不同的 NDF、光照模型和 Ray March 参数，不能简单共享同一份密度场。

### NDF

NDF 是 Nubis Data Field，用二维数据描述构建三维云体所需的控制信息。Stratus 层至少包括：

- Cloud Min Height
- Cloud Max Height
- Cloud Coverage
- Cloud Bottom Type
- Cloud Top Type
- Influence Mask

这些字段被映射到约 16 km x 16 km 的区域，渲染时再展开为三维云体。

### Dimensional Profile

新的密度模型称为 Dimensional Profile：

```text
Dimensional Profile = Vertical Profile * Cloud Coverage
```

垂直剖面由 Cloud Top Type 与 Cloud Bottom Type 组合得到，水平分布由 Cloud Coverage
和天气图控制。相比只使用一条高度梯度，这种表示更适合积云、层积云和浓积云之间的连续过渡。

### 细节侵蚀

3D Noise 仍是细节来源，但采样和组合方式经过优化：

- 低频 3D Noise 构建大型
- 高频 3D Noise 侵蚀轮廓
- 风场偏移在采样前施加
- Noise Composite 控制不同区域和高度上的细节强度

## 2. 光照模型

光照由三部分组成：

- Direct Scattering
- Ambient Scattering
- Cloud GI

直接光部分继续使用 Beer-Lambert、相函数和 Powder 类近似。环境散射主要考虑来自云顶
天空和云底地表的低阶近似。Cloud GI 用于弥补单次散射造成的背光过黑，并让云内部具有
大尺度明暗结构。

## 3. Ray Marching 调整

2022 版本针对 2.5D 云层和真正可进入的云体分别采用不同策略：

- 限制射线在云层内的有效区间
- 按距离和密度自适应步长
- 抖动采样起点
- 使用低分辨率与历史帧信息
- 减少完全在空区域的密度采样

## 4. 地形云

地形云使用 Envelope Model：

- 包络剖面描述山脉迎风坡上的云体外轮廓
- 复合噪声负责雕刻细节
- 风场沿地形轮廓产生更明显的动态
- 光照模型复用体积云体系
- Ray March 使用 Cone Step Mapping 等加速手段

地形云的 NDF 使用多个字段分别描述包络剖面、覆盖、风场和混合遮罩。

## 5. 超级风暴

Supercell 不是简单放大普通积云，而是由多个模块组合：

- 中心气旋
- 气旋柱
- 砧顶
- 超级风暴 NDF
- 内光源
- 闪电照明

这部分说明 Nubis 已经从“天空背景”变成可与任务、玩法和天气事件绑定的系统。

## 6. 未来方向

文章结尾把下一阶段指向 Nubis Volume Data Field，也就是后续 Nubis 3 的体素云数据模型。
因此 2022 的 2.5D Dimensional Profile 与 2023 的 3D NVDF 是连续演进，而不是两套无关算法。

## 对 DSM SRP 的启示

当前项目最值得优先借鉴的是：

- 用数据描述天气和云型，而不是把全部参数硬编码进 Shader
- 区分天空层云、卷云和真正可进入的体积云
- 将地形云当作独立密度模型处理
- 光照近似必须与密度模型分开设计
- 当云需要参与玩法时，编辑器和天气数据管线与 Shader 同样重要

当前项目暂时不应直接照搬整套 NDF 编辑器。先把单体云、天气图、Ray March 和时间复用
做正确，再加入分层和地形云更稳妥。
