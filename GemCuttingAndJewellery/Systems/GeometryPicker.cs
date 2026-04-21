using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using static GemCuttingAndJewellery.Systems.ModularMeshData;

namespace GemCuttingAndJewellery.Items
{
    public static class GeometryPicker
    {
        public static (Vec3d, Vec3d) GetBoundingBox(MeshData mesh)
        {
            Vec3d min = new Vec3d(double.MaxValue, double.MaxValue, double.MaxValue);
            Vec3d max = new Vec3d(double.MinValue, double.MinValue, double.MinValue);
            for (int i = 0; i < mesh.VerticesCount; i++)
            {
                Vec3d vertex = new Vec3d(mesh.xyz[i * 3], mesh.xyz[i * 3 + 1], mesh.xyz[i * 3 + 2]);
                min.X = Math.Min(min.X, vertex.X);
                min.Y = Math.Min(min.Y, vertex.Y);
                min.Z = Math.Min(min.Z, vertex.Z);
                max.X = Math.Max(max.X, vertex.X);
                max.Y = Math.Max(max.Y, vertex.Y);
                max.Z = Math.Max(max.Z, vertex.Z);
            }
            return (min, max);
        }

        public static bool RayTriangle(Vec3d rayOrigin, Vec3d rayDir, Vec3d v0, Vec3d v1, Vec3d v2, out double t)
        {
            t = 0;
            const double EPSILON = 0.00001;

            Vec3d edge1 = v1 - v0;
            Vec3d edge2 = v2 - v0;

            Vec3d h = rayDir.Cross(edge2);
            double a = edge1.Dot(h);

            if (a > -EPSILON && a < EPSILON) return false;

            double f = 1.0 / a;
            Vec3d s = rayOrigin - v0;
            double u = f * s.Dot(h);

            if (u < 0.0 || u > 1.0) return false;

            Vec3d q = s.Cross(edge1);
            double v = f * rayDir.Dot(q);

            if (v < 0.0 || u + v > 1.0) return false;

            t = f * edge2.Dot(q);
            return t > EPSILON;
        }

        public static Vec3d ScreenToWorldRay(ICoreClientAPI capi, float mouseX, float mouseY)
        {
            int screenWidth = capi.Render.FrameWidth;
            int screenHeight = capi.Render.FrameHeight;

            float ndcX = (2f * mouseX / screenWidth) - 1f;
            float ndcY = 1f - (2f * mouseY / screenHeight);

            float[] invProj = Mat4f.Invert(new float[16], capi.Render.CurrentProjectionMatrix);
            float[] viewDir = new float[] { ndcX, ndcY, -1f, 1f };
            float[] viewSpace = Mat4f.MulWithVec4(invProj, viewDir);
            viewSpace[2] = -1f;
            viewSpace[3] = 0f;

            float[] invView = Mat4f.Invert(new float[16], capi.Render.CameraMatrixOriginf);
            float[] worldSpace = Mat4f.MulWithVec4(invView, viewSpace);

            Vec3d rayDir = new Vec3d(worldSpace[0], worldSpace[1], worldSpace[2]);
            rayDir.Normalize();
            return rayDir;
        }

        public static Vec3d ScreenRay(ICoreClientAPI capi, float mouseX, float mouseY)
        {
            int screenWidth = capi.Render.FrameWidth;
            int screenHeight = capi.Render.FrameHeight;

            float ndcX = (2f * mouseX / screenWidth) - 1f;
            float ndcY = 1f - (2f * mouseY / screenHeight);

            float[] invProj = Mat4f.Invert(new float[16], capi.Render.CurrentProjectionMatrix);
            float[] viewDir = new float[] { ndcX, ndcY, -1f, 1f };
            float[] viewSpace = Mat4f.MulWithVec4(invProj, viewDir);

            Vec3d rayDir = new Vec3d(viewSpace[0], viewSpace[1], -1f);
            rayDir.Normalize();
            return rayDir;
        }

        public static Vec3d ResolutionRay(ICoreClientAPI capi, float mouseX, float mouseY)
        {
            int screenWidth = capi.Render.FrameWidth;
            int screenHeight = capi.Render.FrameHeight;

            float ndcX = (2f * mouseX / screenWidth) - 1f;
            float ndcY = 1f - (2f * mouseY / screenHeight);

            float[] invProj = Mat4f.Invert(new float[16], capi.Render.CurrentProjectionMatrix);
            float[] viewDir = new float[] { ndcX, ndcY, -1f, 1f };
            float[] viewSpace = Mat4f.MulWithVec4(invProj, viewDir);

            Vec3d rayDir = new Vec3d(viewSpace[0], viewSpace[1], -1f);
            rayDir.Normalize();
            return rayDir;
        }

        public static bool IsPointInPlane(float pointX, float pointY, Vec3d max, Vec3d min)
        {
            return (
                pointX >= min.X && pointX <= max.X &&
                pointY >= min.Y && pointY <= max.Y
                );
        }

        public static (Vec3d, Vec3d) ProjectWorldRayToProjection(ICoreClientAPI capi, Vec3d rayVec, ModelTransform transformation)
        {
            float[] modelMatrix = Mat4f.Create();
            EntityPos playerPos = capi.World.Player.Entity.Pos;
            Vec3d cameraPos = capi.World.Player.Entity.CameraPos;
            float eyeHeight = (float)capi.World.Player.Entity.LocalEyePos.Y;
            float playerYaw = capi.World.Player.CameraYaw;
            float playerPitch = capi.World.Player.CameraPitch;

            Mat4f.Translate(modelMatrix, modelMatrix, 
                (float)0, 
                (float)0, 
                (float)0);
            //Mat4f.RotateY(modelMatrix, modelMatrix, playerYaw);
            //Mat4f.RotateX(modelMatrix, modelMatrix, playerPitch);

            float[] cameraOrigin = Mat4f.MulWithVec4(Mat4f.Create(), new float[] { (float)capi.World.Player.Entity.LocalEyePos.X, (float)capi.World.Player.Entity.LocalEyePos.Y, (float)capi.World.Player.Entity.LocalEyePos.Z, 1 });

            Mat4f.Mul(modelMatrix, modelMatrix, transformation.AsMatrix);
            float[] invModel = Mat4f.Invert(new float[16], modelMatrix);

            float[] localOrigin = Mat4f.MulWithVec4(invModel, new float[] { cameraOrigin[0], cameraOrigin[1], cameraOrigin[2], 1 });
            float[] localDir = Mat4f.MulWithVec4(invModel, new float[] { (float)rayVec.X, (float)rayVec.Y, (float)rayVec.Z, 0 });

            Vec3d localRayOrigin = new Vec3d(localOrigin[0], localOrigin[1], localOrigin[2]);
            Vec3d localRayDir = new Vec3d(localDir[0], localDir[1], localDir[2]);
            localRayDir.Normalize();

            return (localRayOrigin, localRayDir);
        }

        public static double RayInteresectWithCuboidSlabMethod(Cuboidd b, Ray r)
        {
            double val = (b.X1 - r.origin.X) / r.dir.X;
            double val2 = (b.X2 - r.origin.X) / r.dir.X;

            double tMin = Math.Min(val, val2);
            double tMax = Math.Max(val, val2);

            double val5 = (b.Y1 - r.origin.Y) / r.dir.Y;
            double val6 = (b.Y2 - r.origin.Y) / r.dir.Y;

            tMin = Math.Max(tMin, Math.Min(val5, val6));
            tMax = Math.Min(tMax, Math.Max(val5, val6));

            double val8 = (b.Z1 - r.origin.Z) / r.dir.Z;
            double val9 = (b.Z2 - r.origin.Z) / r.dir.Z;

            tMin = Math.Max(tMin, Math.Min(val8, val9));
            tMax = Math.Min(tMax, Math.Max(val8, val9));

            if (tMax >= tMin)
                return tMin; // hit, return distance
            return double.MaxValue; // miss
        }

        public static Vec3f BuildBoundingBoxMesh(Vec3d min, Vec3d max, int index)
        {
            // 8 corners
            switch (index)
            {
                case 0:
                    return new Vec3f((float)min.X, (float)min.Y, (float)min.Z);
                case 1:
                    return new Vec3f((float)max.X, (float)min.Y, (float)min.Z);
                case 2:
                    return new Vec3f((float)max.X, (float)max.Y, (float)min.Z);
                case 3:
                    return new Vec3f((float)min.X, (float)max.Y, (float)min.Z);
                case 4:
                    return new Vec3f((float)min.X, (float)min.Y, (float)max.Z);
                case 5:
                    return new Vec3f((float)max.X, (float)min.Y, (float)max.Z);
                case 6:
                    return new Vec3f((float)max.X, (float)max.Y, (float)max.Z);
                case 7:
                    return new Vec3f((float)min.X, (float)max.Y, (float)max.Z);
            }
            return new Vec3f(0, 0, 0); 
        }

        public static Vec3d OffsetFromBoundingBox(Vec3d rayOrigin, Vec3d rayDir, Vec3d boxMin, Vec3d boxMax)
        {
            Vec3d boxCenter = new Vec3d(
                (boxMin.X + boxMax.X) / 2f,
                (boxMin.Y + boxMax.Y) / 2f,
                (boxMin.Z + boxMax.Z) / 2f);

            double t = (boxCenter - rayOrigin).Dot(rayDir);
            Vec3d closestPoint= rayOrigin + rayDir * t;
            Vec3d offset = boxCenter - closestPoint;

            return offset;
        }
    }
}