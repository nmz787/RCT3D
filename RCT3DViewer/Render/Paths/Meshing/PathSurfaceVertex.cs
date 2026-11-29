using System.Numerics;
using System.Runtime.InteropServices;

namespace RCT3D.Render.Paths.Meshing;

[StructLayout(LayoutKind.Sequential)]
internal readonly struct PathSurfaceVertex(Vector3 position, Vector3 normal, Vector2 texCoord, uint descriptorIndex, uint layer)
{
    public readonly Vector3 Position = position;
    public readonly Vector3 Normal = normal;
    public readonly Vector2 TextureCoordinate = texCoord;
    public readonly uint DescriptorIndex = descriptorIndex;
    public readonly uint Layer = layer;
}
