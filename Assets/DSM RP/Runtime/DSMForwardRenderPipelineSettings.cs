using UnityEngine;

namespace DSM {
    [System.Serializable]
    public class DSMForwardRenderPipelineSettings
    {
        // 可选优化方式
        public bool 
            m_UseDynamicBatching = true, 
            m_UseGPUInstancing = true, 
            m_UseSRPBatcher = true;

        public ShadowSetting m_ShadowSetting = default;

        public ForwardPlusSettings m_ForwardPlusSettings = default;

        public PostEffectManager m_PostEffectManager = new PostEffectManager();

        public RenderingLayerMask m_RenderLayerMask = RenderingLayerMask.defaultRenderingLayerMask;

        public Shader m_DebugShader;
    }
}