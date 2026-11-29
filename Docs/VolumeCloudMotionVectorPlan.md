# Volume Cloud Motion Vector And Reprojection Plan

更新日期：2026-11-28

## 目标

消除体积云 temporal 历史在相机移动时的拖影，并为后续 TAA、SSR、动态物体历史校验提供
标准 Motion Vector。

方案分两步：

1. **Phase A：体积云相机重投影**
2. **Phase B：完整屏幕空间 MotionVector Texture**

Phase A 解决当前体积云相机移动问题；Phase B 解决动态物体和通用后处理需求。

## 当前管线缺口

- `ForwardCameraRendererTextures` 没有 Motion Vector 纹理。
- `SetupPass` 只创建 Color、Depth、Normal 三个附件。
- `GeometryPass` 没有请求 `PerObjectData.MotionVectors`。
- Lit Shader 只输出 Color 和 Normal。
- 相机没有保存上一帧 ViewProjection。
- 体积云历史直接使用当前 UV 采样。

## Phase A：体积云相机重投影

### 数据结构

为每个相机保存：

```csharp
struct CameraHistory
{
    public Matrix4x4 PreviousViewProjection;
    public Matrix4x4 PreviousNonJitteredViewProjection;
    public bool HasHistory;
}
```

当前矩阵：

```csharp
Matrix4x4 viewProjection =
    GL.GetGPUProjectionMatrix(camera.projectionMatrix, renderIntoTexture) *
    camera.worldToCameraMatrix;
```

如果后续加入 TAA jitter：

- Raster 使用 Jittered Projection。
- Motion Vector 使用 Non-Jittered Projection。

### Shader 重投影

从当前深度重建世界坐标：

```hlsl
float3 worldPos = ReconstructWorldPosition(uv, depth);
float4 previousClip =
    mul(_PreviousViewProjectionMatrix, float4(worldPos, 1));
float2 previousNDC = previousClip.xy / previousClip.w;
float2 previousUV = previousNDC * 0.5 + 0.5;
```

体积云历史采样从：

```hlsl
SAMPLE_TEXTURE2D(_CloudBackTex, sampler_CloudBackTex, i.uv)
```

改为：

```hlsl
SAMPLE_TEXTURE2D(_CloudBackTex, sampler_CloudBackTex, previousUV)
```

历史无效时返回：

```hlsl
float4(0, 0, 0, 1)
```

其中 RGB 表示散射，Alpha 表示透射率。

### 历史有效性

至少检查：

- `previousClip.w > 0`
- `previousUV` 位于 `[0,1]`
- 当前相机不是 cut/reset 帧
- 分辨率、FrameBlock 或云层设置发生变化时禁用历史
- 可选：比较上一帧深度，拒绝遮挡变化区域

若启用风场，需要将世界坐标反向平流：

```hlsl
worldPos -= windVector * deltaTime;
```

再投影到上一帧，否则风动画本身会成为拖影。

### Phase A 验收

- 相机平移时云层固定在正确世界位置。
- 相机旋转时历史采样位置正确。
- 相机 cut 时自动清空历史。
- 无风时静态云无明显拖影。
- 开启风场后无明显方向性残影。

## Phase B：完整 MotionVector Texture

### 1. 增加相机纹理

在 `ForwardCameraRendererTextures` 增加：

```csharp
m_MotionVectorTextureId
m_MotionVectorTexture
```

格式建议：

```csharp
GraphicsFormat.R16G16_SFloat
```

### 2. SetupPass 创建并清理

MRT 从：

```text
Color0 = CameraColor
Color1 = Normal
```

扩展为：

```text
Color0 = CameraColor
Color1 = Normal
Color2 = MotionVector
```

所有 Clear 路径都必须保证 MotionVector 被清零。不能只依赖 Color Clear 的路径。

### 3. GeometryPass 请求对象运动数据

RendererListDesc 的 rendererConfiguration 增加：

```csharp
PerObjectData.MotionVectors
```

RenderGraph 声明 MotionVector Texture 为可写，Opaque 和需要的 Transparent Pass 都需声明。

### 4. 相机矩阵

每帧设置：

- `_ViewProjectionMatrix`
- `_PreviousViewProjectionMatrix`
- `_NonJitteredViewProjectionMatrix`
- `_PreviousNonJitteredViewProjectionMatrix`

这些参数应由 `ForwardCameraRenderer` 统一管理，不应由每个后处理各自维护。

### 5. 对象 MotionVector

对静态或动态网格：

```hlsl
float4 currentClip =
    mul(UNITY_MATRIX_VP, mul(UNITY_MATRIX_M, posOS));

float4 previousClip =
    mul(_PreviousViewProjectionMatrix,
        mul(UNITY_PREV_MATRIX_M, posOS));

float2 currentNDC = currentClip.xy / currentClip.w;
float2 previousNDC = previousClip.xy / previousClip.w;

float2 motion = (currentNDC - previousNDC) * float2(0.5, -0.5);
```

注意事项：

- `UNITY_PREV_MATRIX_M` 依赖 `PerObjectData.MotionVectors`。
- 当前项目在 `UnityInput.hlsl` 中自定义了 `unity_prev_MatrixM`，应统一改用 SRP Core 的
  `UNITY_PREV_MATRIX_M` 路径。
- 实例化对象必须使用实例化 Previous Matrix 数组。
- Y 轴符号需与目标平台和 RenderTexture 方向验证。
- 透明物体的普通 Blend 会错误混合 MotionVector；透明 MotionVector 应使用独立 Pass。

### 6. Shader 输出

Lit Shader 从两个输出扩展为：

```hlsl
struct FragmentOutput
{
    float4 color : SV_Target0;
    float3 normal : SV_Target1;
    float2 motion : SV_Target2;
};
```

Unlit、Alpha Clip、透明物体按是否需要参与历史校验分别实现。

### 7. 体积云历史校验

体积云自身是体积效果，通常没有独立对象 MotionVector。建议：

1. 使用当前深度和上一帧 VP 计算 Camera-only Motion。
2. 如果该像素有对象 MotionVector，与 Camera-only Motion 比较。
3. 差异超过阈值时判定历史无效，避免动态遮挡物拖影。
4. 深度变化超过阈值时同样丢弃历史。

### 8. Debug 与验证

增加 MotionVector Debug 输出：

```hlsl
return float4(abs(motion) * 20, 0, 1);
```

测试矩阵：

- 静态相机、动态物体
- 静止物体、相机平移
- 相机旋转
- 相机快速 cut
- 实例化动态对象
- 透明物体前后穿插
- 风场动画
- 分辨率变化
- 多相机和 Scene View

## 推荐实施顺序

1. Phase A：相机上一帧 VP + 体积云历史重投影。
2. 加入相机 cut/reset 和 UV 边界校验。
3. 增加 MotionVector Texture 和 Lit MRT 输出。
4. 将 MotionVector 用于体积云历史有效性检查。
5. 再扩展透明 MotionVector、TAA 或 SSR 使用。

优先完成 Phase A，能解决当前体积云绝大部分相机移动拖影，同时避免一开始就改动所有
几何 Shader 的 MRT 布局。
