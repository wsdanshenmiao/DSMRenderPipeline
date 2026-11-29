# 体积云从 URP 迁移到 DSM SRP 的实施计划

## 1. 目标与范围

### 目标

将 `E:\Unity\Unity Project\VolumeCloud` 中已经实现的体积云迁移到
`E:\Unity\Unity Project\DSMRenderPipeline`，并保持以下核心行为和视觉结果：

- 基于视线方向与包围盒求交的体积光线步进。
- 形状噪声、细节噪声、天气图、蓝噪声。
- 沿主方向光进行二次光线步进。
- 密度、覆盖率、消光、散射、风场等可调参数。
- 关闭分帧、4 帧、16 帧三种更新方式。
- 云层与场景颜色的正确合成和物体遮挡。

### 本次不迁移

- URP Renderer Asset、Universal Global Settings、URP Volume Profile。
- `AbandonVolumeCloud.cs`、`roution.cs`、测试 Shader 和旧版实验代码。
- URP 的 `ScriptableRendererFeature`、`ScriptableRenderPass`、
  `RenderingData`、`RTHandle cameraColorTargetHandle` 绑定方式。
- 源工程中未实际参与当前效果的重复 RendererFeature 配置。

### 工程差异

| 项目 | VolumeCloud | DSMRenderPipeline |
| --- | --- | --- |
| Unity | 2022.3.43f1c1 | 6000.0.38f1 |
| Render Pipeline | URP 14.0.11 | 自研 DSM SRP |
| SRP Core | 14.0.11 | 17.0.3 |
| Render API | ScriptableRenderPass + CommandBuffer.Blit | RenderGraphModule |
| 光照 | URP `Lighting.hlsl` / `GetMainLight()` | DSM 方向光 StructuredBuffer |
| 效果入口 | ScriptableRendererFeature | PostEffectManager / 显式 Pass |
| 参数载体 | URP VolumeComponent | 推荐迁移为 DSM ScriptableObject 设置资产 |

## 2. 当前工程结论

### 目标管线结构

1. `LightingPass` 收集并上传方向光、其他光源和阴影资源。
2. `SetupPass` 创建 HDR 颜色、深度和法线纹理。
3. 不透明几何、Skybox、透明几何依次绘制。
4. `PostEffectManager` 执行 SSR、模糊等屏幕空间效果。
5. `FinalPass` 将相机颜色复制到 BackBuffer。

体积云应插入在透明几何之后、`PostEffectManager.Record()` 之前。这个位置对应源工程的
`RenderPassEvent.BeforeRenderingPostProcessing`，同时能拿到完整颜色和深度纹理。

主要集成点：

- `Assets/DSM RP/Runtime/ForwardCameraRenderer.cs`
- `Assets/DSM RP/Runtime/PostEffect/PostEffectManager.cs`
- `Assets/DSM RP/Runtime/ForwardCameraRendererTextures.cs`
- `Assets/DSM RP/ShaderLibrary/Common.hlsl`
- `Assets/DSM RP/ShaderLibrary/Light.hlsl`

### 源体积云组成

需要迁移的核心文件：

- `Assets/Scripts/VolumeCloudProperties.cs`
- `Assets/Scripts/VolumeCloudRenderPass.cs`
- `Assets/Scripts/VolumeCloudRenderFeature.cs`
- `Assets/Shader/VolumeCloudShader.shader`
- `Assets/Shader/VolumeCloud.hlsl`
- `Assets/Shader/VolumeCloudUtil.hlsl`

需要迁移的内容资源：

- `Assets/Textures/Flight Demo_ShapeNoise.asset`
- `Assets/Textures/Flight Demo_DetailNoise.asset`
- `Assets/Textures/Weather_No3DTex2.png`
- `Assets/Textures/Blue/BlueNoise.png`

源 Profile 中的 3D 纹理大小为 132^3 和 64^3。复制资源时必须连同对应的 `.meta`
文件一起复制，以保留 GUID 和已有引用。

## 3. 推荐架构

### 方案 A：使用 DSM PostEffect 设置资产，推荐

新增 `VolumeCloudSetting : PostEffectSetting`，将源 `VolumeCloudParamer` 的参数直接
序列化到 DSM 的设置资产中，再把该资产加入现有 `PostEffectManager` 列表。

优点：

- 不引入 URP 包依赖。
- 不改动 DSM 的 Volume 和相机数据模型。
- 与现有 SSR、GaussianBlur 设置资产保持一致。
- 可以直接用 `m_Weight` 固定“体积云先于 SSR”的执行顺序。
- 参数和纹理随设置资产保存，构建时不需要额外发现逻辑。

实施时给体积云设置 `m_Weight = -100`，SSR 当前权重为 `0`，因此体积云会先执行。

### 方案 B：继续使用 SRP Core VolumeComponent

如果后续确实需要按相机或局部 Volume 混合参数，可以保留 `VolumeComponent`，但必须：

- 删除 URP 的 `IPostProcessComponent`。
- 在 DSM 渲染相机前调用：

```csharp
VolumeManager.instance.Update(
    camera.transform,
    settings.m_VolumeLayerMask);
```

- 在管线设置中增加 `LayerMask m_VolumeLayerMask`。
- 明确场景 Volume、相机位置和混合逻辑。

该方案集成面更大，不建议作为第一步。第一版迁移采用方案 A。

## 4. 目标目录规划

```text
Assets/
  DSM RP/
    Runtime/
      PostEffect/
        VolumeCloud/
          VolumeCloudSetting.cs
          VolumeCloudPass.cs
    Shaders/
      PostEffect/
        VolumeCloud/
          VolumeCloud.shader
          VolumeCloud.hlsl
          VolumeCloudUtil.hlsl
  VolumeCloud/
    Textures/
      Flight Demo_ShapeNoise.asset
      Flight Demo_DetailNoise.asset
      Weather_No3DTex2.png
      BlueNoise.png
  Settings/
    PostEffect/
      VolumeCloud Setting.asset
```

命名空间统一使用 `DSM`，Shader 名称统一为 `DSM RP/VolumeCloud`。

## 5. 参数迁移基线

源场景 Profile 当前有效值如下，创建 `VolumeCloud Setting.asset` 时先原样保留：

| 参数 | 值 |
| --- | --- |
| Shape Marching Count | 200 |
| Light Marching Count | 50 |
| Large Step Threshold | 6 |
| Density Offset | 1 |
| Sample Shape Scale | 1 |
| Sample Detail Scale | 2 |
| Density Multiplier | 1 |
| Cloud Scatter | 0.7 |
| Wind Speed | 0 |
| Density Threshold | 1 |
| Darkness Threshold | 0 |
| Extinction Coefficient | 0.28 |
| Detail Scale | 1 |
| Blue Noise Scale | 1 |
| Cloud Coverage | 0.729 |
| Cloud Box Center | (0, 1500, 0) |
| Cloud Box Size | (8000, 1500, 8000) |
| Shape Weights | (0.65, 0.25, 0.125) |
| Detail Weights | (0.65, 0.25, 0.125) |
| Wind Direction | (1, 0, 0) |
| Frame Block | 2x2，4 帧 |

源枚举值 `m_FrameBlock: 4` 对应 `_2X2`，即 4 帧更新；`16` 对应 `_4X4`，即 16 帧更新。

## 6. 分阶段实施

### 阶段 0：建立可回退基线

工作项：

- 从当前 `main` 创建 `codex/volumetric-cloud-migration` 分支。
- 确认 `GraphicsSettings.asset` 使用 `DSM Render Pipeline Assets.asset`。
- 打开目标工程并确认当前 Console 无编译错误。
- 在 1920x1080、Game View 和 Scene View 分别截图保存迁移前结果。
- 在 Profiler 中记录当前帧时间、GPU 时间和显存基线。

完成标准：

- 目标工程在不引入体积云时能正常编译和运行。
- 已知的现有错误、警告和性能基线已记录。

### 阶段 1：复制资源并建立设置资产

工作项：

- 只复制四种实际使用的噪声图及 `.meta`。
- 复制三个 HLSL/Shader 文件到新目录后改名和整理，不直接引用源工程路径。
- 新增 `VolumeCloudSetting`，字段名称使用 `m_` 前缀以匹配 DSM 现有风格。
- 将第 5 节的参数和纹理引用录入设置资产。
- 初始 `m_Enable = false`，避免迁移期间影响所有场景。

完成标准：

- Unity 能导入全部资源且无丢失引用。
- 设置资产可创建、编辑和保存。
- 工程中不存在对源工程绝对路径的依赖。

### 阶段 2：Port Shader

URP 到 DSM 的核心替换：

| URP 写法 | DSM 写法 |
| --- | --- |
| `RenderPipeline = UniversalPipeline` | 删除该 SubShader Tag |
| `Lighting.hlsl` | `Common.hlsl` + `Light.hlsl` |
| `GetMainLight()` | `_DirectionalLightDatas[0]` |
| `GetVertexPositionInputs()` | `TransformObjectToHClip()` |
| `GetCameraPositionWS()` | `GetCameraPos()` |
| 手写 NDC 与世界坐标重建 | 复用 `GetWorldPosition(uv)` |
| URP Depth Sampler | 显式绑定 DSM 的 `_CameraDepthTexture` |

光照替换必须读取 DSM 的已上传方向光缓冲。建议保留无方向光时的安全分支：

```hlsl
float3 lightDir = float3(0, 1, 0);
float3 lightColor = 1;

if (_DirectionalLightCount > 0)
{
    lightDir = _DirectionalLightDatas[0].direction.xyz;
    lightColor = _DirectionalLightDatas[0].color.rgb;
}
```

合成方式改为标准的预乘透明叠加：

- 光线步进输出 `cloud.rgb` 和透射率 `cloud.a`。
- 合成 Pass 使用 `Blend One SrcAlpha`，因为 Shader 输出的 Alpha 表示透射率。
- 删除对 `_BackTex` 的自采样。
- 不再在写入相机颜色的同一 Pass 中读取相机颜色，避免 RenderGraph 反馈回路。

同时修正以下边界条件：

- 步进距离不得小于零。
- 包围盒尺寸为零时跳过渲染。
- 方向光方向为零时使用安全方向。
- 蓝噪声偏移不得使起点越出有效步进区间。
- 所有归一化向量在长度过小时提供安全回退。

完成标准：

- Shader 编译器无错误。
- 全工程搜索不到 `Packages/com.unity.render-pipelines.universal`。
- 新文件不需要 `UnityEngine.Rendering.Universal`。
- 在测试场景中能看到受方向光影响的静态体积云。

### 阶段 3：实现 RenderGraph Pass

建议接口：

```csharp
public static void Record(
    RenderGraph renderGraph,
    Camera camera,
    in ForwardCameraRendererTextures cameraTextures,
    VolumeCloudSetting setting);
```

每帧流程：

1. 校验设置是否启用、相机是否允许、必要纹理是否存在。
2. 更新材质参数。
3. 显式设置 `_CameraDepthTexture` 为 `cameraTextures.m_DepthTexture`。
4. 创建或导入云层 HDR 中间纹理。
5. 光线步进 Pass：
   - 读取相机深度。
   - 写入云层颜色和透射率。
   - 使用 `builder.AllowPassCulling(false)`。
6. 合成 Pass：
   - 读取云层中间纹理。
   - 将相机颜色声明为 `ReadWriteTexture()` 以保留原颜色。
   - 使用 `One SrcAlpha` 混合，保留云层未覆盖区域的相机颜色。
   - 设置加载和保存动作，禁止不必要的 Clear。

约束：

- 不使用 `CommandBuffer.Blit` 作为新主路径。
- 不在 Pass 内调用 `RenderTexture.GetTemporary` / `ReleaseTemporary`。
- 不通过字符串纹理名隐式读取 RenderGraph 资源。
- 所有渲染资源都由 `TextureHandle` 的读写声明建立依赖。
- Profiling 标记使用 `VolumeCloud.Raymarch` 和 `VolumeCloud.Composite`。

完成标准：

- Frame Debugger 中可以看到体积云光线步进和合成两个阶段。
- RenderGraph Viewer 中资源依赖正确，无读写冲突。
- 云层能被近处几何遮挡，且与 Skybox、透明物体合成正常。

### 阶段 4：恢复分帧更新

第一版先强制全分辨率，确认正确后再恢复 temporal 模式。

工作项：

- 使用两个持久化 `RTHandle` 作为上一帧和当前帧云层纹理。
- 使用 `renderGraph.ImportTexture()` 将持久纹理接入 RenderGraph。
- 根据相机分辨率重新分配纹理。
- 相机切换、分辨率变化、设置重新启用时清空历史并重置帧计数。
- 保留源工程的关闭分帧、4 帧、16 帧模式。
- 蓝噪声根据稳定的帧序号推进，不使用不确定的随机数。

必须验证：

- 第一帧不读取未初始化内容。
- 4 帧和 16 帧模式最终会稳定。
- Resize 后没有黑块、拉伸和旧分辨率残影。
- Game View 和 Scene View 不会互相污染历史纹理。

完成标准：

- 三种帧模式都能切换。
- 切换过程无 RenderGraph 错误、显存泄漏和明显残影。
- 16 帧模式相对全分辨率模式有可测量的 GPU 性能收益。

### 阶段 5：接入 DSM 管线

推荐接入顺序：

- 创建 `VolumeCloudSetting` 资产，`m_Weight = -100`，初始 `m_Enable = false`。
- 将其加入 `DSM Render Pipeline Assets.asset` 的 `m_PostEffectSettings`。
- 在专用测试场景启用，不要直接在正式场景默认开启。
- Game Camera 渲染；Scene View 默认只在 `m_EnableInEdit = true` 时渲染。
- 先验证 SSR 开启和关闭两种组合。

如果后续发现多个相机需要独立 temporal 状态，应把运行时材质和 RTHandle 状态移动
到 `ForwardCameraRenderer` 或按相机 ID 管理的 `VolumeCloudContext`，而不是保存在
共享设置资产中。

完成标准：

- 正式场景不启用时没有额外 Pass 和资源分配。
- 启用后效果位于透明几何之后、其他后处理之前。
- 禁用后画面立即恢复且没有残留纹理。

### 阶段 6：验证与性能收口

功能验证：

- 相机位于云外、进入包围盒内部、完全离开包围盒。
- 云被不透明物体遮挡。
- 透明物体在云前和云后。
- 方向光旋转、颜色变化、强度变化。
- Scene View、Game View、多相机和分辨率变化。
- 关闭分帧、4 帧、16 帧切换。
- Editor 下重复进入 Play Mode。

性能验证：

- 记录全分辨率、4 帧、16 帧的 GPU 时间。
- 检查 132^3 形状噪声的运行时内存。
- 检查是否存在额外全屏纹理分配和未释放 RTHandle。
- 检查 SRP Batcher 和 Forward+ 光照路径未受影响。
- 至少执行一次 Standalone Windows 构建，确认 Shader 变体进入包体。

质量验证：

- 对照源工程同视角、同光向、同参数截图。
- 对比云体轮廓、明暗、噪声尺度和远景稳定性。
- 若结果不一致，优先检查 UV 上下翻转、世界坐标重建、光照方向和颜色空间。

## 7. 风险与处理

| 风险 | 影响 | 处理 |
| --- | --- | --- |
| URP 14 与 SRP Core 17 API 不同 | Shader 或 RenderGraph 编译失败 | 只使用目标工程已有 API，逐 Pass 编译 |
| 直接复用 `GetMainLight()` | Shader 找不到 URP 全局变量 | 改用 DSM 方向光缓冲 |
| 在写入相机颜色时采样同一纹理 | 未定义行为或反馈错误 | 改为独立云层纹理 + 预乘混合 |
| 持久 RT 生命周期错误 | 残影、泄漏或设备丢失后失效 | 统一管理、分辨率变化时重建、管线销毁时释放 |
| 多相机共享 temporal 状态 | 画面串帧 | 初始限制为主相机，后续按相机隔离 |
| 透明物体通常不写深度 | 云层无法被前景透明物正确遮挡 | 与源工程保持一致并记录限制，必要时单独增加透明深度方案 |
| 3D 噪声内存较大 | 显存和加载时间增加 | 只复制实际使用资源，构建时检查内存 |
| Scene View 意外启用 | 编辑体验和性能受影响 | 默认要求 `m_EnableInEdit` |

## 8. 验收标准

- Unity 6000.0.38f1 下脚本和 Shader 无编译错误。
- 新代码不引用 URP 命名空间或 URP Shader Library。
- 体积云在透明几何之后、PostEffectManager 之前执行。
- 深度遮挡、方向光、天气图、四张噪声贴图均生效。
- 关闭分帧、4 帧、16 帧模式可切换且无未初始化内容。
- 分辨率变化、相机切换、Play Mode 重进后无残影和泄漏。
- 关闭设置后没有额外 GPU Pass 和持续资源分配。
- Standalone Windows 构建可正常运行。
- 性能数据有前后对比，默认参数不会造成不可接受的帧时间。

## 9. 建议提交拆分

1. `docs: add volume cloud migration plan`
2. `feat: import volume cloud resources and settings`
3. `feat: port volume cloud shader to DSM SRP`
4. `feat: add volume cloud render graph passes`
5. `feat: restore temporal volume cloud updates`
6. `test: add volume cloud scene and validation notes`

## 10. 第一轮实施批次

第一轮只完成可验证的最小闭环：

- 复制四种噪声资源。
- 创建 `VolumeCloudSetting`、Shader、HLSL 和设置资产。
- 关闭分帧更新，先实现全分辨率 RenderGraph 两 Pass 路径。
- 在专用测试场景启用。
- 通过编译、Frame Debugger 和截图完成基础正确性验收。

第二轮再恢复 4 帧、16 帧 temporal 路径和多相机资源隔离，避免把基础渲染错误与
历史帧错误混在一起排查。

## 11. 实施结果

实施日期：2026-11-25

已完成：

- 复制并保留四个噪声资源的 GUID。
- 新增 `VolumeCloudSetting`，参数默认值与源 Profile 一致。
- 新增 `VolumeCloudPass`，使用 RenderGraph 两 Pass 路径。
- 新增 DSM Shader，移除全部 URP 命名空间和 Shader Library 依赖。
- 将方向光输入结构抽取到 `LightInput.hlsl`，供 DSM 光照和体积云共用。
- 体积云主光改为从 `CullingResults.visibleLights` 直接传递方向和颜色，避免依赖后处理阶段的全局光照缓冲绑定。
- 在 DSM 输入中补充 `_Time`，恢复风场动画。
- 以 `m_Weight = -100` 将体积云设置加入后处理列表。
- 支持关闭分帧、4 帧和 16 帧三种模式。
- 为不同相机维护独立历史纹理和帧计数。
- 在分辨率、相机中断、帧模式变化时重置历史纹理。
- 新增批处理验证入口，强制渲染控制组和体积云输出。
- 验证了关闭效果后释放资源、重新启用后恢复渲染的路径。
- 体积云改为由测试场景控制器在 Play Mode 中临时启用，不再污染 SSR 等其他场景。
- SSR 与体积云后处理均改为场景级启用；SSR 只在其测试场景进入 Play Mode 时开启。

验证结果：

| 模式 | 变化像素 | 变化比例 | 最大线性色差 |
| --- | ---: | ---: | ---: |
| 关闭分帧 | 15073 | 0.2617 | 0.06275 |
| 4 帧 | 15180 | 0.2635 | 0.06667 |
| 16 帧 | 15180 | 0.2635 | 0.06667 |

验证命令：

```powershell
& 'E:\Unity\Editor\6000.0.38f1\Editor\Unity.exe' `
  -batchmode `
  -force-d3d11 `
  -projectPath 'E:\Unity\Unity Project\DSMRenderPipeline' `
  -executeMethod DSM.Editor.VolumeCloudMigrationVerifier.RunBatch `
  -logFile 'E:\Unity\Unity Project\DSMRenderPipeline\Logs\VolumeCloudRuntimeValidation.log'
```

验证截图：

- `Logs/VolumeCloudValidation_Off.png`
- `Logs/VolumeCloudValidation_4Frames.png`
- `Logs/VolumeCloudValidation_16Frames.png`

### 使用方式

1. 打开 `Assets/Settings/PostEffect/VolumeCloud Setting.asset`。
2. 启用 `m_Enable`。
3. 场景中保留一个方向光。
4. 调整 `m_CloudBoxCenter` 和 `m_CloudBoxSize`，使相机视野与云层包围盒相交。
5. 需要 Scene View 预览时启用 `m_EnableInEdit`。
6. 根据性能预算选择关闭分帧、4 帧或 16 帧。

体积云通过 `m_Enable` 控制。默认保持关闭，只有 `VolumeCloudTest` 场景中的
`VolumeCloudTestSceneController` 会在进入 Play Mode 后临时启用，退出 Play Mode
后自动恢复关闭，避免影响 `SSR` 等其他场景。

测试场景位于 `Assets/Scenes/VolumeCloudTest.unity`，包含高空相机、方向光、地面和三个
距离参照块。该场景对应的材质为：

- `Assets/Materials/VolumeCloudTestGround.mat`
- `Assets/Materials/VolumeCloudTestProp.mat`

测试场景的相机使用纯色背景。体积云只在测试场景进入 Play Mode 后启用，Scene View
默认不执行体积云 Pass，以避免编辑器内重复计算和污染其他场景。测试使用 4 帧模式，
形状步进为 `200`、光照步进为 `50`，云层包围盒中心为 `(0, 1500, 0)`，尺寸为
`(8000, 1500, 8000)`。

### 当前限制

- 当前 DSM 管线没有统一 Tonemapping，云的最终亮度仍取决于场景颜色和后续后处理。
- 透明物体若不写深度，无法在深度测试中遮挡体积云。
- Temporal 历史当前按相机隔离，但同一相机分辨率变化会重新分配两张全屏 HDR 纹理。
- 当前为单 Pass 非 XR 实现，VR 单眼纹理和 XR 相机还需要单独适配。
