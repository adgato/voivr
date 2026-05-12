using System;
using System.Collections.Generic;
using PassthroughCameraSamples;
using UnityEngine;

namespace LightProbe
{
    public static class LightProbeHostUtil
    {
        private static Vector2 ProjectToScreen(Vector3 directionInCamera, in PassthroughCameraIntrinsics intrinsics)
        {
            return (directionInCamera * intrinsics.FocalLength / directionInCamera.z + intrinsics.PrincipalPoint) / intrinsics.Resolution;
        }

        public static void DeDuplicateVertices(Mesh mesh, out Vector3[] verts, out int[] idxs)
        {
            Vector3[] oldVerts = mesh.vertices;
            int[] oldIdxs = mesh.triangles;

            int[] remap = new int[oldVerts.Length];
            Dictionary<Vector3, int> distinctVerts = new();

            int j = 0;
            for (int i = 0; i < oldVerts.Length; ++i)
            {
                Vector3 vert = oldVerts[i];
                if (!distinctVerts.TryGetValue(vert, out int k))
                {
                    k = j++;
                    distinctVerts.Add(vert, k);
                }

                remap[i] = k;
            }

            verts = new Vector3[j];
            foreach (var pair in distinctVerts)
                verts[pair.Value] = pair.Key;

            idxs = new int[oldIdxs.Length];
            for (int i = 0; i < idxs.Length; ++i)
                idxs[i] = remap[oldIdxs[i]];
        }

        public static bool TriangleOnScreen(Vector3[] verts, int[] idxs, int i, out Vector2 p1, out Vector2 p2, out Vector2 p3, PassthroughCameraEye eye = PassthroughCameraEye.Left)
        {
            Pose pose = CameraUtil.GetPassthroughCameraPoseInWorld(eye);
            PassthroughCameraIntrinsics intrinsics = CameraUtil.GetPassthroughCameraIntrinsics(eye);

            Quaternion toEye = Quaternion.Inverse(pose.rotation);

            Vector3 v1 = toEye * verts[idxs[i + 0]];
            Vector3 v2 = toEye * verts[idxs[i + 1]];
            Vector3 v3 = toEye * verts[idxs[i + 2]];

            p1 = ProjectToScreen(v1, intrinsics);
            p2 = ProjectToScreen(v2, intrinsics);
            p3 = ProjectToScreen(v3, intrinsics);

            if (Vector3.Dot(Vector3.Cross(v3 - v1, v2 - v1), pose.forward) > 0)
                return false;

            bool allLeft = p1.x < 0 && p2.x < 0 && p3.x < 0;
            bool allRight = p1.x > 1 && p2.x > 1 && p3.x > 1;
            bool allBottom = p1.y < 0 && p2.y < 0 && p3.y < 0;
            bool allTop = p1.y > 1 && p2.y > 1 && p3.y > 1;

            return !(allLeft || allRight || allBottom || allTop);
        }
    }
}