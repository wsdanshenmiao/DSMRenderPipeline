using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace DSM
{
    [CreateAssetMenu(menuName = "DSMRendering/DSM Render Pipeline")]
    public class DSMForwardRenderPipelineAssets : RenderPipelineAsset<DSMForwardRenderPipeline>
    {
        [SerializeField]
        private DSMForwardRenderPipelineSettings m_Settings;

        protected override RenderPipeline CreatePipeline()
        {
            return new DSMForwardRenderPipeline(m_Settings);
        }
    }
}
