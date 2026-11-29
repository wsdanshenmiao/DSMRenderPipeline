using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace DSM
{
    [CreateAssetMenu(menuName = "Rendering/Custom PostEffect/Volume Cloud")]
    public class VolumeCloudSetting : PostEffectSetting
    {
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

        [Header("Marching")]
        [Range(10, 200)]
        public int m_ShapeMarchingCount = 200;
        [Range(5, 50)]
        public int m_LightMarchingCount = 50;
        [Range(4, 10)]
        public int m_LargeStepThreshold = 6;

        [Header("Density")]
        [Range(0.001f, 1)]
        public float m_DensityOffset = 1;
        public float m_SampleShapeScale = 1;
        public float m_SampleDetailScale = 2;
        public float m_DensityMultiplier = 1;
        [Range(-0.95f, 0.95f)]
        public float m_CloudScatter = 0.7f;
        public float m_WindSpeed;
        [Range(-10, 10)]
        public float m_DensityThreshold = 1;
        [Range(0, 1)]
        public float m_DarknessThreshold;
        [Range(0, 1)]
        public float m_ExtinctionCoefficient = 0.28f;
        [Range(0, 10)]
        public float m_DetailScale = 1;
        [Range(0, 10)]
        public float m_BlueNoiceScale = 1;
        [Range(0, 1)]
        public float m_CloudCoverage = 0.729f;

        [Header("Bounds And Animation")]
        public Vector3 m_CloudBoxCenter = new Vector3(0, 1500, 0);
        public Vector3 m_CloudBoxSize = new Vector3(8000, 1500, 8000);
        public Vector3 m_SampleShapeOffset;
        public Vector3 m_SampleDetailOffset;
        public Vector3 m_DetailWeights = new Vector3(0.65f, 0.25f, 0.125f);
        public Vector3 m_ShapeWeights = new Vector3(0.65f, 0.25f, 0.125f);
        public Vector3 m_WindDirection = Vector3.right;

        [Header("Noise Textures")]
        public Texture3D m_ShapeNoiceTex;
        public Texture3D m_DetailNoiceTex;
        public Texture2D m_WeatherNoiceTex;
        public Texture2D m_BlueNoiceTex;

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

        public override void Record(
            RenderGraph renderGraph,
            CullingResults cullingResults,
            Camera camera,
            in ForwardCameraRendererTextures cameraTextures,
            TextureHandle target)
        {
            if (!m_Enable ||
                m_VolumeCloudShader == null ||
                m_ShapeNoiceTex == null ||
                m_DetailNoiceTex == null ||
                m_WeatherNoiceTex == null ||
                m_BlueNoiceTex == null ||
                m_ShapeMarchingCount <= 0 ||
                m_LightMarchingCount <= 0 ||
                m_CloudBoxSize.x <= 0 ||
                m_CloudBoxSize.y <= 0 ||
                m_CloudBoxSize.z <= 0 ||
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
