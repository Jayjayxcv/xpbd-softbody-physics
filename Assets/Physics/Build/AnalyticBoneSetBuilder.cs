using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// Collects bones and their pieces, then sizes the set's flat arrays once.
    /// Pieces are given in the bone's local frame. A piece's blend width applies where it
    /// joins the pieces added before it in the same bone, so add the largest piece first.
    /// </summary>
    public sealed class AnalyticBoneSetBuilder
    {
        readonly List<BonePiece> _pieces = new List<BonePiece>();
        readonly List<BoneBody>  _bodies = new List<BoneBody>();
        readonly List<Vector3>   _triangles = new List<Vector3>();
        readonly List<Vector3>   _planeNormals = new List<Vector3>();
        readonly List<float>     _planeOffsets = new List<float>();

        Vector3 _min, _max;
        int _first = -1;

        /// <summary>Start a new bone. Returns its body index.</summary>
        public int BeginBody()
        {
            CloseBody();
            _first = _pieces.Count;
            _min = Vector3.positiveInfinity;
            _max = Vector3.negativeInfinity;
            return _bodies.Count;
        }

        /// <summary>Each Add returns the piece's id within its bone.</summary>
        public int AddSphere(Vector3 centre, float radius, float blend = 0f)
        {
            Grow(centre, radius);
            return Add(new BonePiece { shape = PieceShape.Sphere, a = centre, b = centre, radius = radius, blend = blend });
        }

        public int AddCapsule(Vector3 a, Vector3 b, float radius, float blend = 0f)
        {
            Grow(a, radius); Grow(b, radius);
            return Add(new BonePiece { shape = PieceShape.Capsule, a = a, b = b, radius = radius, blend = blend });
        }

        /// <summary>
        /// A cylinder with rounded edges. `outerRadius` and `outerHalfLength` are the finished
        /// size; the core is smaller by `edgeRadius` all round.
        /// </summary>
        public int AddRoundedCylinder(Vector3 centre, Vector3 axis, float outerRadius, float outerHalfLength,
                                      float edgeRadius, float blend = 0f)
        {
            if (edgeRadius <= 0f || edgeRadius > outerRadius || edgeRadius > outerHalfLength)
                throw new ArgumentException("edgeRadius must be positive and no larger than the cylinder's radius or half-length");
            axis = axis.normalized;
            Grow(centre, Mathf.Sqrt(outerRadius * outerRadius + outerHalfLength * outerHalfLength));
            return Add(new BonePiece
            {
                shape = PieceShape.RoundedCylinder, a = centre, b = axis,
                halfLength = outerHalfLength - edgeRadius, coreRadius = outerRadius - edgeRadius,
                radius = edgeRadius, blend = blend,
            });
        }

        /// <summary>
        /// A triangular prism with rounded edges, optionally tapering: the core runs from
        /// triangle `start` to triangle `end` (matching corners), inflated by `edgeRadius`.
        /// The two triangles must be parallel and the same shape, so the sides are flat.
        /// </summary>
        public int AddRoundedPrism(Vector3[] start, Vector3[] end, float edgeRadius, float blend = 0f)
        {
            if (start.Length != 3 || end.Length != 3) throw new ArgumentException("a prism needs two triangles");

            Vector3 centroid = Vector3.zero;
            for (int i = 0; i < 3; i++) { centroid += start[i] + end[i]; Grow(start[i], edgeRadius); Grow(end[i], edgeRadius); }
            centroid /= 6f;

            int firstTriangle = _triangles.Count / 3, firstPlane = _planeNormals.Count;
            AddFace(centroid, start[0], start[1], start[2]);
            AddFace(centroid, end[0], end[1], end[2]);
            for (int i = 0; i < 3; i++)
            {
                int j = (i + 1) % 3;
                AddFace(centroid, start[i], start[j], end[j], end[i]);
            }

            // Convex means no corner lies outside any face.
            for (int pl = firstPlane; pl < _planeNormals.Count; pl++)
                for (int i = 0; i < 3; i++)
                    if (Vector3.Dot(_planeNormals[pl], start[i]) - _planeOffsets[pl] > 1e-6f ||
                        Vector3.Dot(_planeNormals[pl], end[i])   - _planeOffsets[pl] > 1e-6f)
                        throw new ArgumentException("prism core is not convex, or a side is not flat");

            return Add(new BonePiece
            {
                shape = PieceShape.RoundedPrism, radius = edgeRadius, blend = blend,
                firstTriangle = firstTriangle, triangleCount = _triangles.Count / 3 - firstTriangle,
                firstPlane = firstPlane, planeCount = _planeNormals.Count - firstPlane,
            });
        }

        public AnalyticBoneSet Build()
        {
            CloseBody();
            var set = new AnalyticBoneSet
            {
                pieces = _pieces.ToArray(),
                bodies = _bodies.ToArray(),
                hullTriangles = _triangles.ToArray(),
                hullPlaneNormals = _planeNormals.ToArray(),
                hullPlaneOffsets = _planeOffsets.ToArray(),
                position = new Vector3[_bodies.Count],
                rotation = new Quaternion[_bodies.Count],
            };
            for (int i = 0; i < set.rotation.Length; i++) set.rotation[i] = Quaternion.identity;
            return set;
        }

        // ── Internals ────────────────────────────────────────────────────────────

        int Add(BonePiece piece)
        {
            if (_first < 0) throw new InvalidOperationException("call BeginBody first");
            if (_pieces.Count - _first >= 32) throw new InvalidOperationException("a bone holds at most 32 pieces (one mask bit each)");
            _pieces.Add(piece);
            return _pieces.Count - 1 - _first;
        }

        void CloseBody()
        {
            if (_first < 0) return;
            float maxBlend = 0f;
            for (int i = _first; i < _pieces.Count; i++) maxBlend = Mathf.Max(maxBlend, _pieces[i].blend);
            Vector3 pad = Vector3.one * (maxBlend * 0.25f);      // a blend can swell the surface by up to k/4
            _bodies.Add(new BoneBody
            {
                firstPiece = _first, pieceCount = _pieces.Count - _first, maxBlend = maxBlend,
                boundsMin = _min - pad, boundsMax = _max + pad,
            });
            _first = -1;
        }

        void Grow(Vector3 point, float reach)
        {
            _min = Vector3.Min(_min, point - Vector3.one * reach);
            _max = Vector3.Max(_max, point + Vector3.one * reach);
        }

        /// <summary>One flat face (3 or 4 corners, in order round the face): its plane and its triangles, wound outward.</summary>
        void AddFace(Vector3 inside, params Vector3[] corners)
        {
            Vector3 normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]).normalized;
            bool flip = Vector3.Dot(normal, corners[0] - inside) < 0f;
            if (flip) normal = -normal;
            float offset = Vector3.Dot(normal, corners[0]);

            if (corners.Length == 4 && Mathf.Abs(Vector3.Dot(normal, corners[3]) - offset) > 1e-6f)
                throw new ArgumentException("prism side is not flat: the two end triangles must be parallel and the same shape");

            _planeNormals.Add(normal);
            _planeOffsets.Add(offset);
            for (int i = 1; i + 1 < corners.Length; i++)
            {
                _triangles.Add(corners[0]);
                _triangles.Add(flip ? corners[i + 1] : corners[i]);
                _triangles.Add(flip ? corners[i] : corners[i + 1]);
            }
        }
    }
}
