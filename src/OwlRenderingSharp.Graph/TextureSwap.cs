namespace OwlRenderingSharp.Graph;

/// <summary>A texture, named as the packs name it, for one shader sampler of a material to take.</summary>
public readonly record struct TextureSwap(string Material, string Sampler, string Texture);
