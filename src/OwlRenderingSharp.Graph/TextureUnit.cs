namespace OwlRenderingSharp.Graph;

/// <summary>One texture unit a draw sets: the GL texture and sampler objects to bind to it, and the engine name of the sampler for a frame to replace.</summary>
/// <remarks><paramref name="TakesSwap"/> is set for a flat texture's unit, the only kind a material can be given another texture for.</remarks>
public readonly record struct TextureUnit(int Unit, uint Texture, uint Sampler, string ShaderName = "", bool TakesSwap = false);
