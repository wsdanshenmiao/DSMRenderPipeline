# 《地平线：西之绝境》中的 NUBIS 3 系统

## 来源

- 用户提供的知乎链接：
  - https://zhuanlan.zhihu.com/p/654975738
- 公开搜索索引确认的知乎标题：
  - 《地平线：西之绝境》中的 NUBIS 3 系统
- 同题公开全文：
  - SIGGRAPH 2023 | 《地平线 西之绝境》DLC「燃烧海岸」中的体积云系统 NUBIS 3
  - https://mp.weixin.qq.com/s/RNFUJFwCJ1IfkzEPamus3g
- 微信公众号正文署名：
  - Angelou Lv，腾讯互动娱乐技术美术
  - 发布账号：腾讯游戏学堂
- 官方 SIGGRAPH 2023 课程：
  - https://advances.realtimerendering.com/s2023/index.html
- 官方 PDF：
  - https://advances.realtimerendering.com/s2023/Nubis%20Cubed%20(Advances%202023).pdf
- 本地 PDF：
  - `../../Horizon/2023_Nubis3_SIGGRAPH_Schneider.pdf`

知乎正文受 JavaScript 验证拦截，无法直接读取。本摘要依据同题微信公众号全文与官方资料，
不把微信公众号署名直接认定为知乎页面的作者字段。

## Nubis 3 的定位

Nubis 3 是面向《地平线：西之绝境》DLC“燃烧海岸”的体素云方案。它解决的核心问题是：

- 玩家和飞行坐骑可以真正进入云内
- 需要在 4 km x 4 km、约 500 m 高的场景范围内放置云
- 需要保留飞行穿云时的近景细节
- 需要雷暴、闪电、云内战斗等玩法级交互
- 仍要维持 PS5 性能预算

它不是简单增加 Ray March 步数，而是把 2015/2022 的 2.5D 剖面扩展成可编辑的三维体素云。

## 1. 云建模

离线建模使用 Houdini：

- Andrew Schneider 早期开发的 Aero 流体求解器用于“生长”云和烟雾
- Atlas Tool 用于组合单体云、二次编辑、挤压和打洞
- Mesh 可以转成 VDB
- VDB 可以继续生成 Mesh SDF / 3D 距离场

最终进入引擎的不是直接采样的稀疏 VDB，而是烘焙后的 NVDF 数据。

### NVDF

Nubis Volume Data Field 包含三类核心信息：

- Dimensional Profile
- Detail Type
- Density Scale

GPU 端的 Mapping Data 使用 RGB 三通道 3D 纹理：

- R：Dimensional Profile
- G：Detail Type
- B：Density Scale

文中给出的体积纹理规格是 512 x 512 x 64，BC6 压缩，约 16.777 MiB。

### 空间范围

燃烧海岸案例的场景范围约为：

- 水平：4 km x 4 km
- 高度：500 m
- 逻辑体素网格：2048 x 2048 x 256

并未使用稀疏体素，主要原因是开发周期和实现复杂度。工程上用局部实体素网格、压缩数据
和空区域跳过控制成本。

## 2. 细节侵蚀

Nubis 3 将云的细节分为两类：

- Billow：向上发展时受冷空气挤压形成的鼓包、翻卷结构
- Wispy：向低密度区域扩散形成的丝缕、絮状结构

细节纹理为 128 x 128 x 128 RGBA：

- R：低频 Curl-Alligator
- G：高频 Curl-Alligator
- B：低频 Alligator
- A：高频 Alligator

Alligator 噪声能够在一张纹理中提供足够丰富的信号，减少多次采样逆 Worley 分形噪声的成本。

## 3. 全局 SDF 与自适应 Ray March

加速的核心来源是空区域跳过：

- 射线与云体素边界或场景几何求交，得到有限步进区间
- 在云体外查询全局 SDF
- SDF 大于零时直接跳过到距离表面更近的位置
- 进入云体后改用随距离增长的自适应步长
- 使用时间抖动偏移减少降采样噪点
- 用压缩 SDF 控制内存带宽

文中使用定制的 BC1 方案把 SDF 分通道压缩，再在 Shader 中重组。因为 SDF 本身平滑，
这种做法仍能保持接近 16-bit 的精度并减少约 10% 到 30% 的内存带宽压力。

## 4. 照明

照明体素分辨率低于密度体素，文中给出的比例约为 1/8：

- 密度网格：2048 x 2048 x 256
- 照明网格：256 x 256 x 32
- 照明信息先积分，再供 Ray March 查询

Dimensional Profile 在照明中同时充当概率密度场，用于近似：

- 主光透射
- 环境散射
- 云内次级散射
- 云团内部发光与闪电能量

这样可以在每个可见采样点避免完整的次级 Ray March。

## 5. 雷暴云与玩法

雷暴云利用 Nubis 的体素建模能力构造：

- 云内可飞行通道
- 中央能量结构
- 内部电弧与地面放电
- 局部降雨
- 雷鸟战斗后的云体消散

这部分体现了从“天空看起来像云”到“云是可探索、可编辑的玩法空间”的变化。

## 对 DSM SRP 的启示

不应直接照搬的部分：

- 全局 2048 x 2048 x 256 体素系统
- 三位一体 NVDF 烘焙、Houdini Aero 和 Atlas Tool
- 完整照明体素与雷暴玩法

值得优先借鉴的部分：

- 先做空区域跳过，再做更精细的密度采样
- SDF、自适应步长和时间抖动应作为一套机制设计
- 密度与照明数据分离，降低逐采样成本
- 对“天空云”和“可进入体积云”使用不同预算等级
- 编辑器、天气和渲染数据结构要一起设计

对当前项目的现实路线：

```text
现有 Weather + Perlin-Worley Ray March
        ↓
补齐运动矢量、重投影和历史拒绝
        ↓
加入深度感知低分辨率上采样
        ↓
加入 SDF / 高度场空区域跳过
        ↓
再考虑多层云和可进入体素云
```
