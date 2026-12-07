using Godot;
using Xianxia.Client.MotionEditing;

namespace Xianxia.Client.UI;

/// <summary>白模视口和生成取景共用一台正交相机。</summary>
internal sealed class MotionFinder
{
    private static readonly (int Start, int End, float Radius)[] Segments =
    [
        (0, 1, .15f), (1, 2, .10f), (2, 3, .055f),
        (1, 4, .08f), (4, 5, .06f), (5, 6, .046f),
        (0, 7, .09f), (7, 8, .08f), (8, 9, .065f),
        (1, 10, .08f), (10, 11, .06f), (11, 12, .046f),
        (0, 13, .09f), (13, 14, .08f), (14, 15, .065f)
    ];
    private readonly Node3D mannequin = new() { Visible = false };
    private readonly MeshInstance3D[] mesh = new MeshInstance3D[Segments.Length + FbxMotionSource.JointNames.Length];
    internal readonly SubViewport Viewport = new() { OwnWorld3D = true, Size = ProjectedPose.FrameSize, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
    internal readonly Node3D SourceHost = new();
    internal readonly Camera3D Camera = new() { Projection = Camera3D.ProjectionType.Orthogonal, Current = true };
    internal float Yaw = -90, Pitch, BaseSize = 3, OrbitSize = 3;
    private Vector3 center;
    private float height = 1.7f;

    internal MotionFinder(TextureRect panel)
    {
        panel.AddChild(Viewport);
        panel.Texture = Viewport.GetTexture();
        Viewport.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new("223131"),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new("c9d7d9"), AmbientLightEnergy = .75f
            }
        });
        Viewport.AddChild(SourceHost);
        Viewport.AddChild(mannequin);
        Viewport.AddChild(Camera);
        var light = new DirectionalLight3D { RotationDegrees = new(-32, -60, 0), LightEnergy = .88f };
        Viewport.AddChild(light);
        var primitive = new SphereMesh { RadialSegments = 16, Rings = 8 };
        var material = new StandardMaterial3D { AlbedoColor = new("efeee7"), Roughness = .85f };
        for (int i = 0; i < mesh.Length; i++)
        {
            mesh[i] = new() { Mesh = primitive, MaterialOverride = material };
            mannequin.AddChild(mesh[i]);
        }
    }

    internal void Frame(Transform3D[] joints)
    {
        float floor = Mathf.Min(joints[9].Origin.Y, joints[15].Origin.Y);
        height = Mathf.Max(.05f, (joints[3].Origin.Y - floor) * 1.13f);
        center = joints[0].Origin with { Y = floor + height * .72f };
        var across = joints[10].Origin - joints[4].Origin;
        Yaw = new Vector2(across.X, across.Z).LengthSquared() > .000001f
            ? Mathf.RadToDeg(Mathf.Atan2(across.X, across.Z)) : -90;
        Pitch = 0;
        OrbitSize = BaseSize = height * ProjectedPose.FrameSize.Y / 234f;
        PositionCamera();
    }

    internal void PositionCamera()
    {
        float yaw = Mathf.DegToRad(Yaw);
        float pitch = Mathf.DegToRad(Pitch);
        var direction = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
        Camera.Size = OrbitSize;
        Camera.Position = center + direction * Mathf.Max(20f, height * 10);
        Camera.LookAt(center);
    }

    internal void Show(Transform3D[] joints)
    {
        mannequin.Visible = true;
        Viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        for (int i = 0; i < Segments.Length; i++)
        {
            var (start, end, radius) = Segments[i];
            Vector3 a = joints[start].Origin;
            Vector3 b = joints[end].Origin;
            var span = b - a;
            float length = span.Length();
            var orientation = length < .00001f ? Basis.Identity : new Basis(new Quaternion(Vector3.Up, span / length));
            float width = height * radius;
            mesh[i].Transform = new(orientation * Basis.FromScale(new(width, length + width * .4f, width)), (a + b) / 2);
        }
        for (int i = 0; i < joints.Length; i++)
        {
            float size = height * (i == 3 ? .15f : .053f);
            mesh[i + Segments.Length].Transform = new(Basis.FromScale(new(size, size * (i == 3 ? 1.25f : 1), size)), joints[i].Origin);
        }
    }

    internal void Hide()
    {
        mannequin.Visible = false;
        Viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }
}
