namespace OwlRenderingSharp.Gpu.Tests;

[Collection(GlCollection.Name)]
public class GpuTargetStoreTests(GlFixture gl)
{
    private static uint Draw(GpuDevice device, int width)
    {
        using GpuTexture target = GpuTexture.Target(device, "target", GpuFormat.Rgba8, width, 4);
        return target.Handle;
    }

    [SkippableFact]
    public void AReleasedTargetIsTakenAgainByTheNextPictureOfItsSize()
    {
        gl.Require().Run(device =>
        {
            device.Targets.NextPicture();
            uint first = Draw(device, 4);
            device.Targets.NextPicture();
            Assert.Equal(first, Draw(device, 4));
            Assert.Equal(1, device.Targets.Count);
            return 0;
        });
    }

    [SkippableFact]
    public void TargetsHeldAtOnceAreDifferentTextures()
    {
        gl.Require().Run(device =>
        {
            using GpuTexture one = GpuTexture.Target(device, "one", GpuFormat.Rgba8, 4, 4);
            using GpuTexture two = GpuTexture.Target(device, "two", GpuFormat.Rgba8, 4, 4);
            Assert.NotEqual(one.Handle, two.Handle);
            return 0;
        });
    }

    [SkippableFact]
    public void StorageAPictureDidNotTakeIsDroppedAtTheOneAfterIt()
    {
        gl.Require().Run(device =>
        {
            device.Targets.NextPicture();
            device.Targets.NextPicture();
            Draw(device, 8);
            device.Targets.NextPicture();
            Draw(device, 16);
            Assert.Equal(2, device.Targets.Count);
            device.Targets.NextPicture();
            Assert.Equal(1, device.Targets.Count);
            return 0;
        });
    }
}
