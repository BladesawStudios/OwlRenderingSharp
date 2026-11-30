using System.Numerics;
using Silk.NET.OpenGL;
using OwlRenderingSharp.Gpu;

namespace OwlRenderingSharp.Graph;

/// <summary>Draws a model into an offscreen target and reads the pixels back, for tools and tests that want to look at the result.</summary>
/// <remarks>
/// <see cref="Render"/> draws into an 8-bit RGBA colour texture and returns bytes with the light clipped at one; <see cref="RenderHdr"/> draws into 16-bit float and returns the linear
/// colour as floats, for a tone mapper. Both have a 32-bit depth texture, are cleared to the given colour first, and release the target before the call returns. The pixels come back with
/// the top row first (<see cref="RenderSmoothInto"/> writes a texture instead). The model is placed at the origin unless the <see cref="SnapshotScene"/> says otherwise. The storage of the targets stays in the device's
/// <see cref="GpuDevice.Targets"/> for the next picture of the same size.
/// </remarks>
public static class ModelSnapshot
{
    public static byte[] Render(GpuDevice device, ModelDrawer drawer, ModelResources model, Camera camera, int width, int height, Vector4 background, SnapshotScene? scene = null) =>
        Draw(device, drawer, model, camera, width, height, background, scene, GpuFormat.Rgba8, t => t.Download<byte>());

    public static float[] RenderHdr(GpuDevice device, ModelDrawer drawer, ModelResources model, Camera camera, int width, int height, Vector4 background, SnapshotScene? scene = null) =>
        Draw(device, drawer, model, camera, width, height, background, scene, GpuFormat.Rgba16F, t => t.DownloadAsFloats());

    /// <summary>Draws at <paramref name="supersample"/> times the size, tone maps and averages down to the requested size, then smooths the edges with <see cref="FxaaPass"/> unless <paramref name="fxaa"/> is off.</summary>
    public static byte[] RenderSmooth(GpuDevice device, ModelDrawer drawer, ModelResources model, Camera camera, int width, int height, Vector4 background, SnapshotScene? scene = null, PostSettings? post = null, int supersample = 2, bool fxaa = true, GamePostChain? chain = null, bool transparent = false)
    {
        byte[] pixels = [];
        Smooth(device, drawer, model, camera, width, height, background, scene, post, supersample, fxaa, chain, transparent, finished => pixels = TopRowFirst(finished.Download<byte>(), width, height));
        return pixels;
    }

    /// <summary>As <see cref="RenderSmooth"/>, but copied into an RGBA8 texture of the requested size, top row first, with nothing read back.</summary>
    public static void RenderSmoothInto(GpuDevice device, ModelDrawer drawer, ModelResources model, Camera camera, uint destination, int width, int height, Vector4 background, SnapshotScene? scene = null, PostSettings? post = null, int supersample = 2, bool fxaa = true, GamePostChain? chain = null, bool transparent = false) =>
        Smooth(device, drawer, model, camera, width, height, background, scene, post, supersample, fxaa, chain, transparent, finished => CopyTopRowFirst(device, finished, destination));

    // Hands the finished picture, bottom row first, to the caller while its targets are still held.
    private static void Smooth(GpuDevice device, ModelDrawer drawer, ModelResources model, Camera camera, int width, int height, Vector4 background, SnapshotScene? scene, PostSettings? post, int supersample, bool fxaa, GamePostChain? chain, bool transparent, Action<GpuTexture> use)
    {
        device.Targets.NextPicture();
        using GpuTexture hdr = GpuTexture.Target(device, "snapshot hdr", GpuFormat.Rgba16F, width * supersample, height * supersample);
        using CoverageImages? coverage = transparent ? new CoverageImages(device, hdr.Width, hdr.Height) : null;
        DrawInto(device, drawer, model, camera, hdr, background, scene, chain, coverage);
        using GpuTexture resolved = GpuTexture.Target(device, "snapshot resolved", GpuFormat.Rgba8, width, height);
        using GpuFramebuffer resolvedTarget = new(device, "snapshot resolved", [resolved]);
        if (chain is null)
        {
            using ResolvePass resolve = new(device);
            resolve.Run(hdr, supersample, post ?? new PostSettings(), resolvedTarget);
        }
        else
        {
            using GpuTexture display = chain.Run(hdr, post ?? new PostSettings());
            using DownsamplePass downsample = new(device);
            downsample.Run(display, supersample, resolvedTarget);
        }
        GpuTexture finished = resolved;
        using GpuTexture smoothed = GpuTexture.Target(device, "snapshot smoothed", GpuFormat.Rgba8, width, height);
        if (fxaa)
        {
            using GpuFramebuffer smoothedTarget = new(device, "snapshot smoothed", [smoothed]);
            using (FxaaPass pass = new(device)) pass.Run(resolved, smoothedTarget);
            finished = smoothed;
        }

        if (coverage is null)
        {
            use(finished);
            return;
        }

        using GpuTexture withAlpha = GpuTexture.Target(device, "snapshot alpha", GpuFormat.Rgba8, width, height);
        using GpuFramebuffer alphaTarget = new(device, "snapshot alpha", [withAlpha]);
        using (CoverageAlphaPass alpha = new(device)) alpha.Apply(finished, coverage, supersample, alphaTarget);
        use(withAlpha);
    }

    private static T[] Draw<T>(GpuDevice device, ModelDrawer drawer, ModelResources model, Camera camera, int width, int height, Vector4 background, SnapshotScene? scene, GpuFormat format, Func<GpuTexture, T[]> read)
        where T : unmanaged
    {
        device.Targets.NextPicture();
        using GpuTexture color = GpuTexture.Target(device, "snapshot color", format, width, height);
        DrawInto(device, drawer, model, camera, color, background, scene);
        return TopRowFirst(read(color), width, height);
    }

    private static void DrawInto(GpuDevice device, ModelDrawer drawer, ModelResources model, Camera camera, GpuTexture color, Vector4 background, SnapshotScene? scene, GamePostChain? chain = null, CoverageImages? coverage = null)
    {
        scene ??= new SnapshotScene();
        int width = color.Width, height = color.Height;
        Matrix4x4 world = scene.Placement ?? Matrix4x4.Identity;
        GpuCommands commands = new(device);
        using GpuTexture viewDepth = GpuTexture.Target(device, "snapshot view depth", GpuFormat.Depth32F, width, height);
        RenderViewDepth(device, drawer, model, camera, color, viewDepth, world, commands);
        using ViewDepthBuffers views = new(device, width, height);
        views.Resolve(viewDepth, camera);
        Dictionary<string, FrameTexture> textures = new(scene.Textures ?? new Dictionary<string, FrameTexture>());
        foreach ((string name, FrameTexture texture) in views.Textures) textures[name] = texture;
        // The game's screen-space occlusion goes in the red channel of the shadow prepass, where its shading programs read it.
        using GpuTexture? open = scene.OcclusionStrength > 0f && chain is not null ? chain.Occlusion(viewDepth, camera, new SsaoSettings(Radius: scene.OcclusionRadius)) : null;
        using ShadowPrepass? prepass = scene.Shadows is not null ? CastShadows(device, drawer, model, camera, viewDepth, scene, world, open) : open is not null ? OcclusionOnly(device, camera, viewDepth, open, scene.OcclusionStrength) : null;
        if (prepass is not null) textures[ShadowPrepass.SamplerName] = prepass.Texture;
        scene = scene with { Textures = textures };
        using GpuTexture depth = GpuTexture.Target(device, "snapshot depth", GpuFormat.Depth32F, width, height);
        ModelResources? skin = scene.Subsurface is null ? null : Skin(model, scene.SkinMaterials);
        bool effects = ScreenEffects.Needed(scene, chain is not null, skin is not null);
        using GpuTexture? lit = effects ? GpuTexture.Target(device, "snapshot lit", color.Format, width, height) : null;
        using GpuFramebuffer target = new(device, "snapshot", [lit ?? color], depth);
        commands.UseZeroToOneDepth();
        commands.Target(target, width, height);
        commands.Clear(background.X, background.Y, background.Z, background.W);
        drawer.Draw(model, scene.Frame(camera, width, height), world);
        device.Check("ModelSnapshot.Render", model.Name);
        if (coverage is not null) Cover(device, drawer, model, scene.Frame(camera, width, height), world, viewDepth, coverage, commands);
        if (!effects) return;
        using GpuTexture? skinDepth = skin is null ? null : GpuTexture.Target(device, "snapshot skin depth", GpuFormat.Depth32F, width, height);
        if (skin is not null) RenderViewDepth(device, drawer, skin, camera, color, skinDepth!, world, commands);
        new ScreenEffects(device).Run(lit!, viewDepth, skinDepth, camera, scene, chain is not null, color);
    }

    // One where the view has depth, and over that what the shapes that blend add.
    private static void Cover(GpuDevice device, ModelDrawer drawer, ModelResources model, FrameInfo frame, Matrix4x4 world, GpuTexture viewDepth, CoverageImages coverage, GpuCommands commands)
    {
        using GpuFramebuffer target = new(device, "snapshot coverage", [coverage.Mask], coverage.Surfaces);
        commands.Target(target, coverage.Mask.Width, coverage.Mask.Height);
        commands.Clear(0f, 0f, 0f, 0f);
        using (CoverageAlphaPass mask = new(device)) mask.Mask(viewDepth, target);
        drawer.DrawBlended(model, frame, world, CoverageAlphaPass.SurfaceState);
        device.Check("ModelSnapshot.Cover", model.Name);
    }

    // The shapes whose material names mark them as skin, as a model of their own; null when there are none.
    private static ModelResources? Skin(ModelResources model, IReadOnlyList<string>? markers)
    {
        if (markers is null) return null;
        ShapeResources[] shapes = [.. model.Shapes.Where(s => markers.Any(m => model.Materials[s.MaterialIndex].Name.Contains(m, StringComparison.Ordinal)))];
        return shapes.Length == 0 ? null : new ModelResources(model.Name, model.Skeleton, shapes, model.Materials);
    }

    // The depth image of the view: the opaque shapes drawn with no colour, into a scratch colour target.
    private static void RenderViewDepth(GpuDevice device, ModelDrawer drawer, ModelResources model, Camera camera, GpuTexture scratch, GpuTexture viewDepth, Matrix4x4 world, GpuCommands commands)
    {
        using GpuFramebuffer depthTarget = new(device, "snapshot view depth", [scratch], viewDepth);
        commands.UseZeroToOneDepth();
        commands.Target(depthTarget, scratch.Width, scratch.Height);
        commands.Clear(0f, 0f, 0f, 0f);
        drawer.Draw(model, new FrameInfo(camera, scratch.Width, scratch.Height), world, new PassPlan([RenderPass.ZPrepass]));
    }

    // Renders the cascades from the sun and resolves the screen-space shadow mask from them and the view depth.
    private static ShadowPrepass CastShadows(GpuDevice device, ModelDrawer drawer, ModelResources model, Camera camera, GpuTexture viewDepth, SnapshotScene scene, Matrix4x4 world, GpuTexture? occlusion)
    {
        ShadowMap shadows = scene.Shadows!;
        shadows.Render(camera, (float)viewDepth.Width / viewDepth.Height, scene.ToSun, scene.ShadowDistance, light => drawer.Draw(model, light, world, PassPlan.Shadow));
        ShadowPrepass prepass = new(device, viewDepth.Width, viewDepth.Height);
        prepass.Resolve(viewDepth, camera, shadows, occlusion: occlusion, occlusionStrength: scene.OcclusionStrength);
        return prepass;
    }

    private static ShadowPrepass OcclusionOnly(GpuDevice device, Camera camera, GpuTexture viewDepth, GpuTexture occlusion, float strength)
    {
        ShadowPrepass prepass = new(device, viewDepth.Width, viewDepth.Height);
        prepass.Resolve(viewDepth, camera, occlusion, strength);
        return prepass;
    }

    private static void CopyTopRowFirst(GpuDevice device, GpuTexture source, uint destination)
    {
        using GpuFramebuffer read = new(device, "snapshot copy", [source]);
        GL gl = device.Gl;
        uint draw = gl.CreateFramebuffer();
        gl.NamedFramebufferTexture(draw, FramebufferAttachment.ColorAttachment0, destination, 0);
        gl.Disable(EnableCap.ScissorTest);
        gl.BlitNamedFramebuffer(read.Handle, draw, 0, 0, source.Width, source.Height, 0, source.Height, source.Width, 0, ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
        gl.DeleteFramebuffer(draw);
        device.Check("ModelSnapshot.Copy");
    }

    private static T[] TopRowFirst<T>(T[] pixels, int width, int height)
    {
        T[] flipped = new T[pixels.Length];
        int row = width * 4;
        for (int y = 0; y < height; y++) Array.Copy(pixels, (height - 1 - y) * row, flipped, y * row, row);
        return flipped;
    }
}
