using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DSM.Editor
{
    public static class VolumeCloudMigrationVerifier
    {
        private const int CaptureWidth = 320;
        private const int CaptureHeight = 180;

        public static void RunBatch()
        {
            if (!Application.isBatchMode)
            {
                throw new InvalidOperationException(
                    "Volume cloud validation must run in Unity batch mode.");
            }

            try
            {
                Run();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void Run()
        {
            var cloudSetting = AssetDatabase.LoadAssetAtPath<VolumeCloudSetting>(
                "Assets/Settings/PostEffect/VolumeCloud Setting.asset");
            var ssrSetting = AssetDatabase.LoadAssetAtPath<SSRPassSetting>(
                "Assets/Settings/PostEffect/SSR Setting.asset");

            if (cloudSetting == null || ssrSetting == null)
            {
                throw new InvalidOperationException(
                    "Required volume cloud or post-effect setting asset is missing.");
            }

            bool previousCloudEnable = cloudSetting.m_Enable;
            bool previousCloudEnableInEdit = cloudSetting.m_EnableInEdit;
            int previousShapeMarchingCount = cloudSetting.m_ShapeMarchingCount;
            int previousLightMarchingCount = cloudSetting.m_LightMarchingCount;
            bool previousSsrEnable = ssrSetting.m_Enable;
            VolumeCloudSetting.FrameBlock previousFrameBlock = cloudSetting.m_FrameBlock;

            RenderTexture target = null;
            Camera validationCamera = null;
            string previousScenePath = SceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(previousScenePath))
            {
                previousScenePath =
                    "Assets/Scenes/VolumeCloudTest.unity";
            }

            try
            {
                EditorSceneManager.NewScene(
                    NewSceneSetup.EmptyScene,
                    NewSceneMode.Single);

                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = Color.black;

                GameObject lightObject = new GameObject("Validation Directional Light");
                Light directionalLight = lightObject.AddComponent<Light>();
                directionalLight.type = LightType.Directional;
                directionalLight.color = Color.white;
                directionalLight.intensity = 1;
                directionalLight.transform.rotation =
                    Quaternion.Euler(35, -25, 0);

                GameObject cameraObject = new GameObject("Validation Camera");
                Camera camera = cameraObject.AddComponent<Camera>();
                validationCamera = camera;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.18f, 0.35f, 0.65f);
                camera.allowHDR = true;
                camera.aspect = CaptureWidth / (float)CaptureHeight;
                camera.fieldOfView = 60;
                camera.nearClipPlane = 0.3f;
                camera.farClipPlane = 5000;
                camera.transform.position = new Vector3(0, 100, -3000);
                camera.transform.LookAt(new Vector3(0, 900, 0));

                target = new RenderTexture(
                    CaptureWidth,
                    CaptureHeight,
                    24,
                    RenderTextureFormat.ARGB32,
                    RenderTextureReadWrite.Linear)
                {
                    name = "VolumeCloudValidationTarget",
                    antiAliasing = 1
                };
                target.Create();
                camera.targetTexture = target;

                cloudSetting.m_FrameBlock = VolumeCloudSetting.FrameBlock.Off;
                cloudSetting.m_EnableInEdit = true;
                cloudSetting.m_ShapeMarchingCount = 48;
                cloudSetting.m_LightMarchingCount = 10;
                ssrSetting.m_Enable = false;

                cloudSetting.m_Enable = false;
                camera.Render();
                Color[] controlPixels = ReadPixels(target);
                SaveCapture(
                    "VolumeCloudValidation_Control.png",
                    controlPixels);

                cloudSetting.m_Enable = true;
                ValidateMode(
                    camera,
                    target,
                    controlPixels,
                    VolumeCloudSetting.FrameBlock.Off,
                    2,
                    "VolumeCloudValidation_Off.png");
                ValidateMode(
                    camera,
                    target,
                    controlPixels,
                    VolumeCloudSetting.FrameBlock.TwoByTwo,
                    4,
                    "VolumeCloudValidation_4Frames.png");
                ValidateMode(
                    camera,
                    target,
                    controlPixels,
                    VolumeCloudSetting.FrameBlock.FourByFour,
                    16,
                    "VolumeCloudValidation_16Frames.png");

                cloudSetting.m_Enable = false;
                camera.Render();
                cloudSetting.m_Enable = true;
                ValidateMode(
                    camera,
                    target,
                    controlPixels,
                    VolumeCloudSetting.FrameBlock.Off,
                    2,
                    "VolumeCloudValidation_Recreated.png");
            }
            finally
            {
                cloudSetting.m_Enable = previousCloudEnable;
                cloudSetting.m_EnableInEdit = previousCloudEnableInEdit;
                cloudSetting.m_ShapeMarchingCount = previousShapeMarchingCount;
                cloudSetting.m_LightMarchingCount = previousLightMarchingCount;
                cloudSetting.m_FrameBlock = previousFrameBlock;
                ssrSetting.m_Enable = previousSsrEnable;

                if (validationCamera != null)
                {
                    validationCamera.targetTexture = null;
                }

                if (target != null)
                {
                    if (RenderTexture.active == target)
                    {
                        RenderTexture.active = null;
                    }

                    target.Release();
                    UnityEngine.Object.DestroyImmediate(target);
                }

                if (!string.IsNullOrEmpty(previousScenePath))
                {
                    EditorSceneManager.OpenScene(
                        previousScenePath,
                        OpenSceneMode.Single);
                }
            }
        }

        private static Color[] ReadPixels(RenderTexture target)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;

            var texture = new Texture2D(
                target.width,
                target.height,
                TextureFormat.RGBA32,
                false,
                false);

            try
            {
                texture.ReadPixels(
                    new Rect(0, 0, target.width, target.height),
                    0,
                    0);
                texture.Apply();
                return texture.GetPixels();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
                RenderTexture.active = previous;
            }
        }

        private static void ValidateMode(
            Camera camera,
            RenderTexture target,
            Color[] controlPixels,
            VolumeCloudSetting.FrameBlock frameBlock,
            int renderCount,
            string captureName)
        {
            VolumeCloudSetting setting =
                AssetDatabase.LoadAssetAtPath<VolumeCloudSetting>(
                    "Assets/Settings/PostEffect/VolumeCloud Setting.asset");
            setting.m_FrameBlock = frameBlock;

            for (int i = 0; i < renderCount; i++)
            {
                camera.Render();
            }

            Color[] cloudPixels = ReadPixels(target);
            if (controlPixels.Length != cloudPixels.Length)
            {
                throw new InvalidOperationException(
                    "Control and cloud captures have different sizes.");
            }

            double totalDifference = 0;
            float maxDifference = 0;
            int changedPixelCount = 0;

            for (int i = 0; i < controlPixels.Length; i++)
            {
                Color control = controlPixels[i];
                Color cloud = cloudPixels[i];
                float difference = Mathf.Max(
                    Mathf.Abs(control.r - cloud.r),
                    Mathf.Abs(control.g - cloud.g),
                    Mathf.Abs(control.b - cloud.b));

                totalDifference += difference;
                maxDifference = Mathf.Max(maxDifference, difference);

                if (difference > 1f / 255f)
                {
                    changedPixelCount++;
                }
            }

            double averageDifference =
                totalDifference / controlPixels.Length;
            double changedRatio =
                changedPixelCount / (double)controlPixels.Length;
            double cloudAverage = 0;
            for (int i = 0; i < cloudPixels.Length; i++)
            {
                Color cloud = cloudPixels[i];
                cloudAverage +=
                    0.2126 * cloud.r +
                    0.7152 * cloud.g +
                    0.0722 * cloud.b;
            }
            cloudAverage /= cloudPixels.Length;

            double cloudVariance = 0;
            for (int i = 0; i < cloudPixels.Length; i++)
            {
                Color cloud = cloudPixels[i];
                double luminance =
                    0.2126 * cloud.r +
                    0.7152 * cloud.g +
                    0.0722 * cloud.b;
                double delta = luminance - cloudAverage;
                cloudVariance += delta * delta;
            }
            double cloudStdDev =
                Math.Sqrt(cloudVariance / cloudPixels.Length);

            SaveCapture(captureName, cloudPixels);

            Debug.Log(
                $"VOLUME_CLOUD_VALIDATION mode={frameBlock} " +
                $"changedPixels={changedPixelCount} " +
                $"changedRatio={changedRatio:F4} " +
                $"averageDifference={averageDifference:F5} " +
                $"maxDifference={maxDifference:F5} " +
                $"cloudStdDev={cloudStdDev:F5}");

            if (changedPixelCount == 0 || maxDifference < 1f / 255f)
            {
                throw new InvalidOperationException(
                    $"Volume cloud mode {frameBlock} produced no visible pixel change.");
            }

            if (cloudStdDev < 0.002)
            {
                throw new InvalidOperationException(
                    $"Volume cloud mode {frameBlock} produced a uniform image.");
            }
        }

        private static void SaveCapture(string fileName, Color[] pixels)
        {
            var texture = new Texture2D(
                CaptureWidth,
                CaptureHeight,
                TextureFormat.RGBA32,
                false,
                false);

            try
            {
                var displayPixels = new Color[pixels.Length];
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color pixel = pixels[i];
                    displayPixels[i] = new Color(
                        LinearToSRGB(pixel.r),
                        LinearToSRGB(pixel.g),
                        LinearToSRGB(pixel.b),
                        pixel.a);
                }

                texture.SetPixels(displayPixels);
                texture.Apply();

                string projectRoot =
                    Path.GetDirectoryName(Application.dataPath);
                string outputPath = Path.Combine(
                    projectRoot,
                    "Logs",
                    fileName);

                File.WriteAllBytes(outputPath, texture.EncodeToPNG());
                Debug.Log($"VOLUME_CLOUD_CAPTURE {outputPath}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static float LinearToSRGB(float value)
        {
            value = Mathf.Clamp01(value);
            return value <= 0.0031308f
                ? value * 12.92f
                : 1.055f * Mathf.Pow(value, 1f / 2.4f) - 0.055f;
        }
    }
}
