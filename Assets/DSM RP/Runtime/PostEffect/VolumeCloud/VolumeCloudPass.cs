using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace DSM
{
    internal sealed class VolumeCloudPass : IDisposable
    {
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

            public void Prepare(
                int width,
                int height,
                VolumeCloudSetting.FrameBlock frameBlock,
                int currentFrame)
            {
                if (width != Width ||
                    height != Height ||
                    frameBlock != FrameBlock ||
                    currentFrame > LastRecordedFrame + 1)
                {
                    ResetHistory = true;
                    FrameIndex = 0;
                    PreviousViewMatrix = Matrix4x4.identity;
                }

                Width = width;
                Height = height;
                FrameBlock = frameBlock;
                LastRecordedFrame = currentFrame;
            }
        }

        private sealed class RaymarchPassData
        {
            public VolumeCloudPass Owner;
            public VolumeCloudSetting Setting;
            public Camera Camera;
            public TextureHandle CloudTexture;
            public TextureHandle PreviousCloudTexture;
            public TextureHandle DepthTexture;
            public Vector3 LightDirection;
            public Color LightColor;
            public Matrix4x4 PreviousViewMatrix;
            public bool HistoryValid;
            public int FrameIndex;
        }

        private sealed class CompositePassData
        {
            public VolumeCloudPass Owner;
            public TextureHandle CloudTexture;
            public TextureHandle TargetTexture;
        }

        private static readonly ProfilingSampler
            sm_RaymarchSampler = new("VolumeCloud.Raymarch"),
            sm_CompositeSampler = new("VolumeCloud.Composite");

        private static readonly int
            m_CloudTextureId = Shader.PropertyToID("_CloudTexture"),
            m_CloudBackTextureId = Shader.PropertyToID("_CloudBackTex"),
            m_CameraDepthTextureId = Shader.PropertyToID("_CameraDepthTexture"),
            m_WeatherNoiseTextureId = Shader.PropertyToID("_WeatherNoiceTex"),
            m_BlueNoiseTextureId = Shader.PropertyToID("_BlueNoiceTex"),
            m_ShapeNoiseTextureId = Shader.PropertyToID("_ShapeNoiceTex"),
            m_DetailNoiseTextureId = Shader.PropertyToID("_DetailNoiceTex"),
            m_CloudBoxMinId = Shader.PropertyToID("_CloudBoxMin"),
            m_CloudBoxMaxId = Shader.PropertyToID("_CloudBoxMax"),
            m_ShapeWeightsId = Shader.PropertyToID("_ShapeWeights"),
            m_DetailWeightsId = Shader.PropertyToID("_DetailWeights"),
            m_SampleShapeOffsetId = Shader.PropertyToID("_SampleShapeOffset"),
            m_SampleShapeScaleId = Shader.PropertyToID("_SampleShapeScale"),
            m_SampleDetailOffsetId = Shader.PropertyToID("_SampleDetailOffset"),
            m_SampleDetailScaleId = Shader.PropertyToID("_SampleDetailScale"),
            m_ShapeMarchingCountId = Shader.PropertyToID("_ShapeMarchingCount"),
            m_LightMarchingCountId = Shader.PropertyToID("_LightMarchingCount"),
            m_LargeStepThresholdId = Shader.PropertyToID("_LargeStepThreshold"),
            m_DarknessThresholdId = Shader.PropertyToID("_DarknessThreshold"),
            m_ExtinctionCoefficientId = Shader.PropertyToID("_ExtinctionCoefficient"),
            m_CloudScatterId = Shader.PropertyToID("_CloudScatter"),
            m_BlueNoiseScaleId = Shader.PropertyToID("_BlueNoiceScale"),
            m_WindDirectionId = Shader.PropertyToID("_WindDirection"),
            m_WindSpeedId = Shader.PropertyToID("_WindSpeed"),
            m_DensityOffsetId = Shader.PropertyToID("_DensityOffset"),
            m_DetailScaleId = Shader.PropertyToID("_DetailScale"),
            m_DensityThresholdId = Shader.PropertyToID("_DensityThreshold"),
            m_DensityMultiplierId = Shader.PropertyToID("_DensityMultiplier"),
            m_CloudCoverageId = Shader.PropertyToID("_CloudCoverage"),
            m_MainLightDirectionId = Shader.PropertyToID("_VolumeCloudMainLightDirection"),
            m_MainLightColorId = Shader.PropertyToID("_VolumeCloudMainLightColor"),
            m_TextureWidthId = Shader.PropertyToID("_TextureWidth"),
            m_TextureHeightId = Shader.PropertyToID("_TextureHeight"),
            m_CurrentFrameCountId = Shader.PropertyToID("_CurrFrameCount"),
            m_PreviousViewMatrixId = Shader.PropertyToID("_PreviousViewMatrix"),
            m_HistoryValidId = Shader.PropertyToID("_HistoryValid");

        private readonly Material m_Material;
        private readonly Dictionary<int, CameraState> m_CameraStates = new();
        private bool m_Disposed;

        public VolumeCloudPass(Shader shader)
        {
            m_Material = CoreUtils.CreateEngineMaterial(shader);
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

            int cameraId = camera.GetInstanceID();
            if (!m_CameraStates.TryGetValue(cameraId, out CameraState state))
            {
                state = new CameraState();
                m_CameraStates.Add(cameraId, state);
            }

            int width = camera.pixelWidth;
            int height = camera.pixelHeight;
            state.Prepare(width, height, setting.m_FrameBlock, Time.frameCount);
            bool historyValid =
                !state.ResetHistory &&
                setting.m_FrameBlock != VolumeCloudSetting.FrameBlock.Off;
            Matrix4x4 previousViewMatrix = state.PreviousViewMatrix;
            GetMainDirectionalLight(
                cullingResults,
                out Vector3 lightDirection,
                out Color lightColor);

            TextureHandle cloudTexture;
            TextureHandle previousCloudTexture = default;
            int frameIndex = state.FrameIndex;

            if (setting.m_FrameBlock == VolumeCloudSetting.FrameBlock.Off)
            {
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

            RecordRaymarch(
                renderGraph,
                camera,
                setting,
                cloudTexture,
                previousCloudTexture,
                cameraTextures.m_DepthTexture,
                lightDirection,
                lightColor,
                previousViewMatrix,
                historyValid,
                frameIndex);

            RecordComposite(renderGraph, cloudTexture, target);

            if (setting.m_FrameBlock != VolumeCloudSetting.FrameBlock.Off)
            {
                state.FrameIndex++;
            }

            state.PreviousViewMatrix = camera.worldToCameraMatrix;
            state.ResetHistory = false;
        }

        private void RecordRaymarch(
            RenderGraph renderGraph,
            Camera camera,
            VolumeCloudSetting setting,
            TextureHandle cloudTexture,
            TextureHandle previousCloudTexture,
            TextureHandle depthTexture,
            Vector3 lightDirection,
            Color lightColor,
            Matrix4x4 previousViewMatrix,
            bool historyValid,
            int frameIndex)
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
            passData.LightDirection = lightDirection;
            passData.LightColor = lightColor;
            passData.PreviousViewMatrix = previousViewMatrix;
            passData.HistoryValid = historyValid;
            passData.FrameIndex = frameIndex;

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

            SetFrameBlockKeyword(setting.m_FrameBlock);

            Vector3 center = setting.m_CloudBoxCenter;
            Vector3 size = setting.m_CloudBoxSize;
            Vector3 halfSize = size * 0.5f;

            m_Material.SetTexture(
                m_CameraDepthTextureId,
                passData.DepthTexture);
            m_Material.SetTexture(
                m_CloudBackTextureId,
                passData.PreviousCloudTexture.IsValid()
                    ? passData.PreviousCloudTexture
                    : Texture2D.blackTexture);
            m_Material.SetTexture(m_ShapeNoiseTextureId, setting.m_ShapeNoiceTex);
            m_Material.SetTexture(m_DetailNoiseTextureId, setting.m_DetailNoiceTex);
            m_Material.SetTexture(m_WeatherNoiseTextureId, setting.m_WeatherNoiceTex);
            m_Material.SetTexture(m_BlueNoiseTextureId, setting.m_BlueNoiceTex);

            m_Material.SetVector(m_CloudBoxMinId, center - halfSize);
            m_Material.SetVector(m_CloudBoxMaxId, center + halfSize);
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
            m_Material.SetFloat(m_DarknessThresholdId, setting.m_DarknessThreshold);
            m_Material.SetFloat(m_ExtinctionCoefficientId, setting.m_ExtinctionCoefficient);
            m_Material.SetFloat(m_DensityOffsetId, setting.m_DensityOffset);
            m_Material.SetFloat(m_DensityThresholdId, setting.m_DensityThreshold);
            m_Material.SetFloat(m_DensityMultiplierId, setting.m_DensityMultiplier);
            m_Material.SetFloat(m_DetailScaleId, setting.m_DetailScale);
            m_Material.SetFloat(m_CloudScatterId, setting.m_CloudScatter);
            m_Material.SetFloat(m_BlueNoiseScaleId, setting.m_BlueNoiceScale);
            m_Material.SetFloat(m_WindSpeedId, setting.m_WindSpeed);
            m_Material.SetFloat(m_CloudCoverageId, setting.m_CloudCoverage);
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
                1,
                MeshTopology.Triangles,
                3);

            context.renderContext.ExecuteCommandBuffer(cmd);
            cmd.Clear();
        }

        private void SetFrameBlockKeyword(VolumeCloudSetting.FrameBlock frameBlock)
        {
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
        }
    }
}
