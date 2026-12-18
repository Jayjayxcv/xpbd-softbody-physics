using NUnit.Framework;
using UnityEngine;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// The box mesher produces what the physics tests assume: tets that fill the box
    /// exactly, all positive once oriented, and a closed surface wound outward.
    /// </summary>
    public class MesherTests
    {
        [TestCase(0f)]
        [TestCase(0.6f)]
        public void BoxMesh_TetsFillIt_AndSurfaceIsClosedAndOutward(float rounding)
        {
            var size = new Vector3(0.3f, 0.6f, 0.4f);
            var cells = new Vector3Int(3, 5, 4);
            TetMesh mesh = BoxTetMesher.Build(size, cells, rounding);

            Assert.AreEqual(cells.x * cells.y * cells.z * 5, mesh.TetCount);

            // Sum of |tet volume|; every tet must be non-degenerate.
            float tetVolume = 0f;
            for (int t = 0; t < mesh.TetCount; t++)
            {
                Vector3 p0 = mesh.positions[mesh.tets[4 * t]],     p1 = mesh.positions[mesh.tets[4 * t + 1]];
                Vector3 p2 = mesh.positions[mesh.tets[4 * t + 2]], p3 = mesh.positions[mesh.tets[4 * t + 3]];
                float v = Mathf.Abs(Xpbd.TetVolume(p0, p1, p2, p3));
                Assert.Greater(v, 1e-9f, $"degenerate tet {t}");
                tetVolume += v;
            }

            // Volume enclosed by the surface (divergence theorem). Equal to the tet volume only
            // if the surface is closed; positive only if it is wound outward.
            float enclosed = 0f;
            for (int i = 0; i < mesh.surface.Length; i += 3)
                enclosed += Vector3.Dot(mesh.positions[mesh.surface[i]],
                                        Vector3.Cross(mesh.positions[mesh.surface[i + 1]],
                                                      mesh.positions[mesh.surface[i + 2]])) / 6f;

            Assert.AreEqual(tetVolume, enclosed, 1e-4f * tetVolume, "surface not closed or not outward");
            if (rounding == 0f)
            {
                Assert.AreEqual(size.x * size.y * size.z, tetVolume, 1e-5f, "tets do not fill the box");
                int expectedTris = 4 * (cells.x * cells.y + cells.y * cells.z + cells.x * cells.z);
                Assert.AreEqual(expectedTris, mesh.surface.Length / 3);
            }
        }
    }
}
