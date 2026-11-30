using BfShaderSharp.Pack.Records;

namespace OwlRenderingSharp.Graph.Tests;

public class MaterialPatchesTests
{
    private static readonly UniformLayoutRecord Layout = new("gsys_material", 64, [new UniformOffset("color", 16), new UniformOffset("tex_srt", 32)]);

    // A material whose parameter data holds an unmoved texture transform of mode 0 and unit scale.
    private static MaterialRecord Material()
    {
        byte[] data = new byte[24];
        BitConverter.TryWriteBytes(data.AsSpan(4), 1f);
        BitConverter.TryWriteBytes(data.AsSpan(8), 1f);
        return new MaterialRecord("", "", 0, 0, [], [], [], [], [new ParamRecord("tex_srt", 30, 0)], data, -1, -1);
    }

    private static float Float(byte[] bytes, int at) => BitConverter.ToSingle(bytes, at);

    [Fact]
    public void AWordGoesToItsPlaceInsideItsParameterAndAnUnknownOneIsLeftOut()
    {
        var patches = MaterialPatches.Of(Material(), Layout, [new MaterialValue("m", "color", 4, BitConverter.SingleToUInt32Bits(0.5f)), new MaterialValue("m", "absent", 0, 1)]);
        var patch = Assert.Single(patches);
        Assert.Equal((20, 0.5f), (patch.Offset, Float(patch.Bytes, 0)));
    }

    [Fact]
    public void TransformWordsAreLaidOverTheAuthoredTransformAndBakedTogether()
    {
        var patches = MaterialPatches.Of(Material(), Layout,
            [new MaterialValue("m", "tex_srt", 16, BitConverter.SingleToUInt32Bits(0.25f)), new MaterialValue("m", "tex_srt", 4, BitConverter.SingleToUInt32Bits(2f))]);
        var patch = Assert.Single(patches);
        Assert.Equal((32, 24), (patch.Offset, patch.Bytes.Length));
        Assert.Equal(2f, Float(patch.Bytes, 0));
        Assert.Equal(1f, Float(patch.Bytes, 12));
        // Scale about the centre of the texture, then the translation: 2 * (-0.5 + 0.5 - 0.25).
        Assert.Equal(-0.5f, Float(patch.Bytes, 16), 5);
    }
}
