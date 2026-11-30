using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace DSM
{
    // 体积云后处理的序列化配置和渲染入口
    [CreateAssetMenu(menuName = "Rendering/Custom PostEffect/Volume Cloud")]
    public class VolumeCloudSetting : PostEffectSetting
    {
        // 枚举值表示一个时间更新块覆盖的屏幕像素数
        public enum FrameBlock
        {
            Off = 1,
            TwoByTwo = 4,
            FourByFour = 16
        }

        [Header("Rendering")]
        public Shader m_VolumeCloudShader;
        public bool m_EnableInEdit = true;
        public FrameBlock m_FrameBlock = FrameBlock.TwoByTwo;
        public bool m_AdaptiveFrameBlock = true;
        // 时间累积时当前帧在混合结果中的权重
        [Range(0.01f, 1)]
        public float m_TemporalBlend = 0.2f;

        [Header("Cloud Domain")]
        public bool m_CloudShellFollowCameraXZ = true;
        public Vector3 m_CloudShellCenter;

        [Header("Marching")]
        // 视线步进的最大循环次数 空域跳过可能提前结束
        [Range(10, 200)]
        public int m_ShapeMarchingCount = 200;
        // 每个有效云采样点沿太阳方向增加的采样次数
        [Range(1, 32)]
        public int m_LightMarchingCount = 12;
        [Range(4, 10)]
        public int m_LargeStepThreshold = 6;
        public float m_NearStepSize = 30;
        public float m_FarStepSize = 160;
        public float m_StepDistanceScale = 12000;
        public float m_MaxViewMarchDistance = 20000;
        [Range(0.001f, 0.1f)]
        public float m_ViewTransmittanceCutoff = 0.01f;
        public float m_DepthCullBias = 50;

        [Header("Density")]
        public float m_SampleShapeScale = 1;
        public float m_SampleDetailScale = 2;
        public float m_DensityMultiplier = 1;
        [Range(-0.95f, 0.95f)]
        public float m_CloudScatter = 0.7f;
        public float m_WindSpeed;
        [Range(0, 1)]
        public float m_ExtinctionCoefficient = 0.28f;
        [Range(0, 10)]
        public float m_BlueNoiceScale = 1;
        // 作为Weather R覆盖率的全局美术倍率
        [Range(0, 1)]
        public float m_CloudCoverage = 0.729f;

        [Header("Cloud Shape")]
        // 球壳在世界空间求交
        // FollowCameraXZ只移动云域中心 噪声和天气仍按世界空间采样
        public float m_CloudShellInnerRadius;
        public float m_CloudShellOuterRadius = 20000;
        public float m_CloudShellMinHeight = 750;
        public float m_CloudShellMaxHeight = 2250;
        // Weather纹理在XZ方向每N个世界单位重复一次
        public float m_CloudWeatherTileSize = 10000;

        [Header("Curl Noise")]
        public Texture2D m_CurlNoiseTex;
        public float m_CurlNoiseScale = 1;
        [Range(0, 2)]
        public float m_CurlNoiseStrength = 0.35f;
        public Vector2 m_CurlNoiseSpeed = new Vector2(0.01f, 0.015f);

        [Header("Lighting")]
        public Color m_AmbientTopColor = new Color(0.48f, 0.62f, 0.82f, 1);
        public Color m_AmbientBottomColor = new Color(0.16f, 0.2f, 0.27f, 1);
        [Range(0, 2)]
        public float m_MultipleScatteringStrength = 0.7f;
        [Range(0, 2)]
        public float m_MultipleScatteringExtinction = 0.25f;
        [Range(0.001f, 0.5f)]
        public float m_LightTransmittanceCutoff = 0.05f;

        [Header("Animation")]
        public Vector3 m_SampleShapeOffset;
        public Vector3 m_SampleDetailOffset;
        public Vector3 m_DetailWeights = new Vector3(0.625f, 0.25f, 0.125f);
        public Vector3 m_ShapeWeights = new Vector3(0.625f, 0.25f, 0.125f);
        public Vector3 m_WindDirection = Vector3.right;
        [Range(0, 2000)]
        public float m_WindHeightShear = 500;

        [Header("Noise Textures")]
        // 可选Profile LUT R为层云 G为层积云 B为积云
        // 未配置时VolumeCloudPass会生成运行时Fallback
        public Texture2D m_CloudProfileLut;
        public Texture3D m_ShapeNoiceTex;
        public Texture3D m_DetailNoiceTex;
        // R覆盖率 G降水量 B云型
        public Texture2D m_WeatherNoiceTex;
        public Texture2D m_BlueNoiceTex;

        [Header("Adaptive Frame Block")]
        [Range(0, 10)]
        public float m_FourByFourAngleThreshold = 0.15f;
        [Range(0, 5)]
        public float m_FourByFourTranslationThreshold = 0.02f;
        [Range(0, 45)]
        public float m_TwoByTwoAngleThreshold = 1.5f;
        [Range(0, 20)]
        public float m_TwoByTwoTranslationThreshold = 0.5f;

        [System.NonSerialized]
        private VolumeCloudPass m_VolumeCloudPass;

        internal VolumeCloudPass Pass
        {
            get
            {
                if (m_VolumeCloudPass == null && m_VolumeCloudShader != null)
                {
                    m_VolumeCloudPass = new VolumeCloudPass(m_VolumeCloudShader);
                }

                return m_VolumeCloudPass;
            }
        }

        internal int ComputeSettingsHash()
        {
            // 任何影响云外观的字段都必须参与Hash
            // 避免把不兼容的帧混合进时间历史
            unchecked
            {
                int hash = 17;
                AddHash(ref hash, m_EnableInEdit);
                AddHash(ref hash, (int)m_FrameBlock);
                AddHash(ref hash, m_AdaptiveFrameBlock);
                AddHash(ref hash, m_TemporalBlend);
                AddHash(ref hash, m_CloudShellFollowCameraXZ);
                AddHash(ref hash, m_CloudShellCenter);
                AddHash(ref hash, m_ShapeMarchingCount);
                AddHash(ref hash, m_LightMarchingCount);
                AddHash(ref hash, m_LargeStepThreshold);
                AddHash(ref hash, m_NearStepSize);
                AddHash(ref hash, m_FarStepSize);
                AddHash(ref hash, m_StepDistanceScale);
                AddHash(ref hash, m_MaxViewMarchDistance);
                AddHash(ref hash, m_ViewTransmittanceCutoff);
                AddHash(ref hash, m_DepthCullBias);
                AddHash(ref hash, m_SampleShapeScale);
                AddHash(ref hash, m_SampleDetailScale);
                AddHash(ref hash, m_DensityMultiplier);
                AddHash(ref hash, m_CloudScatter);
                AddHash(ref hash, m_WindSpeed);
                AddHash(ref hash, m_WindHeightShear);
                AddHash(ref hash, m_ExtinctionCoefficient);
                AddHash(ref hash, m_BlueNoiceScale);
                AddHash(ref hash, m_CloudCoverage);
                AddHash(ref hash, m_CloudShellInnerRadius);
                AddHash(ref hash, m_CloudShellOuterRadius);
                AddHash(ref hash, m_CloudShellMinHeight);
                AddHash(ref hash, m_CloudShellMaxHeight);
                AddHash(ref hash, m_CloudWeatherTileSize);
                AddHash(ref hash, m_CurlNoiseScale);
                AddHash(ref hash, m_CurlNoiseStrength);
                AddHash(ref hash, m_CurlNoiseSpeed);
                AddHash(ref hash, m_AmbientTopColor);
                AddHash(ref hash, m_AmbientBottomColor);
                AddHash(ref hash, m_MultipleScatteringStrength);
                AddHash(ref hash, m_MultipleScatteringExtinction);
                AddHash(ref hash, m_LightTransmittanceCutoff);
                AddHash(ref hash, m_SampleShapeOffset);
                AddHash(ref hash, m_SampleDetailOffset);
                AddHash(ref hash, m_DetailWeights);
                AddHash(ref hash, m_ShapeWeights);
                AddHash(ref hash, m_WindDirection);
                AddHash(ref hash, m_CloudProfileLut);
                AddHash(ref hash, m_ShapeNoiceTex);
                AddHash(ref hash, m_DetailNoiceTex);
                AddHash(ref hash, m_WeatherNoiceTex);
                AddHash(ref hash, m_BlueNoiceTex);
                AddHash(ref hash, m_CurlNoiseTex);
                AddHash(ref hash, m_FourByFourAngleThreshold);
                AddHash(ref hash, m_FourByFourTranslationThreshold);
                AddHash(ref hash, m_TwoByTwoAngleThreshold);
                AddHash(ref hash, m_TwoByTwoTranslationThreshold);
                return hash;
            }
        }

        private static void AddHash(ref int hash, int value)
        {
            hash = hash * 31 + value;
        }

        private static void AddHash(ref int hash, bool value)
        {
            AddHash(ref hash, value ? 1 : 0);
        }

        private static void AddHash(ref int hash, float value)
        {
            AddHash(ref hash, value.GetHashCode());
        }

        private static void AddHash(ref int hash, Vector2 value)
        {
            AddHash(ref hash, value.x);
            AddHash(ref hash, value.y);
        }

        private static void AddHash(ref int hash, Vector3 value)
        {
            AddHash(ref hash, value.x);
            AddHash(ref hash, value.y);
            AddHash(ref hash, value.z);
        }

        private static void AddHash(ref int hash, Color value)
        {
            AddHash(ref hash, value.r);
            AddHash(ref hash, value.g);
            AddHash(ref hash, value.b);
            AddHash(ref hash, value.a);
        }

        private static void AddHash(ref int hash, Texture value)
        {
            AddHash(ref hash, value != null ? value.GetInstanceID() : 0);
        }

        public override void Record(
            RenderGraph renderGraph,
            CullingResults cullingResults,
            Camera camera,
            in ForwardCameraRendererTextures cameraTextures,
            TextureHandle target)
        {
            // 云域无效或纹理缺失时Shader可能输出未定义结果
            // 因此禁用Pass直到配置重新有效
            if (!m_Enable ||
                m_VolumeCloudShader == null ||
                m_ShapeNoiceTex == null ||
                m_DetailNoiceTex == null ||
                m_WeatherNoiceTex == null ||
                m_BlueNoiceTex == null ||
                m_ShapeMarchingCount <= 0 ||
                m_LightMarchingCount <= 0 ||
                m_NearStepSize <= 0 ||
                m_FarStepSize <= 0 ||
                m_StepDistanceScale <= 0 ||
                m_MaxViewMarchDistance <= 0 ||
                m_CloudWeatherTileSize <= 0 ||
                m_CloudShellOuterRadius <= 0 ||
                m_CloudShellOuterRadius <= m_CloudShellInnerRadius ||
                m_CloudShellMaxHeight <= m_CloudShellMinHeight ||
                camera == null ||
                camera.pixelWidth <= 0 ||
                camera.pixelHeight <= 0)
            {
                DisposePass();
                return;
            }

            if (camera.cameraType != CameraType.Game && !m_EnableInEdit)
            {
                return;
            }

            Pass?.Record(
                renderGraph,
                cullingResults,
                camera,
                cameraTextures,
                target,
                this);
        }

        public override void Dispose()
        {
            DisposePass();
        }

        private void OnDisable()
        {
            Dispose();
        }

        private void DisposePass()
        {
            m_VolumeCloudPass?.Dispose();
            m_VolumeCloudPass = null;
        }
    }
}
