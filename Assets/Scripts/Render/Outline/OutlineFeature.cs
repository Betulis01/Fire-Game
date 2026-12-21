using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

// A screen-space black outline for the whole 3D scene. A URP Renderer Feature: after the
// scene is drawn, one full-screen pass (Shaders/ScreenOutline) reads the depth and normals
// textures and darkens pixels where they change sharply -- silhouettes (depth) and creases
// (normals). Needs no change to any model. Add it to UniversalRenderer_3D with
// Tools > Rendering > Add Outline Feature, then tune the numbers on the feature there.
public class OutlineFeature : ScriptableRendererFeature
{
    [System.Serializable]
    public class Settings
    {
        public Color color = Color.black;
        [Range(0.5f, 4f), Tooltip("Line width in screen pixels.")]
        public float thickness = 1f;
        [Range(0.001f, 0.5f), Tooltip("Depth jump, as a fraction of distance, that counts as an edge. Lower = more lines.")]
        public float depthThreshold = 0.04f;
        [Range(0.05f, 2f), Tooltip("Normal change that counts as an edge. Lower = more lines inside surfaces.")]
        public float normalThreshold = 0.6f;
        [Range(0f, 1f)] public float strength = 1f;
        public enum DebugView { Off, Depth, Normals, EdgeMask }
        [Tooltip("Show one input instead of the outlined image, to see what is wrong. Off for normal play.")]
        public DebugView debugView = DebugView.Off;
        public RenderPassEvent injectionPoint = RenderPassEvent.BeforeRenderingPostProcessing;
    }

    [SerializeField] Shader shader;
    public Settings settings = new();

    Material material;
    OutlinePass pass;

    public override void Create()
    {
        if (shader == null) shader = Shader.Find("Hidden/FireGame/ScreenOutline");
        if (shader == null) return;
        material = CoreUtils.CreateEngineMaterial(shader);
        pass = new OutlinePass(material, settings);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (pass == null || material == null) return;
        CameraType type = renderingData.cameraData.cameraType;
        if (type != CameraType.Game && type != CameraType.SceneView) return;

        pass.renderPassEvent = settings.injectionPoint;
        // the depth and normals the shader reads (URP produces them for us)
        pass.ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(material);
        material = null;
    }

    class OutlinePass : ScriptableRenderPass
    {
        static readonly int ColorId = Shader.PropertyToID("_OutlineColor");
        static readonly int ParamsId = Shader.PropertyToID("_OutlineParams");
        static readonly int DebugId = Shader.PropertyToID("_OutlineDebug");

        readonly Material material;
        readonly Settings settings;

        public OutlinePass(Material material, Settings settings)
        {
            this.material = material;
            this.settings = settings;
            requiresIntermediateTexture = true;   // so the camera colour is a texture we can read and replace
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;

            material.SetColor(ColorId, settings.color);
            material.SetVector(ParamsId, new Vector4(settings.thickness, settings.depthThreshold,
                                                     settings.normalThreshold, settings.strength));

            material.SetFloat(DebugId, (float)settings.debugView);

            TextureHandle source = resources.activeColorTexture;
            TextureDesc desc = renderGraph.GetTextureDesc(source);
            desc.name = "_OutlineTarget";
            desc.clearBuffer = false;
            TextureHandle destination = renderGraph.CreateTexture(desc);

            var blit = new RenderGraphUtils.BlitMaterialParameters(source, destination, material, 0);
            renderGraph.AddBlitPass(blit, "Screen Outline");
            resources.cameraColor = destination;
        }
    }
}
