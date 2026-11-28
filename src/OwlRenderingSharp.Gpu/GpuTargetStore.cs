using Silk.NET.OpenGL;

namespace OwlRenderingSharp.Gpu;

/// <summary>The storage of released render targets, kept so the next picture of the same size does not allocate it again.</summary>
/// <remarks>
/// A target is taken with <see cref="GpuTexture.Target"/> and returns here when disposed, still holding what was last drawn in it. <see cref="NextPicture"/>
/// marks where a picture begins and deletes whatever the picture before it released or kept and nothing took, so sizes no longer drawn are not held. It is used
/// from the GL thread only.
/// </remarks>
public sealed class GpuTargetStore
{
    private readonly GL _gl;

    // What was released since the current picture began, and what the picture before released that this one has not taken.
    private Dictionary<(GpuFormat Format, int Width, int Height), Stack<uint>> _released = [], _held = [];

    internal GpuTargetStore(GL gl) => _gl = gl;

    public int Count => _released.Values.Sum(s => s.Count) + _held.Values.Sum(s => s.Count);

    public void NextPicture()
    {
        foreach (uint handle in _held.Values.SelectMany(s => s)) _gl.DeleteTexture(handle);
        _held.Clear();
        (_held, _released) = (_released, _held);
    }

    // The storage of a released target of this shape, or zero when there is none.
    internal uint Take(GpuFormat format, int width, int height)
    {
        (GpuFormat, int, int) shape = (format, width, height);
        if (_released.TryGetValue(shape, out Stack<uint>? released) && released.TryPop(out uint handle)) return handle;
        return _held.TryGetValue(shape, out Stack<uint>? held) && held.TryPop(out handle) ? handle : 0;
    }

    internal void Keep(GpuFormat format, int width, int height, uint handle)
    {
        if (!_released.TryGetValue((format, width, height), out Stack<uint>? kept)) _released[(format, width, height)] = kept = new Stack<uint>();
        kept.Push(handle);
    }
}
