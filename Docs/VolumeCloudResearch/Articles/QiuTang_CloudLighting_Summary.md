# 《实时体积云渲染的光照细节》摘要

原文：

https://qiutang98.github.io/post/实时渲染开发/实时体积云渲染/

作者：月光下的旅行。

## 1. 基础积分

- 根据星球半径和云层上下高度计算云壳层。
- 视线与云层相交得到起点 `a` 和终点 `b`。
- 最终颜色由两部分组成：
  - 天空背景乘云层 transmittance。
  - 沿视线的 in-scattering。
- Transmittance 使用简化 Beer-Lambert 公式。
- 因为云密度非均匀，需要在 `b -> a` 方向离散 Ray March。

## 2. 光照组成

- 单散射：
  - Sun Atmosphere Transmittance
  - Phase Function
  - Sun Visibility
  - Cloud Density
- 相位函数使用 Dual HG 拟合前后向散射。
- Sun Visibility 从当前采样点向太阳 Ray March。
- 文章参考 Frostbite 的散射积分形式，提高能量积分质量。

## 3. 大气与景深

- Ray March 时累计 Transmittance 加权坐标。
- 使用加权云深度计算 Aerial Perspective，而不是每个采样点单独处理。
- 云底和云顶的大气透射率可以插值，减少大气 LUT 采样。

## 4. 间接光与多次散射

- 仅计算太阳直接光会造成背光面全黑。
- 使用 Sky Light、SH 或天空球环境光补足背光。
- 增加向上方向的 Ambient Trace 可以恢复背光细节。
- 多次散射常用额外折半衰减的 scattering octave 近似。
- Ambient 多次叠加可能抹平体积细节，需要限制贡献次数。

## 5. Beer's Powder 与风格化

- 使用 Horizon 系列的 Powder Effect 强调云缘和内部空隙。
- 可加入高度、视线与光照夹角、深度概率等控制。
- 将视线项改为 `-abs(VoL)` 可获得更强的卡通/风格化云边缘。

## 6. 对当前 DSM SRP 的启示

- 当前 Shader 的主光二次步进对应 Sun Visibility。
- 当前没有独立天空大气 LUT，因此云底/云顶大气颜色仍有简化空间。
- 当前 Darkness Threshold 不是完整的多次散射近似。
- 可优先增加低成本 Ambient Trace、Aerial Perspective 和 Dual HG。
