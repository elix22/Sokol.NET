using System;
using System.Numerics;

namespace Anim2D.Render
{
    /// <summary>
    /// Model matrices that put a skeleton (its x right, y up, in skeleton units) into a 3D scene, for
    /// <see cref="SkeletonRenderer.Begin"/> with <c>model * viewProjection</c>. Row vectors, as System.Numerics:
    /// world = (x, y, 0, 1) · model. In a perspective view the shapes' detail follows each part's distance.
    /// </summary>
    public static class Placement
    {
        /// <summary>
        /// On a plane of the world: the skeleton's x along <paramref name="right"/>, its y along <paramref name="up"/>, its
        /// origin at <paramref name="origin"/>; <paramref name="unitsPerSkeletonUnit"/> world units per skeleton unit (a sign
        /// on a wall, a picture on the floor).
        /// </summary>
        public static Matrix4x4 OnPlane(Vector3 origin, Vector3 right, Vector3 up, float unitsPerSkeletonUnit)
        {
            right = Vector3.Normalize(right) * unitsPerSkeletonUnit;
            up = Vector3.Normalize(up) * unitsPerSkeletonUnit;
            var normal = Vector3.Normalize(Vector3.Cross(right, up));
            return new Matrix4x4(right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, normal.X, normal.Y, normal.Z, 0, origin.X, origin.Y, origin.Z, 1);
        }

        /// <summary>
        /// Standing upright at <paramref name="feet"/> (the skeleton's origin), turned about the world's up axis to face the
        /// eye of <paramref name="view"/>: a character on the ground that never tips over as the camera rises.
        /// </summary>
        public static Matrix4x4 Standing(Vector3 feet, float unitsPerSkeletonUnit, in Matrix4x4 view, Vector3? worldUp = null)
        {
            var up = worldUp ?? Vector3.UnitY;
            var toEye = Eye(view) - feet;
            toEye -= up * Vector3.Dot(toEye, up);
            if (toEye.LengthSquared() < 1e-12f) toEye = Vector3.Cross(up, Vector3.UnitX);
            var right = Vector3.Cross(up, Vector3.Normalize(toEye));
            return OnPlane(feet, right, up, unitsPerSkeletonUnit);
        }

        /// <summary>Facing the eye of <paramref name="view"/> square on, at <paramref name="at"/>: its x and y along the screen's (a label, a glow).</summary>
        public static Matrix4x4 Facing(Vector3 at, float unitsPerSkeletonUnit, in Matrix4x4 view)
        {
            // the view's rows: the camera's right and up in the world (its inverse's axes)
            Matrix4x4.Invert(view, out var cam);
            return OnPlane(at, new Vector3(cam.M11, cam.M12, cam.M13), new Vector3(cam.M21, cam.M22, cam.M23), unitsPerSkeletonUnit);
        }

        /// <summary>Where the eye of a view matrix is, in the world.</summary>
        public static Vector3 Eye(in Matrix4x4 view) => Matrix4x4.Invert(view, out var cam) ? new Vector3(cam.M41, cam.M42, cam.M43) : Vector3.Zero;
    }
}
