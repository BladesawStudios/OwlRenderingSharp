using System.Numerics;
using BfShaderSharp.Pack.Records;
using OwlRenderingSharp.Graph;

namespace OwlRenderingSharp.Games.Oot.Viewing;

/// <summary>How a scene's model stands and what of it is drawn: the host's pose, and the shapes it and the host leave out.</summary>
/// <remarks>The material names the host knows come from <paramref name="materialName"/>, by the material's position in the model. It is used from the GL thread only.</remarks>
internal sealed class ScenePose(ModelResources model, RenderServices services, OotBlockProfile profile, Func<int, string> materialName)
{
    private readonly MaterialPoser[] _materials = [.. model.Materials.Select(m => new MaterialPoser(services, m))];
    private IReadOnlySet<string> _hiddenMaterials = new HashSet<string>();
    private IReadOnlySet<string>? _shapes;
    private ModelPose? _pose;

    // The model without the shapes left out, or null when every shape is drawn.
    public ModelResources? Visible { get; private set; }

    public void Hide(IReadOnlySet<string> hiddenMaterials, IReadOnlySet<string>? shapes)
    {
        (_hiddenMaterials, _shapes) = (hiddenMaterials, shapes);
        Show();
    }

    // Takes the pose on, or off for null; false when it is the one already on.
    public bool Take(ModelPose? pose)
    {
        if (ReferenceEquals(pose, _pose)) return false;
        _pose = pose;
        profile.Bones = pose is null || pose.Bones.Count == 0 ? null : Worlds(model.Skeleton, pose.Bones);
        ILookup<string, MaterialValue>? values = pose?.Values.ToLookup(v => v.Material);
        ILookup<string, TextureSwap>? textures = pose?.Textures.ToLookup(t => t.Material);
        for (int i = 0; i < _materials.Length; i++)
        {
            string name = materialName(i);
            _materials[i].Pose(values?[name] ?? [], textures?[name] ?? []);
        }

        Show();
        return true;
    }

    // The posed bones in the skeleton's order.
    private static Matrix4x4[] Worlds(SkeletonRecord skeleton, IReadOnlyDictionary<string, Matrix4x4> bones)
    {
        Matrix4x4[] worlds = BindPose.Worlds(skeleton);
        for (int i = 0; i < worlds.Length; i++)
            if (bones.TryGetValue(skeleton.Bones[i].Name, out Matrix4x4 posed)) worlds[i] = posed;
        return worlds;
    }

    private void Show()
    {
        bool Shown(ShapeResources shape) => (_shapes is null || _shapes.Contains(shape.Name)) && !_hiddenMaterials.Contains(materialName(shape.MaterialIndex)) && _pose?.HiddenShapes.Contains(shape.Name) != true;
        Visible = model.Shapes.All(Shown) ? null : new ModelResources(model.Name, model.Skeleton, [.. model.Shapes.Where(Shown)], model.Materials);
    }
}
