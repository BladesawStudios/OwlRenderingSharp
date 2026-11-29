namespace OwlRenderingSharp.Games.Oot.Viewing;

/// <summary>The lighting controls of the pictures.</summary>
public sealed record Look(float SunStrength, float KeyLight, float SunAzimuth, float SunElevation, float Reflections, float Exposure, float Wetness, float FogDensity, float Occlusion, float Subsurface)
{
    public static Look Default { get; } = new(1f, 1f, 0f, 0.7f, 1f, 1f, 0f, 1f, 1f, 0.5f);
}
