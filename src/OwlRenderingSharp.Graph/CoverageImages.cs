using OwlRenderingSharp.Gpu;

namespace OwlRenderingSharp.Graph;

/// <summary>The images the alpha of a transparent picture is made from, at the size of the supersampled draw.</summary>
/// <remarks>
/// <see cref="Mask"/> holds in its alpha the share of each pixel the model covers. <see cref="Surfaces"/> is the depth of the shapes that blend, which stays at the far plane where there is
/// none. Both are released when this is disposed.
/// </remarks>
public sealed class CoverageImages(GpuDevice device, int width, int height) : IDisposable
{
    public GpuTexture Mask { get; } = GpuTexture.Target(device, "snapshot coverage", GpuFormat.Rgba8, width, height);

    public GpuTexture Surfaces { get; } = GpuTexture.Target(device, "snapshot coverage surfaces", GpuFormat.Depth32F, width, height);

    public void Dispose()
    {
        Surfaces.Dispose();
        Mask.Dispose();
    }
}
