using BfShaderSharp.Pack.Records;

namespace OwlRenderingSharp.Graph;

/// <summary>Writes a pose's parameter words and texture swaps over one material, and takes them off again.</summary>
/// <remarks>Only the bytes it wrote are put back, from the block as the pack prepared it, so what else was written into the block stays. It is used from the GL thread only.</remarks>
public sealed class MaterialPoser(RenderServices services, MaterialResources material)
{
    private readonly Dictionary<string, uint?> _textures = [];
    private readonly List<(int Offset, int Length)> _written = [];
    private byte[]? _prepared;
    private UniformLayoutRecord? _layout;

    /// <summary>Shows the material with these words and swaps and no earlier ones; given none, as it was prepared.</summary>
    public void Pose(IEnumerable<MaterialValue> values, IEnumerable<TextureSwap> swaps)
    {
        Write([.. values]);
        Swap(swaps);
    }

    private void Write(IReadOnlyList<MaterialValue> values)
    {
        MaterialRecord record = material.Record;
        if (material.Block is not { } block || record.Block == default || record.Layout == default) return;
        if (values.Count == 0 && _written.Count == 0) return;
        _prepared ??= services.Content.Bytes(record.Block);
        _layout ??= services.Content.UniformLayout(record.Layout);

        foreach ((int offset, int length) in _written) block.Write<byte>(_prepared.AsSpan(offset, length), offset);
        _written.Clear();
        int size = Math.Min(_prepared.Length, block.ByteSize);
        foreach ((int offset, byte[] bytes) in MaterialPatches.Of(record, _layout, values))
        {
            if (offset < 0 || offset + bytes.Length > size) continue;
            block.Write<byte>(bytes, offset);
            _written.Add((offset, bytes.Length));
        }
    }

    // A texture no pack holds leaves its sampler as prepared.
    private void Swap(IEnumerable<TextureSwap> swaps)
    {
        Dictionary<string, uint> swapped = [];
        foreach (TextureSwap swap in swaps)
            if (Texture(swap.Texture) is { } handle) swapped[swap.Sampler] = handle;
        material.Swapped = swapped.Count == 0 ? null : swapped;
    }

    private uint? Texture(string name)
    {
        if (!_textures.TryGetValue(name, out uint? handle))
            _textures[name] = handle = services.Content.FindTexture(name) is { } record ? services.Resources.Texture(name, record).Handle : null;
        return handle;
    }
}
