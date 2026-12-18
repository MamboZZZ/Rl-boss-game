using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ArenaRL.View
{
    // Single-scattering pass for the clearing. The depth buffer stops each ray at
    // opaque surfaces, including the cutout hair. UI and transparent FX follow it.
    public sealed class ForestAir : ScriptableRendererFeature
    {
        [SerializeField] Shader airShader;
        Material material;
        ScatterPass pass;

        public override void Create()
        {
            CoreUtils.Destroy(material);
            material = null;
            pass = null;
            if (!airShader || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            material = CoreUtils.CreateEngineMaterial(airShader);
            pass = new ScatterPass(material);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            ref var cam = ref renderingData.cameraData;
            if (pass == null || cam.renderType != CameraRenderType.Base ||
                (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView)) return;
            var picture = ArenaPresentation.Current;
            bool diffusion = picture.skin == 2 && cam.camera.fieldOfView <= 40f;
            if (picture.air == 0 && picture.reflection == 0 && !diffusion && picture.contact == 0) return;
            var input = ScriptableRenderPassInput.Depth;
            if (picture.reflection != 0 || diffusion) input |= ScriptableRenderPassInput.Color;
            pass.ConfigureInput(input);
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(material);
            material = null;
            pass = null;
        }

        sealed class ScatterPass : ScriptableRenderPass
        {
            readonly Material material;

            internal ScatterPass(Material mat)
            {
                material = mat;
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            }

            sealed class Data
            {
                internal TextureHandle source;
                internal Material material;
                internal int index;
            }

            sealed class SkinData
            {
                internal RendererListHandle faces;
            }

            static readonly ShaderTagId FaceTag = new ShaderTagId("SkinProfile");

            static TextureHandle SkinMask(RenderGraph graph, ContextContainer frame, TextureHandle depth)
            {
                var camera = frame.Get<UniversalCameraData>();
                var scene = frame.Get<UniversalRenderingData>();
                var lights = frame.Get<UniversalLightData>();
                var sort = camera.defaultOpaqueSortFlags;
                var draw = RenderingUtils.CreateDrawingSettings(FaceTag,scene,camera,lights,sort);
                var filter = new FilteringSettings(RenderQueueRange.opaque);
                var args = new RendererListParams(scene.cullResults,draw,filter);
                var target = camera.cameraTargetDescriptor;
                var mask = graph.CreateTexture(new TextureDesc(target.width,target.height)
                {
                    name = "Skin scattering weight",
                    format = GraphicsFormat.R8_UNorm, clearBuffer = true, clearColor = Color.clear,
                    filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
                });
                using var b = graph.AddRasterRenderPass<SkinData>("Ronin / visible skin",out var d);
                d.faces = graph.CreateRendererList(args);
                b.UseRendererList(d.faces);
                b.UseTexture(depth);
                b.SetRenderAttachment(mask,0,AccessFlags.Write);
                b.SetRenderFunc(static (SkinData data, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(data.faces));
                return mask;
            }

            static void Draw(Data d, RasterGraphContext context)
            {
                Blitter.BlitTexture(context.cmd, d.source, new Vector4(1,1,0,0), d.material, d.index);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                var depth = resources.cameraDepthTexture;
                var color = resources.activeColorTexture;
                if (!depth.IsValid() || !color.IsValid()) return;
                var picture = ArenaPresentation.Current;
                if (picture.reflection != 0 && resources.cameraOpaqueTexture.IsValid())
                {
                    using var b = graph.AddRasterRenderPass<Data>("Clearing / reflect wet soil", out var d);
                    d.material = material;
                    d.index = 2;
                    d.source = resources.cameraOpaqueTexture;
                    b.UseTexture(d.source);
                    b.UseTexture(depth);
                    b.SetRenderAttachment(color, 0, AccessFlags.ReadWrite);
                    b.SetRenderFunc<Data>(Draw);
                }
                // At combat distances the millimetre profile is sub-pixel. Keep the
                // material's diffuse wrap, and skip both extra passes on the wider lens.
                var camera = frame.Get<UniversalCameraData>();
                if (picture.skin == 2 && camera.camera.fieldOfView <= 40f && resources.cameraOpaqueTexture.IsValid())
                {
                    var mask = SkinMask(graph,frame,depth);
                    using var b = graph.AddRasterRenderPass<Data>("Ronin / skin diffusion",out var d);
                    d.material = material;
                    d.index = 3;
                    d.source = mask;
                    b.UseTexture(mask);
                    b.UseTexture(depth);
                    b.UseTexture(resources.cameraOpaqueTexture);
                    b.SetRenderAttachment(color,0,AccessFlags.ReadWrite);
                    b.SetRenderFunc<Data>(Draw);
                }
                if (picture.contact != 0)
                {
                    using var b = graph.AddRasterRenderPass<Data>("Clearing / contact shadows",out var d);
                    d.material = material;
                    d.index = 4;
                    d.source = depth;
                    b.UseTexture(depth);
                    if (resources.mainShadowsTexture.IsValid()) b.UseTexture(resources.mainShadowsTexture);
                    b.SetRenderAttachment(color,0,AccessFlags.ReadWrite);
                    b.SetRenderFunc<Data>(Draw);
                }
                if (picture.air == 0) return;
                var cam = frame.Get<UniversalCameraData>().cameraTargetDescriptor;
                var desc = new TextureDesc((cam.width+1)/2, (cam.height+1)/2)
                {
                    name = "Forest in-scattering",
                    format = GraphicsFormat.R16G16B16A16_SFloat,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    clearBuffer = false
                };
                var air = graph.CreateTexture(desc);
                using (var b = graph.AddRasterRenderPass<Data>("Forest / integrate light", out var d))
                {
                    d.material = material;
                    d.source = depth;
                    d.index = 0;
                    b.UseTexture(depth);
                    if (resources.mainShadowsTexture.IsValid()) b.UseTexture(resources.mainShadowsTexture);
                    b.SetRenderAttachment(air, 0, AccessFlags.Write);
                    b.SetRenderFunc<Data>(Draw);
                }
                using (var b = graph.AddRasterRenderPass<Data>("Forest / resolve near edges", out var d))
                {
                    d.material = material;
                    d.source = air;
                    d.index = 1;
                    b.UseTexture(air);
                    b.UseTexture(depth);
                    // Fixed-function blending loads scene color. No color copy or read/write sampling.
                    b.SetRenderAttachment(color, 0, AccessFlags.ReadWrite);
                    b.SetRenderFunc<Data>(Draw);
                }
            }
        }
    }
}
