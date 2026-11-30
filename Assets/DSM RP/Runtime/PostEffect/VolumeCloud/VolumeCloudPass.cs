using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace DSM
{
    // 负责体积云的RenderGraph Pass 材质绑定和每个相机的历史状态
    internal sealed class VolumeCloudPass : IDisposable
    {
        // 保存每个相机的时间历史有效性和分帧进度
        private sealed class CameraState
        {
            public RTHandle[] History;
            public int Width;
            public int Height;
            public int FrameIndex;
            public int LastRecordedFrame = -2;
            public VolumeCloudSetting.FrameBlock FrameBlock;
            public bool ResetHistory;
            public Matrix4x4 PreviousViewMatrix;
            public Matrix4x4 PreviousProjectionMatrix;
            public Vector3 PreviousLightDirection;
            public Color PreviousLightColor;
            public Vector3 PreviousCameraPosition;
            public Quaternion PreviousCameraRotation;
            public bool HasCameraMotion;
            public int SettingsHash;
            public int LastFrameBlockChangeFrame = -10;

            public void Prepare(
                int width,
                int height,
                VolumeCloudSetting.FrameBlock frameBlock,
                int currentFrame,
                int settingsHash,
                Matrix4x4 projectionMatrix,
                Vector3 lightDirection,
                Color lightColor)
            {
                bool projectionChanged = !Approximately(
                    PreviousProjectionMatrix,
                    projectionMatrix);
                bool lightChanged =
                    Vector3.Distance(PreviousLightDirection, lightDirection) >
                        1e-4f ||
                    Mathf.Max(
                        Mathf.Abs(PreviousLightColor.r - lightColor.r),
                        Mathf.Max(
                            Mathf.Abs(PreviousLightColor.g - lightColor.g),
                            Mathf.Max(
                                Mathf.Abs(PreviousLightColor.b - lightColor.b),
                                Mathf.Abs(PreviousLightColor.a - lightColor.a)))) >
                        1e-4f;

                // 只有上一帧的分辨率 设置 投影和光照都匹配时历史才可复用
                // 跳帧也会破坏上一帧视图矩阵的约定
                if (width != Width ||
                    height != Height ||
                    frameBlock != FrameBlock ||
                    currentFrame > LastRecordedFrame + 1 ||
                    settingsHash != SettingsHash ||
                    projectionChanged ||
                    lightChanged)
                {
                    ResetHistory = true;
                    FrameIndex = 0;
                    PreviousViewMatrix = Matrix4x4.identity;
                }

                Width = width;
                Height = height;
                FrameBlock = frameBlock;
                LastRecordedFrame = currentFrame;
                SettingsHash = settingsHash;
                PreviousProjectionMatrix = projectionMatrix;
                PreviousLightDirection = lightDirection;
                PreviousLightColor = lightColor;
            }

            private static bool Approximately(
                Matrix4x4 a,
                Matrix4x4 b)
            {
                for (int i = 0; i < 16; i++)
                {
                    if (Mathf.Abs(a[i] - b[i]) > 1e-5f)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        // 保存体积云步进Pass使用的资源和常量
        private sealed class RaymarchPassData
        {
            public VolumeCloudPass Owner;
            public VolumeCloudSetting Setting;
            public Camera Camera;
            public TextureHandle CloudTexture;
            public TextureHandle PreviousCloudTexture;
            public TextureHandle DepthTexture;
            public TextureHandle ConservativeDepthTexture;
            public Vector3 LightDirection;
            public Color LightColor;
            public Matrix4x4 PreviousViewMatrix;
            public bool HistoryValid;
            public int FrameIndex;
            public VolumeCloudSetting.FrameBlock FrameBlock;
        }

        // 保存保守深度Mask Pass使用的资源
        private sealed class DepthCullPassData
        {
            public VolumeCloudPass Owner;
            public TextureHandle DepthTexture;
            public TextureHandle OutputTexture;
            public int SourceWidth;
            public int SourceHeight;
        }

        // 保存预乘云辐射和透射率合成使用的资源
        private sealed class CompositePassData
        {
            public VolumeCloudPass Owner;
            public TextureHandle CloudTexture;
            public TextureHandle TargetTexture;
        }

        private static readonly ProfilingSampler
            sm_RaymarchSampler = new("VolumeCloud.Raymarch"),
            sm_CompositeSampler = new("VolumeCloud.Composite"),
            sm_DepthCullSampler = new("VolumeCloud.DepthCull");

        private static readonly int
            m_CloudTextureId = Shader.PropertyToID("_CloudTexture"),
            m_CloudBackTextureId = Shader.PropertyToID("_CloudBackTex"),
            m_CameraDepthTextureId = Shader.PropertyToID("_CameraDepthTexture"),
            m_ConservativeDepthTextureId =
                Shader.PropertyToID("_ConservativeDepthTexture"),
            m_WeatherNoiseTextureId = Shader.PropertyToID("_WeatherNoiceTex"),
            m_BlueNoiseTextureId = Shader.PropertyToID("_BlueNoiceTex"),
            m_ShapeNoiseTextureId = Shader.PropertyToID("_ShapeNoiceTex"),
            m_DetailNoiseTextureId = Shader.PropertyToID("_DetailNoiceTex"),
            m_CloudProfileLutTextureId =
                Shader.PropertyToID("_CloudProfileLut"),
            m_CurlNoiseTextureId = Shader.PropertyToID("_CurlNoiseTex"),
            m_CloudShellCenterId = Shader.PropertyToID("_CloudShellCenter"),
            m_CloudShellInnerRadiusId =
                Shader.PropertyToID("_CloudShellInnerRadius"),
            m_CloudShellOuterRadiusId =
                Shader.PropertyToID("_CloudShellOuterRadius"),
            m_CloudShellMinHeightId =
                Shader.PropertyToID("_CloudShellMinHeight"),
            m_CloudShellMaxHeightId =
                Shader.PropertyToID("_CloudShellMaxHeight"),
            m_CloudWeatherTileSizeId =
                Shader.PropertyToID("_CloudWeatherTileSize"),
            m_CurlNoiseScaleId = Shader.PropertyToID("_CurlNoiseScale"),
            m_CurlNoiseStrengthId =
                Shader.PropertyToID("_CurlNoiseStrength"),
            m_CurlNoiseSpeedId = Shader.PropertyToID("_CurlNoiseSpeed"),
            m_ShapeWeightsId = Shader.PropertyToID("_ShapeWeights"),
            m_DetailWeightsId = Shader.PropertyToID("_DetailWeights"),
            m_SampleShapeOffsetId = Shader.PropertyToID("_SampleShapeOffset"),
            m_SampleShapeScaleId = Shader.PropertyToID("_SampleShapeScale"),
            m_SampleDetailOffsetId = Shader.PropertyToID("_SampleDetailOffset"),
            m_SampleDetailScaleId = Shader.PropertyToID("_SampleDetailScale"),
            m_ShapeMarchingCountId = Shader.PropertyToID("_ShapeMarchingCount"),
            m_LightMarchingCountId = Shader.PropertyToID("_LightMarchingCount"),
            m_LargeStepThresholdId = Shader.PropertyToID("_LargeStepThreshold"),
            m_ExtinctionCoefficientId = Shader.PropertyToID("_ExtinctionCoefficient"),
            m_CloudScatterId = Shader.PropertyToID("_CloudScatter"),
            m_BlueNoiseScaleId = Shader.PropertyToID("_BlueNoiceScale"),
            m_WindDirectionId = Shader.PropertyToID("_WindDirection"),
            m_WindSpeedId = Shader.PropertyToID("_WindSpeed"),
            m_WindHeightShearId = Shader.PropertyToID("_WindHeightShear"),
            m_DensityMultiplierId = Shader.PropertyToID("_DensityMultiplier"),
            m_CloudCoverageId = Shader.PropertyToID("_CloudCoverage"),
            m_AmbientTopColorId = Shader.PropertyToID("_CloudAmbientTopColor"),
            m_AmbientBottomColorId =
                Shader.PropertyToID("_CloudAmbientBottomColor"),
            m_MultipleScatteringStrengthId =
                Shader.PropertyToID("_MultipleScatteringStrength"),
            m_MultipleScatteringExtinctionId =
                Shader.PropertyToID("_MultipleScatteringExtinction"),
            m_LightTransmittanceCutoffId =
                Shader.PropertyToID("_LightTransmittanceCutoff"),
            m_NearStepSizeId = Shader.PropertyToID("_NearStepSize"),
            m_FarStepSizeId = Shader.PropertyToID("_FarStepSize"),
            m_StepDistanceScaleId = Shader.PropertyToID("_StepDistanceScale"),
            m_MaxViewMarchDistanceId =
                Shader.PropertyToID("_MaxViewMarchDistance"),
            m_ViewTransmittanceCutoffId =
                Shader.PropertyToID("_ViewTransmittanceCutoff"),
            m_DepthCullBiasId = Shader.PropertyToID("_DepthCullBias"),
            m_MainLightDirectionId = Shader.PropertyToID("_VolumeCloudMainLightDirection"),
            m_MainLightColorId = Shader.PropertyToID("_VolumeCloudMainLightColor"),
            m_TextureWidthId = Shader.PropertyToID("_TextureWidth"),
            m_TextureHeightId = Shader.PropertyToID("_TextureHeight"),
            m_CurrentFrameCountId = Shader.PropertyToID("_CurrFrameCount"),
            m_PreviousViewMatrixId = Shader.PropertyToID("_PreviousViewMatrix"),
            m_HistoryValidId = Shader.PropertyToID("_HistoryValid"),
            m_TemporalBlendId = Shader.PropertyToID("_TemporalBlend"),
            m_DepthCullSourceSizeId =
                Shader.PropertyToID("_DepthCullSourceSize"),
            m_DepthTileSizeId = Shader.PropertyToID("_DepthTileSize");

        private readonly Material m_Material;
        private readonly Dictionary<int, CameraState> m_CameraStates = new();
        private readonly Texture2D m_DefaultCloudProfileLut;
        private readonly Texture2D m_DefaultCurlNoiseTex;
        private bool m_Disposed;

        public VolumeCloudPass(Shader shader)
        {
            m_Material = CoreUtils.CreateEngineMaterial(shader);
            m_DefaultCloudProfileLut = CreateDefaultCloudProfileLut();
            m_DefaultCurlNoiseTex = CreateDefaultCurlNoiseTexture();
        }

        public void Record(
            RenderGraph renderGraph,
            CullingResults cullingResults,
            Camera camera,
            in ForwardCameraRendererTextures cameraTextures,
            TextureHandle target,
            VolumeCloudSetting setting)
        {
            if (m_Disposed || m_Material == null)
            {
                return;
            }

            // Game和Scene相机可能在同一帧渲染
            // 因此历史和分帧进度必须按相机分别保存
            int cameraId = camera.GetInstanceID();
            if (!m_CameraStates.TryGetValue(cameraId, out CameraState state))
            {
                state = new CameraState();
                m_CameraStates.Add(cameraId, state);
            }

            int width = camera.pixelWidth;
            int height = camera.pixelHeight;
            GetMainDirectionalLight(
                cullingResults,
                out Vector3 lightDirection,
                out Color lightColor);
            VolumeCloudSetting.FrameBlock frameBlock =
                ResolveFrameBlock(setting, state, camera);
            state.Prepare(
                width,
                height,
                frameBlock,
                Time.frameCount,
                setting.ComputeSettingsHash(),
                camera.projectionMatrix,
                lightDirection,
                lightColor);
            bool historyValid =
                !state.ResetHistory &&
                frameBlock != VolumeCloudSetting.FrameBlock.Off;
            Matrix4x4 previousViewMatrix = state.PreviousViewMatrix;

            TextureHandle cloudTexture;
            TextureHandle previousCloudTexture = default;
            int frameIndex = state.FrameIndex;

            // 构建低分辨率最远深度Mask
            // 可以剔除整块都位于场景几何之后的云射线
            TextureHandle conservativeDepthTexture = RecordDepthCull(
                renderGraph,
                cameraTextures.m_DepthTexture,
                width,
                height);

            if (frameBlock == VolumeCloudSetting.FrameBlock.Off)
            {
                // Off模式每帧执行完整步进
                // 不保留时间历史资源
                ReleaseHistory(state);
                cloudTexture = renderGraph.CreateTexture(new TextureDesc(width, height)
                {
                    name = "VolumeCloudTexture",
                    colorFormat = SystemInfo.GetGraphicsFormat(DefaultFormat.HDR)
                });
                frameIndex = 0;
            }
            else
            {
                EnsureHistory(state, width, height, cameraId);

                // 双缓冲云结果
                // 读取上一帧的同时把当前帧写入另一个句柄
                int previousIndex = state.FrameIndex % 2;
                int currentIndex = (state.FrameIndex + 1) % 2;

                previousCloudTexture = renderGraph.ImportTexture(
                    state.History[previousIndex],
                    new ImportResourceParams
                    {
                        clearOnFirstUse = state.ResetHistory,
                        clearColor = new Color(0f, 0f, 0f, 1f),
                        discardOnLastUse = false
                    });

                cloudTexture = renderGraph.ImportTexture(
                    state.History[currentIndex],
                    new ImportResourceParams
                    {
                        clearOnFirstUse = false,
                        discardOnLastUse = false
                    });
            }

            // 先生成云辐射
            // 再按预乘RGB和Alpha透射率进行合成
            RecordRaymarch(
                renderGraph,
                camera,
                setting,
                cloudTexture,
                previousCloudTexture,
                cameraTextures.m_DepthTexture,
                conservativeDepthTexture,
                lightDirection,
                lightColor,
                previousViewMatrix,
                historyValid,
                frameIndex,
                frameBlock);

            RecordComposite(renderGraph, cloudTexture, target);

            if (frameBlock != VolumeCloudSetting.FrameBlock.Off)
            {
                state.FrameIndex++;
            }

            state.PreviousViewMatrix = camera.worldToCameraMatrix;
            state.PreviousCameraPosition = camera.transform.position;
            state.PreviousCameraRotation = camera.transform.rotation;
            state.HasCameraMotion = true;
            state.ResetHistory = false;
        }

        private VolumeCloudSetting.FrameBlock ResolveFrameBlock(
            VolumeCloudSetting setting,
            CameraState state,
            Camera camera)
        {
            if (!setting.m_AdaptiveFrameBlock ||
                setting.m_FrameBlock == VolumeCloudSetting.FrameBlock.Off ||
                !state.HasCameraMotion)
            {
                return setting.m_FrameBlock;
            }

            float angle = Quaternion.Angle(
                state.PreviousCameraRotation,
                camera.transform.rotation);
            float translation = Vector3.Distance(
                state.PreviousCameraPosition,
                camera.transform.position);
            VolumeCloudSetting.FrameBlock target = setting.m_FrameBlock;

            // 大幅运动会降低重投影历史可靠性
            // 先降低像素块尺寸或切到完整步进 避免拖影比额外GPU开销更明显
            if (angle > setting.m_TwoByTwoAngleThreshold ||
                translation > setting.m_TwoByTwoTranslationThreshold)
            {
                target = VolumeCloudSetting.FrameBlock.Off;
            }
            else if (setting.m_FrameBlock ==
                         VolumeCloudSetting.FrameBlock.FourByFour &&
                     (angle > setting.m_FourByFourAngleThreshold ||
                      translation >
                          setting.m_FourByFourTranslationThreshold))
            {
                target = VolumeCloudSetting.FrameBlock.TwoByTwo;
            }

            // 避免在阈值附近反复切换质量等级
            if (target != state.FrameBlock &&
                Time.frameCount - state.LastFrameBlockChangeFrame < 2)
            {
                return state.FrameBlock;
            }

            if (target != state.FrameBlock)
            {
                state.LastFrameBlockChangeFrame = Time.frameCount;
            }

            return target;
        }

        private TextureHandle RecordDepthCull(
            RenderGraph renderGraph,
            TextureHandle depthTexture,
            int sourceWidth,
            int sourceHeight)
        {
            // 每个输出像素概括一个8x8屏幕瓦片
            int width = Mathf.Max(1, (sourceWidth + 7) / 8);
            int height = Mathf.Max(1, (sourceHeight + 7) / 8);
            TextureHandle outputTexture = renderGraph.CreateTexture(
                new TextureDesc(width, height)
                {
                    name = "VolumeCloudConservativeDepth",
                    colorFormat = GraphicsFormat.R32_SFloat
                });

            using RenderGraphBuilder builder = renderGraph.AddRenderPass(
                sm_DepthCullSampler.name,
                out DepthCullPassData passData,
                sm_DepthCullSampler);

            passData.Owner = this;
            passData.DepthTexture = builder.ReadTexture(depthTexture);
            passData.OutputTexture = builder.WriteTexture(outputTexture);
            passData.SourceWidth = sourceWidth;
            passData.SourceHeight = sourceHeight;

            builder.AllowPassCulling(false);
            builder.SetRenderFunc<DepthCullPassData>(
                static (pass, context) => pass.Owner.RenderDepthCull(pass, context));

            return outputTexture;
        }

        private void RenderDepthCull(
            DepthCullPassData passData,
            RenderGraphContext context)
        {
            CommandBuffer cmd = context.cmd;
            m_Material.SetTexture(m_CameraDepthTextureId, passData.DepthTexture);
            m_Material.SetVector(
                m_DepthCullSourceSizeId,
                new Vector4(
                    passData.SourceWidth,
                    passData.SourceHeight,
                    1f / passData.SourceWidth,
                    1f / passData.SourceHeight));
            m_Material.SetFloat(m_DepthTileSizeId, 8);

            cmd.SetRenderTarget(
                passData.OutputTexture,
                RenderBufferLoadAction.DontCare,
                RenderBufferStoreAction.Store);
            cmd.DrawProcedural(
                Matrix4x4.identity,
                m_Material,
                1,
                MeshTopology.Triangles,
                3);

            context.renderContext.ExecuteCommandBuffer(cmd);
            cmd.Clear();
        }

        private void RecordRaymarch(
            RenderGraph renderGraph,
            Camera camera,
            VolumeCloudSetting setting,
            TextureHandle cloudTexture,
            TextureHandle previousCloudTexture,
            TextureHandle depthTexture,
            TextureHandle conservativeDepthTexture,
            Vector3 lightDirection,
            Color lightColor,
            Matrix4x4 previousViewMatrix,
            bool historyValid,
            int frameIndex,
            VolumeCloudSetting.FrameBlock frameBlock)
        {
            using RenderGraphBuilder builder = renderGraph.AddRenderPass(
                sm_RaymarchSampler.name,
                out RaymarchPassData passData,
                sm_RaymarchSampler);

            passData.Owner = this;
            passData.Setting = setting;
            passData.Camera = camera;
            passData.CloudTexture = builder.WriteTexture(cloudTexture);
            passData.DepthTexture = builder.ReadTexture(depthTexture);
            passData.ConservativeDepthTexture =
                builder.ReadTexture(conservativeDepthTexture);
            passData.LightDirection = lightDirection;
            passData.LightColor = lightColor;
            passData.PreviousViewMatrix = previousViewMatrix;
            passData.HistoryValid = historyValid;
            passData.FrameIndex = frameIndex;
            passData.FrameBlock = frameBlock;

            if (previousCloudTexture.IsValid())
            {
                passData.PreviousCloudTexture =
                    builder.ReadTexture(previousCloudTexture);
            }

            builder.AllowPassCulling(false);
            builder.SetRenderFunc<RaymarchPassData>(
                static (pass, context) => pass.Owner.RenderRaymarch(pass, context));
        }

        private void RenderRaymarch(
            RaymarchPassData passData,
            RenderGraphContext context)
        {
            VolumeCloudSetting setting = passData.Setting;
            CommandBuffer cmd = context.cmd;

            SetFrameBlockKeyword(passData.FrameBlock);

            // 跟随相机只移动求交球壳
            // 噪声和天气仍位于世界空间 因此云场保持固定
            Vector3 shellCenter = setting.m_CloudShellCenter;
            if (setting.m_CloudShellFollowCameraXZ)
            {
                Vector3 cameraPosition = passData.Camera.transform.position;
                shellCenter.x = cameraPosition.x;
                shellCenter.z = cameraPosition.z;
            }

            m_Material.SetTexture(
                m_CameraDepthTextureId,
                passData.DepthTexture);
            m_Material.SetTexture(
                m_ConservativeDepthTextureId,
                passData.ConservativeDepthTexture);
            m_Material.SetTexture(
                m_CloudBackTextureId,
                passData.PreviousCloudTexture.IsValid()
                    ? passData.PreviousCloudTexture
                    : Texture2D.blackTexture);
            m_Material.SetTexture(m_ShapeNoiseTextureId, setting.m_ShapeNoiceTex);
            m_Material.SetTexture(m_DetailNoiseTextureId, setting.m_DetailNoiceTex);
            m_Material.SetTexture(m_WeatherNoiseTextureId, setting.m_WeatherNoiceTex);
            m_Material.SetTexture(m_BlueNoiseTextureId, setting.m_BlueNoiceTex);
            // Profile和Curl资产是可选输入
            // 未配置时使用运行时生成的Fallback
            m_Material.SetTexture(
                m_CloudProfileLutTextureId,
                setting.m_CloudProfileLut != null
                    ? setting.m_CloudProfileLut
                    : m_DefaultCloudProfileLut);
            m_Material.SetTexture(
                m_CurlNoiseTextureId,
                setting.m_CurlNoiseTex != null
                    ? setting.m_CurlNoiseTex
                    : m_DefaultCurlNoiseTex);

            m_Material.SetVector(m_CloudShellCenterId, shellCenter);
            m_Material.SetFloat(
                m_CloudShellInnerRadiusId,
                Mathf.Max(0, setting.m_CloudShellInnerRadius));
            m_Material.SetFloat(
                m_CloudShellOuterRadiusId,
                setting.m_CloudShellOuterRadius);
            m_Material.SetFloat(
                m_CloudShellMinHeightId,
                setting.m_CloudShellMinHeight);
            m_Material.SetFloat(
                m_CloudShellMaxHeightId,
                setting.m_CloudShellMaxHeight);
            m_Material.SetFloat(
                m_CloudWeatherTileSizeId,
                Mathf.Max(1, setting.m_CloudWeatherTileSize));
            m_Material.SetVector(m_ShapeWeightsId, setting.m_ShapeWeights);
            m_Material.SetVector(m_DetailWeightsId, setting.m_DetailWeights);
            m_Material.SetVector(m_SampleShapeOffsetId, setting.m_SampleShapeOffset);
            m_Material.SetVector(m_SampleDetailOffsetId, setting.m_SampleDetailOffset);
            m_Material.SetVector(
                m_WindDirectionId,
                setting.m_WindDirection.sqrMagnitude > 1e-8f
                    ? setting.m_WindDirection.normalized
                    : Vector3.zero);

            m_Material.SetFloat(m_SampleShapeScaleId, setting.m_SampleShapeScale);
            m_Material.SetFloat(m_SampleDetailScaleId, setting.m_SampleDetailScale);
            m_Material.SetFloat(m_ExtinctionCoefficientId, setting.m_ExtinctionCoefficient);
            m_Material.SetFloat(m_DensityMultiplierId, setting.m_DensityMultiplier);
            m_Material.SetFloat(m_CloudScatterId, setting.m_CloudScatter);
            m_Material.SetFloat(m_BlueNoiseScaleId, setting.m_BlueNoiceScale);
            m_Material.SetFloat(m_WindSpeedId, setting.m_WindSpeed);
            m_Material.SetFloat(m_WindHeightShearId, setting.m_WindHeightShear);
            m_Material.SetFloat(m_CloudCoverageId, setting.m_CloudCoverage);
            m_Material.SetFloat(m_CurlNoiseScaleId, setting.m_CurlNoiseScale);
            m_Material.SetFloat(m_CurlNoiseStrengthId, setting.m_CurlNoiseStrength);
            m_Material.SetVector(m_CurlNoiseSpeedId, setting.m_CurlNoiseSpeed);
            m_Material.SetVector(m_AmbientTopColorId, setting.m_AmbientTopColor);
            m_Material.SetVector(
                m_AmbientBottomColorId,
                setting.m_AmbientBottomColor);
            m_Material.SetFloat(
                m_MultipleScatteringStrengthId,
                setting.m_MultipleScatteringStrength);
            m_Material.SetFloat(
                m_MultipleScatteringExtinctionId,
                setting.m_MultipleScatteringExtinction);
            m_Material.SetFloat(
                m_LightTransmittanceCutoffId,
                setting.m_LightTransmittanceCutoff);
            m_Material.SetFloat(m_NearStepSizeId, setting.m_NearStepSize);
            m_Material.SetFloat(m_FarStepSizeId, setting.m_FarStepSize);
            m_Material.SetFloat(
                m_StepDistanceScaleId,
                Mathf.Max(1, setting.m_StepDistanceScale));
            m_Material.SetFloat(
                m_MaxViewMarchDistanceId,
                setting.m_MaxViewMarchDistance);
            m_Material.SetFloat(
                m_ViewTransmittanceCutoffId,
                setting.m_ViewTransmittanceCutoff);
            m_Material.SetFloat(m_DepthCullBiasId, setting.m_DepthCullBias);
            m_Material.SetVector(
                m_MainLightDirectionId,
                passData.LightDirection);
            m_Material.SetVector(
                m_MainLightColorId,
                passData.LightColor);

            m_Material.SetInt(m_ShapeMarchingCountId, setting.m_ShapeMarchingCount);
            m_Material.SetInt(m_LightMarchingCountId, setting.m_LightMarchingCount);
            m_Material.SetInt(m_LargeStepThresholdId, setting.m_LargeStepThreshold);
            m_Material.SetInt(m_TextureWidthId, passData.Camera.pixelWidth);
            m_Material.SetInt(m_TextureHeightId, passData.Camera.pixelHeight);
            m_Material.SetInt(m_CurrentFrameCountId, passData.FrameIndex);
            m_Material.SetMatrix(
                m_PreviousViewMatrixId,
                passData.PreviousViewMatrix);
            m_Material.SetFloat(
                m_HistoryValidId,
                passData.HistoryValid ? 1f : 0f);
            m_Material.SetFloat(
                m_TemporalBlendId,
                Mathf.Clamp(setting.m_TemporalBlend, 0.01f, 1f));

            cmd.SetRenderTarget(
                passData.CloudTexture,
                RenderBufferLoadAction.DontCare,
                RenderBufferStoreAction.Store);
            cmd.DrawProcedural(
                Matrix4x4.identity,
                m_Material,
                0,
                MeshTopology.Triangles,
                3);

            context.renderContext.ExecuteCommandBuffer(cmd);
            cmd.Clear();
        }

        private void RecordComposite(
            RenderGraph renderGraph,
            TextureHandle cloudTexture,
            TextureHandle target)
        {
            using RenderGraphBuilder builder = renderGraph.AddRenderPass(
                sm_CompositeSampler.name,
                out CompositePassData passData,
                sm_CompositeSampler);

            passData.Owner = this;
            passData.CloudTexture = builder.ReadTexture(cloudTexture);
            passData.TargetTexture = builder.ReadWriteTexture(target);

            builder.AllowPassCulling(false);
            builder.SetRenderFunc<CompositePassData>(
                static (pass, context) => pass.Owner.RenderComposite(pass, context));
        }

        private void RenderComposite(
            CompositePassData passData,
            RenderGraphContext context)
        {
            CommandBuffer cmd = context.cmd;
            m_Material.SetTexture(m_CloudTextureId, passData.CloudTexture);

            cmd.SetRenderTarget(
                passData.TargetTexture,
                RenderBufferLoadAction.Load,
                RenderBufferStoreAction.Store);
            cmd.DrawProcedural(
                Matrix4x4.identity,
                m_Material,
                2,
                MeshTopology.Triangles,
                3);

            context.renderContext.ExecuteCommandBuffer(cmd);
            cmd.Clear();
        }

        private void SetFrameBlockKeyword(VolumeCloudSetting.FrameBlock frameBlock)
        {
            // Shader关键字只用于选择交错像素块尺寸
            // Off模式仍对每个像素执行同一条步进Shader
            m_Material.DisableKeyword("_FrameBlockOFF");
            m_Material.DisableKeyword("_FrameBlock2X2");
            m_Material.DisableKeyword("_FrameBlock4X4");

            switch (frameBlock)
            {
                case VolumeCloudSetting.FrameBlock.Off:
                    m_Material.EnableKeyword("_FrameBlockOFF");
                    break;
                case VolumeCloudSetting.FrameBlock.FourByFour:
                    m_Material.EnableKeyword("_FrameBlock4X4");
                    break;
                default:
                    m_Material.EnableKeyword("_FrameBlock2X2");
                    break;
            }
        }

        private static Texture2D CreateDefaultCloudProfileLut()
        {
            // 仅作为Fallback R为层云 G为层积云 B为积云
            // 正式效果应使用美术制作的256x1廓线资产
            const int width = 256;
            Texture2D texture = new Texture2D(
                width,
                1,
                TextureFormat.RGBA32,
                false,
                true)
            {
                name = "VolumeCloudDefaultProfileLut",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[width];
            for (int i = 0; i < width; i++)
            {
                float height = i / (float)(width - 1);
                float stratus =
                    Mathf.Clamp01(Mathf.InverseLerp(0f, 0.1f, height)) *
                    (1f - Mathf.Clamp01(Mathf.InverseLerp(0.2f, 0.3f, height)));
                float stratocumulus =
                    Mathf.Clamp01(Mathf.InverseLerp(0f, 0.2f, height)) *
                    (1f - Mathf.Clamp01(Mathf.InverseLerp(0.3f, 0.5f, height)));
                float cumulus =
                    Mathf.Clamp01(Mathf.InverseLerp(0f, 0.1f, height)) *
                    (1f - Mathf.Clamp01(Mathf.InverseLerp(0.7f, 0.8f, height)));

                pixels[i] = new Color(
                    stratus * height,
                    stratocumulus * height,
                    cumulus * height,
                    1f);
            }

            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static Texture2D CreateDefaultCurlNoiseTexture()
        {
            // 生成可平铺的小尺寸RG Curl场
            // 仅在设置未提供美术纹理时使用
            const int size = 64;
            Texture2D texture = new Texture2D(
                size,
                size,
                TextureFormat.RGBA32,
                false,
                true)
            {
                name = "VolumeCloudDefaultCurlNoise",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 curl = EvaluatePeriodicCurl(
                        x / (float)size,
                        y / (float)size);
                    pixels[y * size + x] = new Color(
                        curl.x * 0.5f + 0.5f,
                        curl.y * 0.5f + 0.5f,
                        0f,
                        1f);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static Vector2 EvaluatePeriodicCurl(float u, float v)
        {
            const float twoPi = Mathf.PI * 2f;
            float a = u * twoPi;
            float b = v * twoPi;

            float dx =
                2f * Mathf.Cos(2f * a + b) -
                1.5f * Mathf.Cos(-3f * a + 4f * b + 1.3f) -
                1.25f * Mathf.Sin(5f * a + 2f * b + 2.1f);
            float dy =
                Mathf.Cos(2f * a + b) +
                2f * Mathf.Cos(-3f * a + 4f * b + 1.3f) +
                0.5f * Mathf.Sin(5f * a + 2f * b + 2.1f);

            Vector2 curl = new Vector2(dy, -dx);
            return curl / Mathf.Max(1f, curl.magnitude);
        }

        private static void EnsureHistory(
            CameraState state,
            int width,
            int height,
            int cameraId)
        {
            if (state.History != null &&
                state.History[0] != null &&
                state.History[0].rt.width == width &&
                state.History[0].rt.height == height)
            {
                return;
            }

            ReleaseHistory(state);

            // Ping-Pong历史允许读取上一帧结果并写入当前帧结果
            // 避免同资源读写依赖
            GraphicsFormat format = SystemInfo.GetGraphicsFormat(DefaultFormat.HDR);
            state.History = new[]
            {
                RTHandles.Alloc(
                    width,
                    height,
                    format,
                    filterMode: FilterMode.Bilinear,
                    wrapMode: TextureWrapMode.Clamp,
                    name: $"VolumeCloudHistory0_{cameraId}"),
                RTHandles.Alloc(
                    width,
                    height,
                    format,
                    filterMode: FilterMode.Bilinear,
                    wrapMode: TextureWrapMode.Clamp,
                    name: $"VolumeCloudHistory1_{cameraId}")
            };
        }

        private static void GetMainDirectionalLight(
            CullingResults cullingResults,
            out Vector3 direction,
            out Color color)
        {
            NativeArray<VisibleLight> visibleLights =
                cullingResults.visibleLights;

            for (int i = 0; i < visibleLights.Length; i++)
            {
                VisibleLight visibleLight = visibleLights[i];
                if (visibleLight.lightType != LightType.Directional)
                {
                    continue;
                }

                // 方向从云采样点指向光源
                // 视线和光照步进都使用该约定
                direction = -visibleLight.localToWorldMatrix.GetColumn(2);
                color = visibleLight.finalColor;
                return;
            }

            direction = Vector3.up;
            color = Color.white;
        }

        private static void ReleaseHistory(CameraState state)
        {
            if (state.History == null)
            {
                return;
            }

            for (int i = 0; i < state.History.Length; i++)
            {
                if (state.History[i] != null)
                {
                    RTHandles.Release(state.History[i]);
                }
            }

            state.History = null;
        }

        public void Dispose()
        {
            if (m_Disposed)
            {
                return;
            }

            m_Disposed = true;

            foreach (CameraState state in m_CameraStates.Values)
            {
                ReleaseHistory(state);
            }

            m_CameraStates.Clear();

            if (m_Material != null)
            {
                CoreUtils.Destroy(m_Material);
            }

            if (m_DefaultCloudProfileLut != null)
            {
                CoreUtils.Destroy(m_DefaultCloudProfileLut);
            }

            if (m_DefaultCurlNoiseTex != null)
            {
                CoreUtils.Destroy(m_DefaultCurlNoiseTex);
            }
        }
    }
}
