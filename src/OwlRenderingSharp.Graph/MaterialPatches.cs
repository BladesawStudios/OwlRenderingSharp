using System.Buffers.Binary;
using BfShaderSharp.Materials;
using BfShaderSharp.Pack.Records;

namespace OwlRenderingSharp.Graph;

/// <summary>Turns parameter words into the bytes a material's uniform block holds for them.</summary>
/// <remarks>
/// A texture matrix is addressed as it is authored, so its words are laid over the material's own transform, which is then baked as the pack's block was. A parameter the block does not hold is left out, and a
/// later word takes a place from an earlier.
/// </remarks>
public static class MaterialPatches
{
    private const byte TexSrt = 30, TexSrtEx = 31;
    private const int TransformBytes = 24;

    public static IReadOnlyList<(int Offset, byte[] Bytes)> Of(MaterialRecord material, UniformLayoutRecord layout, IEnumerable<MaterialValue> values)
    {
        List<(int Offset, byte[] Bytes)> patches = [];
        Dictionary<int, byte[]> transforms = [];
        foreach (MaterialValue value in values)
        {
            int offset = layout.OffsetOf(value.Param);
            if (offset < 0) continue;
            if (material.Params.FirstOrDefault(p => p.Name == value.Param) is { Type: TexSrt or TexSrtEx } param && param.Offset + TransformBytes <= material.ParamData.Length)
            {
                if (!transforms.TryGetValue(offset, out byte[]? authored)) transforms[offset] = authored = material.ParamData.Slice(param.Offset, TransformBytes).ToArray();
                if (value.ByteOffset >= 0 && value.ByteOffset + 4 <= TransformBytes) BinaryPrimitives.WriteUInt32LittleEndian(authored.AsSpan(value.ByteOffset), value.Bits);
                continue;
            }

            byte[] word = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(word, value.Bits);
            patches.Add((offset + value.ByteOffset, word));
        }

        patches.AddRange(transforms.Select(t => (t.Key, TexSrtBake.Bake(t.Value)[..TransformBytes])));
        return patches;
    }
}
