using Cairo;
using GemCuttingAndJewellery.Items;
using GemCuttingAndJewellery.Items.Renderer;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace GemCuttingAndJewellery.Systems
{
    internal class GuiGemSelection : GuiDialogBlockEntity
    {
        private new readonly ICoreClientAPI capi;

        private BlockPos blockEntityPos;
        private string dialogTitle;
        private ModularMeshData modularMesh;
        private const double dialogWidth = 640, dialogHeight = 520;
        private MeshData meshData;
        private GemRenderer? gemRenderer;
        private Vec2f? mousePos;
        private Vec3i[] updatedToolMode;
        private long guiOpenedTime;
        private ItemSlot slot;

        private float lastUpdateMs;
        public GuiGemSelection(string dialogTitle, BlockPos blockEntityPos, ICoreClientAPI capi, ModularMeshData modularMesh, ItemSlot slot)
            : base(dialogTitle, blockEntityPos, capi)
        {
            this.capi = capi;
            this.modularMesh = modularMesh;
            //this.meshData = meshData;
            this.blockEntityPos = blockEntityPos;
            this.dialogTitle = dialogTitle;
            SetupDialog();
            SetupGemSelection();
            updatedToolMode = slot.Itemstack.Attributes.GetVec3is("grindedFace", []);
            this.slot = slot;
        }


        private void SetupDialog()
        {
            // Set up the dialog's UI elements here
            ElementBounds elementBounds = ElementBounds.Fixed(0, -20, dialogWidth, dialogHeight).WithAlignment(EnumDialogArea.CenterMiddle);
            ElementBounds titleBounds = ElementBounds.Fixed(0, 0, dialogWidth, dialogHeight).WithAlignment(EnumDialogArea.CenterMiddle);
            ElementBounds buttonBounds = ElementBounds.Fixed( dialogWidth / 2 - 30, -240, 20, 20 ).WithAlignment(EnumDialogArea.CenterMiddle);

            ClearComposers();

            SingleComposer = capi.Gui
                .CreateCompo("gemSelectionDialog", elementBounds)
                .AddDynamicCustomDraw(titleBounds, new DrawDelegateWithBounds(OnInterfaceDraw), "selectionDraw")
                .AddSmallButton("X", OnCloseButton, buttonBounds)
                .Compose(true);
        }

        private void SetupGemSelection()
        {
            //Set up the gem selection UI elements here
            meshData = modularMesh.ToMeshData();
        }

        private void OnInterfaceDraw(Context ctx, ImageSurface surface, ElementBounds elementBounds)
        {
            ctx.Save();

            long currentMs = capi.ElapsedMilliseconds;
            lastUpdateMs = currentMs;
            const double pad = 8;
            const double lineH = 18;
            const double panelW = 220;
            double panelX = dialogWidth * 0.42;
            double panelY = 0;
            var lines = new List<(string label, string value)>();


            double textXLabel = panelX + pad;
            double textXValue = panelX + panelW - pad;
            double textY = panelY + pad + 14;

            foreach (var (label, value) in lines)
            {
                ctx.SetSourceRGBA(0.913, 0.867, 0.808, 1.0);
                ShowTextLeft(ctx, label, textXLabel, textY);
                ctx.SetSourceRGBA(0.913, 0.867, 0.808, 1.0);
                ShowTextRight(ctx, value, textXValue, textY);

                textY += lineH;
            }

            ctx.Restore();
        }

        public bool OnCloseButton()
        {
            TryClose();
            return true;
        }

        private void DrawRect(Context ctx, double x, double y, double w, double h, double r)
        {
            ctx.Rectangle(x, y, w, h);
            ctx.SetSourceRGBA(0.30, 0.24, 0.12, 0.4);
            ctx.FillPreserve();
        }
        private void ShowTextLeft(Context ctx, string text, double x, double baselineY)
        {
            ctx.MoveTo(x, baselineY);
            ctx.ShowText(text);
        }

        private void ShowTextRight(Context ctx, string text, double rightX, double baselineY)
        {
            TextExtents te = ctx.TextExtents(text);
            ctx.MoveTo(rightX - te.XAdvance, baselineY);
            ctx.ShowText(text);
        }

        private void Update(float dt)
        {
            if (!IsOpened()) return;
            SingleComposer.GetCustomDraw("selectionDraw").Redraw();
            // Guard against double-registration
            if (updateCallbackId != 0)
                capi.Event.UnregisterCallback(updateCallbackId);
            updateCallbackId = capi.Event.RegisterCallback(Update, 16);
        }
        private long updateCallbackId;
        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            guiOpenedTime = capi.ElapsedMilliseconds;

            var ctrls = capi.World.Player.Entity.Controls;

            if (capi?.World == null || capi.World.Player?.Entity == null)
            {
                capi?.Logger.Error("Essential game data is missing. Closing gem selection dialog.");
                TryClose();
                return;
            }

            try
            {
                gemRenderer = new GemRenderer(capi, meshData);
                gemRenderer.OffX = 0f; gemRenderer.OffY = 0f; gemRenderer.ZLift = -1000f; gemRenderer.Scale = 50f;
                gemRenderer.BoundingBox = GeometryPicker.GetBoundingBox(meshData);
                gemRenderer.Pivot = new Vec3f(0.5f, -(float)(gemRenderer.BoundingBox.Item2.Y - gemRenderer.BoundingBox.Item1.Y) / 2, 0.5f);
                capi!.Event.RegisterRenderer(gemRenderer, EnumRenderStage.Ortho, "gemcutting-selection");

                //ctrls.Sneak = true;
                updateCallbackId = capi.Event.RegisterCallback(Update, 16);
            }
            catch (Exception ex)
            {
                capi?.Logger.Debug("Failed to generate mesh data for gem selection dialog: " + ex.Message);
                TryClose();
            }
        }
        public override void OnMouseDown(MouseEvent args)
        {
            if (args.Button == EnumMouseButton.Left)
            {
                mousePos = new Vec2f(args.X, args.Y);

                if (gemRenderer?.meshC == null)
                {
                    base.OnMouseDown(args);
                    return;
                }

                // meshC vertices are already in post-view-matrix space (screen-ish coords),
                // so cast a ray straight forward from the mouse position in that same space.
                // The view matrix maps gem center to (cx, cy, -500), so Z axis is depth.
                // Ray origin: the mouse position on the near plane (Z = 0)
                // Ray direction: straight into the screen (0, 0, -1) since ortho-style rendering

                Vec3d rayOri = new Vec3d(args.X, args.Y, 0);
                Vec3d rayDir = new Vec3d(0, 0, -1); // into the screen

                int closestVert = -1;
                double closestVertDist = double.MaxValue;

                for (int i = 0; i < gemRenderer.meshC.VerticesCount; i += 4)
                {
                    //modularMesh.Faces[i / 4].Color = ColorUtil.WhiteArgb;
                    Vec3d v0 = GetVertex(gemRenderer.meshC, i);
                    Vec3d v1 = GetVertex(gemRenderer.meshC, i + 1);
                    Vec3d v2 = GetVertex(gemRenderer.meshC, i + 2);
                    Vec3d v3 = GetVertex(gemRenderer.meshC, i + 3);

                    // Backface culling: normal Z component < 0 means facing away
                    Vec3f normal = GeometryHelper.CalculateQuadNormal(
                        v0.ToVec3f(), v1.ToVec3f(), v2.ToVec3f(), v3.ToVec3f());
                    if (normal.Z >= 0) continue; // facing away from camera, skip

                    if (GeometryPicker.RayTriangle(rayOri, rayDir, v0, v1, v2, out double t0) && t0 < closestVertDist)
                    {
                        closestVertDist = t0;
                        closestVert = i / 4;
                    }

                    if (v2 != v3 && GeometryPicker.RayTriangle(rayOri, rayDir, v0, v2, v3, out double t1) && t1 < closestVertDist)
                    {
                        closestVertDist = t1;
                        closestVert = i / 4;
                    }
                }

                if (closestVert != -1)
                {
                    updatedToolMode = updatedToolMode.Prepend( ModularMeshData.FaceToVoxelCoord(modularMesh.Faces[closestVert])).ToArray();
                    capi.Logger.Debug($"Hit face: {updatedToolMode.First().X} {updatedToolMode.First().Y} {updatedToolMode.First().Z}");
                    modularMesh.Faces[closestVert].Color = ColorUtil.BlackArgb;

                    // Rebuild mesh from updated modular data
                    MeshData updated = modularMesh.ToMeshData();
                    gemRenderer.Remesh(updated);
                }
            }
            base.OnMouseDown(args);
        }

        private Vec3d GetVertex(MeshData mesh, int vertIndex)
        {
            return new Vec3d(
                mesh.xyz[vertIndex * 3],
                mesh.xyz[vertIndex * 3 + 1],
                mesh.xyz[vertIndex * 3 + 2]
            );
        }
        //public override void OnMouseDown(MouseEvent args)
        //{
        //    if (args.Button == EnumMouseButton.Left)
        //    {
        //        mousePos = new Vec2f(args.X, args.Y);

        //        Vec3d rayDir = GeometryPicker.ScreenRay(capi, args.X, args.Y);
        //        Vec3d rayOri = new Vec3d(capi.Render.FrameWidth / 2, capi.Render.FrameHeight / 2, 0);
        //        Ray hitDetector = new Ray(rayOri, rayDir);

        //        hitDetector.LimitToWalls(0, 0, -5000, capi.Render.FrameWidth, capi.Render.FrameHeight, 5000);
        //        capi.Logger.Debug($"{mousePos}");
        //        capi.Logger.Debug($"Origin: {rayOri}");
        //        capi.Logger.Debug($"Direction: {rayDir}");
        //        int closestVert = -1;
        //        double closestVertDist = double.MaxValue;
        //        for (int i = 0; i < gemRenderer.meshC.VerticesCount; i += 4)
        //        {
        //            //modularMesh.Faces[i / 4].Color = ColorUtil.WhiteArgb;
        //            Vec3d v0 = new Vec3d(gemRenderer.meshC.xyz[i * 3], gemRenderer.meshC.xyz[i * 3 + 1], gemRenderer.meshC.xyz[i * 3 + 2]);
        //            Vec3d v1 = new Vec3d(gemRenderer.meshC.xyz[(i + 1) * 3], gemRenderer.meshC.xyz[(i + 1) * 3 + 1], gemRenderer.meshC.xyz[(i + 1) * 3 + 2]);
        //            Vec3d v2 = new Vec3d(gemRenderer.meshC.xyz[(i + 2) * 3], gemRenderer.meshC.xyz[(i + 2) * 3 + 1], gemRenderer.meshC.xyz[(i + 2) * 3 + 2]);
        //            Vec3d v3 = new Vec3d(gemRenderer.meshC.xyz[(i + 3) * 3], gemRenderer.meshC.xyz[(i + 3) * 3 + 1], gemRenderer.meshC.xyz[(i + 3) * 3 + 2]);
        //            if (GeometryHelper.CalculateQuadNormal(v0.ToVec3f(), v1.ToVec3f(), v2.ToVec3f(), v3.ToVec3f()).Dot(new Vec3f((float)rayDir.X, (float)rayDir.Y, (float)rayDir.Z)) >= 0)
        //                continue;
        //            if (GeometryPicker.RayTriangle(rayOri, rayDir, v0, v1, v2, out double t0) && t0 < closestVertDist)
        //            {
        //                closestVertDist = t0;
        //                closestVert = i / 4;
        //            }

        //            // Test second triangle if real quad
        //            if (v2 != v3)
        //            {
        //                if (GeometryPicker.RayTriangle(rayOri, rayDir, v0, v2, v3, out double t1) && t1 < closestVertDist)
        //                {
        //                    closestVertDist = t1;
        //                    closestVert = i / 4;
        //                }
        //            }

        //        }
        //        if (closestVert != -1)
        //        {
        //            modularMesh.Faces[closestVert].Color = ColorUtil.BlackArgb;
                    
        //            updatedToolMode = closestVert;
        //        }
        //        gemRenderer.Remesh(meshData);
        //        capi.Logger.Debug($"Min: {gemRenderer.BoundingBox.Item1} Max: {gemRenderer.BoundingBox.Item2}");
        //    }
        //    base.OnMouseDown(args);
        //}

        public override void OnMouseMove(MouseEvent args)
        {
            if (mousePos != null)
            {
                gemRenderer!.YawDeg += args.DeltaX / 360f;
                gemRenderer.PitchDeg += args.DeltaY / 360f;
            }
            base.OnMouseMove(args);
        }

        public override void OnMouseUp(MouseEvent args)
        {
            if (args.Button == EnumMouseButton.Left)
            {
                mousePos = null;
            }
            base.OnMouseUp(args);
        }

        public override void OnGuiClosed()
        {
            if (gemRenderer != null) { capi.Event.UnregisterRenderer(gemRenderer, EnumRenderStage.Ortho); gemRenderer.Dispose(); gemRenderer = null; }
            capi.Logger.Debug("CLOSING");
            if (updateCallbackId != 0) { capi.Event.UnregisterCallback(updateCallbackId); updateCallbackId = 0; }
            slot.Itemstack!.ResolveBlockOrItem(capi.World);
            capi.Logger.Debug($"Selected tool mode: {updatedToolMode}");
            slot.Itemstack.Attributes.SetVec3is("grindedFace", updatedToolMode);
            slot.MarkDirty();

            base.OnGuiClosed();
        }
    }
}

