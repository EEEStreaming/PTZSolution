using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace PTZPadController.PresentationLayer.Simulation
{
    /// <summary>
    /// Builds a <see cref="MeshGeometry3D"/> from simple primitives (quads, boxes, tubes, spheres).
    /// Front faces are counter-clockwise seen from outside, as WPF expects.
    /// </summary>
    internal sealed class MeshBuilder
    {
        private readonly Point3DCollection m_Positions = new Point3DCollection();
        private readonly Vector3DCollection m_Normals = new Vector3DCollection();
        private readonly PointCollection m_TextureCoordinates = new PointCollection();
        private readonly Int32Collection m_Indices = new Int32Collection();

        public bool IsEmpty => m_Indices.Count == 0;

        /// <summary>Flat quad. p0 bottom-left, p1 bottom-right, p2 top-right, p3 top-left, seen from the front.</summary>
        public void AddQuad(Point3D p0, Point3D p1, Point3D p2, Point3D p3)
        {
            var n = Vector3D.CrossProduct(p1 - p0, p3 - p0);
            n.Normalize();
            AddQuad(p0, p1, p2, p3, n, n, n, n);
        }

        public void AddQuad(Point3D p0, Point3D p1, Point3D p2, Point3D p3, Vector3D n0, Vector3D n1, Vector3D n2, Vector3D n3)
        {
            int i = m_Positions.Count;
            m_Positions.Add(p0); m_Positions.Add(p1); m_Positions.Add(p2); m_Positions.Add(p3);
            m_Normals.Add(n0); m_Normals.Add(n1); m_Normals.Add(n2); m_Normals.Add(n3);
            m_TextureCoordinates.Add(new Point(0, 1)); m_TextureCoordinates.Add(new Point(1, 1));
            m_TextureCoordinates.Add(new Point(1, 0)); m_TextureCoordinates.Add(new Point(0, 0));
            m_Indices.Add(i); m_Indices.Add(i + 1); m_Indices.Add(i + 2);
            m_Indices.Add(i); m_Indices.Add(i + 2); m_Indices.Add(i + 3);
        }

        /// <summary>Axis aligned box, <paramref name="bottomCenter"/> is the center of its lower face.</summary>
        public void AddBox(Point3D bottomCenter, double sizeX, double sizeY, double sizeZ)
        {
            double x0 = bottomCenter.X - sizeX / 2, x1 = bottomCenter.X + sizeX / 2;
            double y0 = bottomCenter.Y, y1 = bottomCenter.Y + sizeY;
            double z0 = bottomCenter.Z - sizeZ / 2, z1 = bottomCenter.Z + sizeZ / 2;

            AddQuad(new Point3D(x0, y0, z1), new Point3D(x1, y0, z1), new Point3D(x1, y1, z1), new Point3D(x0, y1, z1)); // +Z
            AddQuad(new Point3D(x1, y0, z0), new Point3D(x0, y0, z0), new Point3D(x0, y1, z0), new Point3D(x1, y1, z0)); // -Z
            AddQuad(new Point3D(x1, y0, z1), new Point3D(x1, y0, z0), new Point3D(x1, y1, z0), new Point3D(x1, y1, z1)); // +X
            AddQuad(new Point3D(x0, y0, z0), new Point3D(x0, y0, z1), new Point3D(x0, y1, z1), new Point3D(x0, y1, z0)); // -X
            AddQuad(new Point3D(x0, y1, z1), new Point3D(x1, y1, z1), new Point3D(x1, y1, z0), new Point3D(x0, y1, z0)); // +Y
            AddQuad(new Point3D(x0, y0, z0), new Point3D(x1, y0, z0), new Point3D(x1, y0, z1), new Point3D(x0, y0, z1)); // -Y
        }

        /// <summary>Tube (cylinder or cone frustum) from <paramref name="start"/> to <paramref name="end"/>, with caps.</summary>
        public void AddTube(Point3D start, Point3D end, double startRadius, double endRadius, int segments = 18)
        {
            var axis = end - start;
            double length = axis.Length;
            if (length <= 0)
                return;
            var a = axis / length;
            var u = Math.Abs(a.Y) < 0.9 ? Vector3D.CrossProduct(a, new Vector3D(0, 1, 0)) : Vector3D.CrossProduct(a, new Vector3D(1, 0, 0));
            u.Normalize();
            var v = Vector3D.CrossProduct(a, u);
            double slope = (startRadius - endRadius) / length;

            for (int k = 0; k < segments; k++)
            {
                double a0 = 2 * Math.PI * k / segments;
                double a1 = 2 * Math.PI * (k + 1) / segments;
                var d0 = u * Math.Cos(a0) + v * Math.Sin(a0);
                var d1 = u * Math.Cos(a1) + v * Math.Sin(a1);
                var n0 = d0 + a * slope; n0.Normalize();
                var n1 = d1 + a * slope; n1.Normalize();

                AddQuad(start + d0 * startRadius, start + d1 * startRadius, end + d1 * endRadius, end + d0 * endRadius, n0, n1, n1, n0);
                if (endRadius > 0)
                    AddTriangle(end, end + d0 * endRadius, end + d1 * endRadius, a);
                if (startRadius > 0)
                    AddTriangle(start, start + d1 * startRadius, start + d0 * startRadius, -a);
            }
        }

        public void AddSphere(Point3D center, double radius, int slices = 18, int stacks = 12)
        {
            int first = m_Positions.Count;
            for (int i = 0; i <= stacks; i++)
            {
                double phi = Math.PI * i / stacks;
                for (int j = 0; j <= slices; j++)
                {
                    double theta = 2 * Math.PI * j / slices;
                    var n = new Vector3D(Math.Sin(phi) * Math.Cos(theta), Math.Cos(phi), -Math.Sin(phi) * Math.Sin(theta));
                    m_Positions.Add(center + n * radius);
                    m_Normals.Add(n);
                    m_TextureCoordinates.Add(new Point((double)j / slices, (double)i / stacks));
                }
            }
            for (int i = 0; i < stacks; i++)
            {
                for (int j = 0; j < slices; j++)
                {
                    int topLeft = first + i * (slices + 1) + j;
                    int bottomLeft = topLeft + slices + 1;
                    m_Indices.Add(bottomLeft); m_Indices.Add(bottomLeft + 1); m_Indices.Add(topLeft + 1);
                    m_Indices.Add(bottomLeft); m_Indices.Add(topLeft + 1); m_Indices.Add(topLeft);
                }
            }
        }

        public MeshGeometry3D ToMesh()
        {
            var mesh = new MeshGeometry3D
            {
                Positions = m_Positions,
                Normals = m_Normals,
                TextureCoordinates = m_TextureCoordinates,
                TriangleIndices = m_Indices
            };
            mesh.Freeze();
            return mesh;
        }

        private void AddTriangle(Point3D p0, Point3D p1, Point3D p2, Vector3D normal)
        {
            int i = m_Positions.Count;
            m_Positions.Add(p0); m_Positions.Add(p1); m_Positions.Add(p2);
            m_Normals.Add(normal); m_Normals.Add(normal); m_Normals.Add(normal);
            m_TextureCoordinates.Add(new Point(0.5, 0.5)); m_TextureCoordinates.Add(new Point(0, 0)); m_TextureCoordinates.Add(new Point(1, 0));
            m_Indices.Add(i); m_Indices.Add(i + 1); m_Indices.Add(i + 2);
        }
    }
}
