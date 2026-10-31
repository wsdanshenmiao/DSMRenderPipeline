using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

public class DSMDeferredRenderPipeline : RenderPipeline
{
    private readonly RenderGraph m_RenderGraph = new RenderGraph("DSM SRP Deferred Render Graph");



    protected override void Render(ScriptableRenderContext context, Camera[] cameras)
    {
        
    }
}
