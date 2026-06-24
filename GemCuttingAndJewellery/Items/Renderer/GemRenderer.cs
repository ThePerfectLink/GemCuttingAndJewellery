using GemCuttingAndJewellery.Systems;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace GemCuttingAndJewellery.Items.Renderer
{
    internal class GemRenderer : IRenderer
    {
        private ICoreClientAPI capi;
        private MeshRef meshRef;
        public MeshData meshData;

        public float OffX { get; set; }
        public float OffY { get; set; }
        public float ZLift { get; set; }
        public float Scale { get; set; }
        public float Zoom { get; set; }
        public float YawDeg { get; set; }
        public float PitchDeg { get; set; }
        public float RollDeg { get; set; }

        public Matrixf? m;
        public Matrixf? v;
        public Matrixf? p;

        public (Vec3d, Vec3d) BoundingBox { get; set; }

        public Vec3f? Pivot { get; set; }
        public Vec3f? Center { get; set; }

        public MeshData? meshC;

        public GemRenderer(ICoreClientAPI api, MeshData meshD)
        {
            capi = api;
            OffX = 0;
            OffY = 0;
            ZLift = 0;
            Scale = 1;
            Zoom = 10;
            YawDeg = 0;
            PitchDeg = 0;
            RollDeg = 0;
            meshData = meshD;
            meshRef = capi.Render.UploadMesh(meshData);
        }

        public double RenderOrder => 0.90;
        public int RenderRange => 24;

        public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
        {
            // Implement rendering logic for the gem here
            if (stage != EnumRenderStage.Ortho) return;

            var r = capi.Render;
            var e = capi.World.Player.Entity;
            if (meshC != null)
            {
                meshC.Dispose();
            }
            meshC = meshData.Clone();
            var pos = e.Pos;
            double lx = pos.X, ly = pos.Y, lz = pos.Z;
            double cx = r.FrameWidth / 2, cy = r.FrameHeight / 2;

            if (meshRef == null) return;
            else
            {
                var prev = r.CurrentActiveShader;
                try
                {
                    prev?.Stop();
                    var lpos = new BlockPos((int)Math.Floor(lx), (int)Math.Floor(ly), (int)Math.Floor(lz));

                    //r.OrthoMode((int)Scale, (int)Scale);
                    IStandardShaderProgram prog = r.PreparedStandardShader(lpos.X, lpos.Y, lpos.Z);
                    
                    if (prog == null) return;

                    prog.Tex2D = capi.ItemTextureAtlas.AtlasTextures[0].TextureId+1;

                    float yawEff = YawDeg, pitchEff = PitchDeg, rollEff = RollDeg;

                    m = new Matrixf()
                        .Identity();
                        
                    prog.ModelMatrix = m.Values;

                    v = new Matrixf()
                        .Identity()
                        .Translate((float)(cx + OffX), (float)(cy + OffY), -500)
                        .RotateX(pitchEff)
                        .RotateY(yawEff)
                        .RotateZ(rollEff)
                        .Scale(-Scale * Zoom, Scale * Zoom, Scale * Zoom)
                        .Translate(-Pivot!.Z, -Pivot!.Y, -Pivot!.Z);
                    prog.ViewMatrix = v.Values;

                    p = new Matrixf(r.CurrentProjectionMatrix);
                    prog.ProjectionMatrix = r.CurrentProjectionMatrix;

                    prog.ExtraGlow = 200;
                    prog.RgbaGlowIn = new Vec4f(1, 1, 1, 0.01f);

                    r.RenderMesh(meshRef);
                    meshC.MatrixTransform(v.Values);
                    BoundingBox = GeometryPicker.GetBoundingBox(meshC);
                    //capi.Logger.Debug($"{BoundingBox}");
                    prog.Stop();
                } catch (NullReferenceException ex)
                {
                    capi.Logger.Debug(ex.Message);
                }
                finally
                {
                    prev?.Use();
                }
            }
        }
        
        public void Remesh(MeshData mesh)
        {
            meshData = mesh;
            meshRef.Dispose();
            meshRef = capi.Render.UploadMesh(meshData);
        }

        public void Dispose()
        {
            // Clean up any resources used by the renderer here\
            if(meshRef != null)
            {
                meshRef.Dispose();
            }
            if (meshC != null)
            {
                meshC.Dispose();
            }
        }
    }
}
