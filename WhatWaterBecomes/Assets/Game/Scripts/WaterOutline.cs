using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace WhatWaterBecomes
{
    // Test against opaque scenery before the water writes its own depth.
    // Composite the contour after water so the visible rim survives refraction.
    // Only the connected surfaces participate, even when detached water uses
    // the same shader. DrawRenderer keeps the animated per-submesh properties.
    internal sealed class WaterOutline : ScriptableRenderPass
    {
        static readonly int SceneDepth = Shader.PropertyToID("_PlayerSceneDepth");
        SkinnedMeshRenderer body;
        Renderer water, filament;
        Material material;
        int maskPass, outlinePass;
        readonly Stroke stroke = new Stroke();

        // A Render Graph handle belongs to one camera and one frame only.
        sealed class Silhouette : ContextItem
        {
            public TextureHandle mask;
            public override void Reset() => mask = default;
        }

        public WaterOutline()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
        }

        static bool Active(Renderer r, Camera camera) =>
            r && r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy &&
            (camera.cullingMask & (1 << r.gameObject.layer)) != 0;

        public void Enqueue(Camera camera, SkinnedMeshRenderer skin, Renderer surface, Renderer thread)
        {
            body = Active(skin,camera) ? skin : null;
            water = Active(surface,camera) ? surface : null;
            filament = Active(thread,camera) ? thread : null;
            if (!body && !water && !filament) return;
            var source = surface.sharedMaterial;
            if (!source) return;
            if (material != source)
            {
                material = source;
                maskPass = material.FindPass("PlayerMask");
                outlinePass = material.FindPass("PlayerOutline");
            }
            if (maskPass<0 || outlinePass<0) return;
            var renderer = camera.GetUniversalAdditionalCameraData().scriptableRenderer;
            stroke.source = material;
            stroke.index = outlinePass;
            renderer.EnqueuePass(this);
            renderer.EnqueuePass(stroke);
        }

        sealed class MaskData
        {
            public TextureHandle depth;
            public SkinnedMeshRenderer body;
            public Renderer water, filament;
            public Material material;
            public int pass;
        }

        sealed class OutlineData
        {
            public TextureHandle mask;
            public Material material;
            public int pass;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var target = frameData.Get<UniversalCameraData>().cameraTargetDescriptor;
            var mask = graph.CreateTexture(new TextureDesc(target.width,target.height) {
                name = "Player silhouette", format = GraphicsFormat.R8_UNorm,
                clearBuffer = true, clearColor = Color.clear
            });
            frameData.Create<Silhouette>().mask = mask;
            using (var builder = graph.AddRasterRenderPass<MaskData>("Player visibility",out var data))
            {
                data.material = material;
                data.pass = maskPass;
                data.body = body;
                data.water = water;
                data.filament = filament;
                // The depth prepass used by SSAO omits the course shaders.
                // Read the actual depth buffer after all opaque draws instead.
                data.depth = resources.activeDepthTexture;
                builder.UseTexture(data.depth);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderAttachment(mask,0);
                builder.SetRenderFunc(static (MaskData d, RasterGraphContext context) =>
                {
                    context.cmd.SetGlobalTexture(SceneDepth,d.depth,RenderTextureSubElement.Depth);
                    if (d.body)
                        for (int i=0; i<d.body.sharedMesh.subMeshCount; i++)
                            context.cmd.DrawRenderer(d.body,d.material,i,d.pass);
                    if (d.water) context.cmd.DrawRenderer(d.water,d.material,0,d.pass);
                    if (d.filament) context.cmd.DrawRenderer(d.filament,d.material,0,d.pass);
                });
            }
        }

        sealed class Stroke : ScriptableRenderPass
        {
            public Material source;
            public int index;

            public Stroke() => renderPassEvent = RenderPassEvent.AfterRenderingTransparents;

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var mask = frameData.Get<Silhouette>().mask;
                var resources = frameData.Get<UniversalResourceData>();
                using var builder = graph.AddRasterRenderPass<OutlineData>("Player outline",out var data);
                data.mask = mask;
                data.material = source;
                data.pass = index;
                builder.UseTexture(mask);
                builder.SetRenderAttachment(resources.activeColorTexture,0,AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (OutlineData d, RasterGraphContext context) =>
                    Blitter.BlitTexture(context.cmd,d.mask,new Vector4(1,1,0,0),d.material,d.pass));
            }
        }
    }
}
