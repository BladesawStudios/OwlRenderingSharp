using OwlRenderingSharp.Gpu;

namespace OwlRenderingSharp.Graph;

/// <summary>Gives a snapshot a transparent background: the share of each output pixel the model covers becomes its alpha.</summary>
/// <remarks>
/// <see cref="Mask"/> writes one where the depth image of the view has geometry and zero where it has none, at the size of the supersampled draw. The shapes that blend are not in that image, so they
/// are then drawn over the mask with the state <see cref="SurfaceState"/> gives them, into a <see cref="CoverageImages"/>. <see cref="Apply"/> averages the mask over the supersampling block of each
/// output pixel for its alpha. Where a blended surface lies the alpha is no less than the brightest channel of the colour, so light that is only added to what is behind keeps its brightness. The
/// colour (drawn over black, so premultiplied) is divided by that alpha to give straight colour, so edges carry no dark fringe. It owns its programs and is used from the GL thread only.
/// </remarks>
public sealed class CoverageAlphaPass : IDisposable
{
    private const string MaskSource = """
        #version 450 core
        layout (binding = 0) uniform sampler2D depthImage;
        in vec2 uv;
        out vec4 color;
        void main()
        {
            color = vec4(texelFetch(depthImage, ivec2(gl_FragCoord.xy), 0).r < 1.0 ? 1.0 : 0.0);
        }
        """;

    private const string ApplySource = """
        #version 450 core
        layout (binding = 0) uniform sampler2D colorImage;
        layout (binding = 1) uniform sampler2D maskImage;
        layout (binding = 2) uniform sampler2D surfaceDepth;
        layout (std140, binding = 0) uniform Params { vec4 settings; };
        in vec2 uv;
        out vec4 color;
        void main()
        {
            ivec2 pixel = ivec2(gl_FragCoord.xy);
            int factor = int(settings.x);
            float covered = 0.0;
            bool blended = false;
            for (int j = 0; j < factor; j++)
                for (int i = 0; i < factor; i++)
                {
                    ivec2 texel = pixel * factor + ivec2(i, j);
                    covered += texelFetch(maskImage, texel, 0).a;
                    blended = blended || texelFetch(surfaceDepth, texel, 0).r < 1.0;
                }
            float alpha = covered / float(factor * factor);
            vec3 rgb = texelFetch(colorImage, pixel, 0).rgb;
            if (blended) alpha = max(alpha, max(rgb.r, max(rgb.g, rgb.b)));
            color = vec4(alpha > 0.0 ? min(rgb / alpha, vec3(1.0)) : vec3(0.0), alpha);
        }
        """;

    private readonly GpuDevice _device;
    private readonly GpuScreenPass _mask, _apply;

    public CoverageAlphaPass(GpuDevice device)
    {
        _device = device;
        _mask = new GpuScreenPass(device, "coverage mask", MaskSource);
        _apply = new GpuScreenPass(device, "coverage alpha", ApplySource);
    }

    public void Mask(GpuTexture viewDepth, GpuFramebuffer target) => _mask.Run(target, [viewDepth.Handle]);

    // The state a shape that blends is drawn over the mask with: only the alpha of the mask is written, and the shape leaves its depth wherever it is. A surface that lets through one minus
    // its alpha adds that alpha to the coverage; any other only adds light, and leaves the coverage as it is.
    public static DrawState SurfaceState(DrawState material)
    {
        bool hides = material.Blend.RgbDestination == BlendFactor.OneMinusSrcAlpha;
        BlendState blend = BlendState.Off with
        {
            Enabled = true,
            AlphaSource = hides ? BlendFactor.One : BlendFactor.Zero,
            AlphaDestination = hides ? BlendFactor.OneMinusSrcAlpha : BlendFactor.One,
        };
        return material with { DepthTest = true, DepthWrite = true, DepthFunc = DepthFunc.Always, Blend = blend, Channels = ColorMask.Alpha };
    }

    public void Apply(GpuTexture color, CoverageImages coverage, int factor, GpuFramebuffer target)
    {
        using GpuBuffer parameters = new(_device, "coverage alpha parameters", 16);
        parameters.Write<float>([factor, 0f, 0f, 0f]);
        _apply.Run(target, [color.Handle, coverage.Mask.Handle, coverage.Surfaces.Handle], parameters);
    }

    public void Dispose()
    {
        _apply.Dispose();
        _mask.Dispose();
    }
}
