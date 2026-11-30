using OwlRenderingSharp.Gpu;

namespace OwlRenderingSharp.Graph.Tests;

[Collection(GlCollection.Name)]
public class CoverageAlphaPassTests(GlFixture gl)
{
    private const int Half = SyntheticImages.Size / 2;

    // The first pixel of the result for a view with geometry at one distance, a blended surface at another and one grey for the colour.
    private byte[] Pixel(float geometry, float surface = SyntheticImages.Far, byte grey = 0) => gl.Require().Run(device =>
    {
        using GpuTexture depth = SyntheticImages.Depth(device, geometry);
        using CoverageImages coverage = new(device, SyntheticImages.Size, SyntheticImages.Size);
        using GpuTexture color = new(device, "color", GpuFormat.Rgba8, Half, Half);
        color.Upload<byte>(Enumerable.Repeat(grey, Half * Half * 4).ToArray());
        using GpuTexture result = new(device, "result", GpuFormat.Rgba8, Half, Half);
        using CoverageAlphaPass pass = new(device);
        using (GpuFramebuffer maskTarget = new(device, "mask", [coverage.Mask])) pass.Mask(depth, maskTarget);
        SyntheticImages.Fill(coverage.Surfaces, surface);
        using GpuFramebuffer target = new(device, "result", [result]);
        pass.Apply(color, coverage, 2, target);
        return result.Download<byte>()[..4];
    });

    [SkippableFact]
    public void GeometryMakesAPixelOpaque() => Assert.Equal(255, Pixel(2f)[3]);

    [SkippableFact]
    public void PixelsWithNothingThereAreTransparentHoweverBright() => Assert.Equal(0, Pixel(SyntheticImages.Far, grey: 128)[3]);

    [SkippableFact]
    public void LightAddedByABlendedSurfaceKeepsItsBrightness()
    {
        byte[] pixel = Pixel(SyntheticImages.Far, surface: 2f, grey: 128);
        Assert.Equal(128, pixel[3]);
        Assert.Equal(255, pixel[0]);
    }

    [Theory]
    [InlineData(BlendFactor.OneMinusSrcAlpha, BlendFactor.One, BlendFactor.OneMinusSrcAlpha)]
    [InlineData(BlendFactor.One, BlendFactor.Zero, BlendFactor.One)]
    public void OnlyASurfaceThatHidesWhatIsBehindAddsToTheCoverage(BlendFactor behind, BlendFactor alphaSource, BlendFactor alphaDestination)
    {
        DrawState material = DrawState.Opaque with { Cull = CullMode.None, DepthWrite = false, Blend = BlendState.Off with { Enabled = true, RgbDestination = behind } };
        DrawState state = CoverageAlphaPass.SurfaceState(material);
        Assert.Equal((alphaSource, alphaDestination), (state.Blend.AlphaSource, state.Blend.AlphaDestination));
        Assert.Equal(ColorMask.Alpha, state.Channels);
        Assert.True(state.DepthWrite);
        Assert.Equal(DepthFunc.Always, state.DepthFunc);
        Assert.Equal(CullMode.None, state.Cull);
    }
}
