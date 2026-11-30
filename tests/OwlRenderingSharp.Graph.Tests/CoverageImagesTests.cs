using OwlRenderingSharp.Gpu;

namespace OwlRenderingSharp.Graph.Tests;

[Collection(GlCollection.Name)]
public class CoverageImagesTests(GlFixture gl)
{
    [SkippableFact]
    public void BothImagesHaveTheSizeAndFormatAsked() => gl.Require().Run(device =>
    {
        using CoverageImages images = new(device, 8, 4);
        Assert.Equal((GpuFormat.Rgba8, 8, 4), (images.Mask.Format, images.Mask.Width, images.Mask.Height));
        Assert.Equal((GpuFormat.Depth32F, 8, 4), (images.Surfaces.Format, images.Surfaces.Width, images.Surfaces.Height));
        return true;
    });
}
