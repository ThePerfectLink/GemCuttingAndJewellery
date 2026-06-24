using GemCuttingAndJewellery.Systems;
using GemCuttingAndJewellery.Systems.Enums;
using GemCuttingAndJewellery.Systems.Microblock;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.Common;
using Vintagestory.Common.Database;
using Vintagestory.GameContent;

namespace GemCuttingAndJewellery.Items
{
    internal class ItemUncutGem : ItemGem, IItemMicroBlock
    {
        public SimpleParticleProperties? grindingParticles;
        public int[]? GemParticleColors;
        protected ICoreClientAPI? capi;

        public static readonly int[][] CubeCornerGroups = new int[][]
        {
            new int[] { 0, 15,  21 }, // corner 0,0,0
            new int[] { 1, 14,  18 }, // corner 1,0,0
            new int[] { 2,  5,  17 }, // corner 1,1,0
            new int[] { 3,  4,  22 }, // corner 0,1,0
            new int[] { 6,  9,  16 }, // corner 0,0,1
            new int[] { 7,  8,  23 }, // corner 1,0,1
            new int[] {10, 13,  19 }, // corner 1,1,1
            new int[] {11, 12,  20 }, // corner 0,1,1
        };

        private Dictionary<string, MeshData>? meshCache;
        private Dictionary<string, ModularMeshData>? modularMeshCache;
        private Dictionary<string, MultiTextureMeshRef>? meshRefCache;

        public ItemUncutGem()
        {
            BitsPerPart = 2;
            PartsPerVoxel = 2;
        }

        public override void OnLoaded(ICoreAPI api)
        {
            base.OnLoaded(api);
            meshCache = ObjectCacheUtil.GetOrCreate(api, "gem-" + this.Code, () => new Dictionary<string, MeshData>());
            modularMeshCache = ObjectCacheUtil.GetOrCreate(api, "gemModular-" + this.Code, () => new Dictionary<string, ModularMeshData>());
            meshRefCache = ObjectCacheUtil.GetOrCreate(api, "gemRef-" + this.Code, () => new Dictionary<string, MultiTextureMeshRef>());

            if ((capi = api as ICoreClientAPI) != null)
            {
                grindingParticles = new SimpleParticleProperties()
                {
                    MinQuantity = 0.2f,
                    MinPos = new Vec3d(0.15, 0, 0.15),
                    AddPos = new Vec3d(0, 0.01, 0),
                    MinVelocity = new Vec3f(0, 0, 0),
                    LifeLength = 0.5f,
                    GravityEffect = 0.75f,
                    MinSize = 0.04f,
                    MaxSize = 0.2f,
                    ParticleModel = EnumParticleModel.Cube
                };
                GemParticleColors = capi!.ItemTextureAtlas.GetRandomColors(getOrCreateTexPos(this.Textures["gem"].Base));
            }

        }

        public override void OnBeforeRender(ICoreClientAPI capi, ItemStack itemstack, EnumItemRenderTarget target, ref ItemRenderInfo renderinfo)
        {
            if (itemstack.Attributes.HasAttribute("size"))
            {
                renderinfo.ModelRef = GetOrCreateMeshRef(itemstack);
                float size = (float)(Math.Log(itemstack.Attributes.GetFloat("size") + 2) / 3);
                switch (target)
                {
                    case EnumItemRenderTarget.HandTp:
                        renderinfo.Transform.Scale = size / 5;
                        renderinfo.Transform.Translation = new FastVec3f(-0.62f / (size / 5), 0, -0.44f / (size / 5));
                        break;
                    case EnumItemRenderTarget.Ground:
                        renderinfo.Transform.Scale = size;
                        renderinfo.Transform.Translation = new FastVec3f(-0.12f / (size / 5), 0, -0.08f / (size / 5));
                        break;

                }
            }
            base.OnBeforeRender(capi, itemstack, target, ref renderinfo);
        }

        public override void GetHeldItemInfo(ItemSlot inslot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {

            if (inslot.Itemstack.Attributes.HasAttribute("quality"))
            {
                dsc.AppendLine("Quality: " + inslot.Itemstack.Attributes.GetFloat("quality", 0) + "%");
            }
            if (inslot.Itemstack.Attributes.HasAttribute("size"))
            {
                dsc.AppendLine("Size: " + inslot.Itemstack.Attributes.GetFloat("size", 0) + " carats");
            }
            if (inslot.Itemstack.Attributes.HasAttribute("shape"))
            {
                dsc.AppendLine("Seed: " + inslot.Itemstack.Attributes.GetString("shape", "none"));
            }

            base.GetHeldItemInfo(inslot, dsc, world, withDebugInfo);
        }

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (!slot.Itemstack.Attributes.HasAttribute("size") && byEntity.LeftHandItemSlot.Itemstack != null && byEntity.LeftHandItemSlot.Itemstack.Item is ItemHandLens)
            {

                handling = EnumHandHandling.PreventDefault;
            }
            else
            {
                base.OnHeldInteractStart(slot, byEntity, blockSel, entitySel, firstEvent, ref handling);
            }

        }
        public override bool OnHeldInteractStep(float secondsUsed, ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel)
        {
            if (byEntity.LeftHandItemSlot != null)
            {
                if (byEntity.LeftHandItemSlot.Itemstack != null)
                {
                    if (byEntity.LeftHandItemSlot.Itemstack.Item is ItemHandLens &&
                        (!slot.Itemstack.Attributes.HasAttribute("quality") || !slot.Itemstack.Attributes.HasAttribute("size")))
                    {
                        if (secondsUsed > 2)
                        {
                            EntityPlayer? player = byEntity as EntityPlayer;
                            if (player == null) return false;

                            var quality = slot.Itemstack.ItemAttributes["quality"];
                            var size = slot.Itemstack.ItemAttributes["size"];

                            Enum.TryParse(quality["dist"].AsString().ToUpper(), out EnumDistribution qualityEnum);
                            Enum.TryParse(size["dist"].AsString().ToUpper(), out EnumDistribution sizeEnum);

                            //Set random number generators
                            NatFloat itemQualityGen = new NatFloat(quality["avg"].AsFloat(), quality["var"].AsFloat(), qualityEnum);
                            NatFloat itemSizeGen = new NatFloat(size["avg"].AsFloat(), size["var"].AsFloat(), sizeEnum);

                            //Assign new floats from generators and make them readable
                            float itemQuality = itemQualityGen.nextFloat();
                            float itemSize = itemSizeGen.nextFloat();

                            //Take item from stack, mark stack dirty then give item attributes
                            ItemStack takenStack = slot.TakeOut(1);
                            slot.MarkDirty();
                            takenStack.Attributes.SetFloat("quality", (float)Math.Round(itemQuality * 100));
                            takenStack.Attributes.SetFloat("size", (float)Math.Round(itemSize * 100) / 100);
                            takenStack.Attributes.SetString("shape", Random.Shared.Next(int.MaxValue).ToString());
                            //Give item back to player or onto the ground
                            if (!player.Player.InventoryManager.TryGiveItemstack(takenStack))
                                api.World.SpawnItemEntity(takenStack, player.Pos.XYZ);

                            api.World.PlaySoundAt(new AssetLocation("sounds/player/coin" + (RandomNumberGenerator.GetInt32(6) + 1)), byEntity);
                            return false;
                        }
                    }
                    return true;
                }
            }
            return base.OnHeldInteractStep(secondsUsed, slot, byEntity, blockSel, entitySel);
        }

        public TextureAtlasPosition getOrCreateTexPos(AssetLocation texturePath)
        {
            TextureAtlasPosition texpos = capi!.BlockTextureAtlas[texturePath];

            if (texpos == null)
            {
                bool ok = capi.BlockTextureAtlas.GetOrInsertTexture(texturePath, out _, out texpos);

                if (!ok)
                {
                    capi.World.Logger.Warning("For render in fruit tree block " + this.Code + ", defined texture {1}, no such texture found.", texturePath);
                    return capi.BlockTextureAtlas.UnknownTexturePosition;
                }
            }

            return texpos;
        }
        public ModularMeshData GetOrCreateModularMesh(ItemStack gem)
        {
            string key = gem.Attributes.GetString("shape");
            if (!modularMeshCache!.ContainsKey(key) && meshCache!.ContainsKey(key))
            {
                capi!.Tesselator.TesselateItem(this, out MeshData rawMesh);
                modularMeshCache[key] = new ModularMeshData().FromMeshData(meshCache[key], getOrCreateTexPos(this.Textures["gem"].Base));
            }
            return modularMeshCache[key];
        }

        // Called when you need to actually render
        public void RecompileMesh(ItemStack gem)
        {
            string key = gem.Attributes.GetString("shape");
            MeshData compiled = modularMeshCache![key].ToMeshData();
            meshRefCache![key]?.Dispose();
            meshRefCache[key] = capi!.Render.UploadMultiTextureMesh(compiled);

            meshTest(meshCache![key], compiled);

            meshCache![key] = compiled;
        }

        public MultiTextureMeshRef GetOrCreateMeshRef(ItemStack gem)
        {
            if (!meshCache!.ContainsKey(gem.Attributes.GetString("shape")))
            {
                Enum.TryParse(gem.ItemAttributes["quality"]["dist"].AsString().ToUpper(), out EnumDistribution qualityEnum);
                Enum.TryParse(gem.ItemAttributes["size"]["dist"].AsString().ToUpper(), out EnumDistribution sizeEnum);
                api.Logger.Debug("tesselating mesh ref");
                //capi!.Tesselator.TesselateItem(this, out MeshData mesh);
                byte[,,] voxels = new RockyShapeGrid(16, gem.Attributes.GetString("shape").ToInt(0), qualityEnum, sizeEnum).Cells; //new
                MeshData mesh = GenMesh(capi!, gem, voxels, out int tex);
                modularMeshCache![gem.Attributes.GetString("shape")] = new ModularMeshData().FromMeshData(mesh, getOrCreateTexPos(Textures["gem"].Base));
                meshRefCache![gem.Attributes.GetString("shape")] = capi!.Render.UploadMultiTextureMesh(mesh);
                meshCache[gem.Attributes.GetString("shape")] = mesh;
            }
            return meshRefCache![gem.Attributes.GetString("shape")];
        }

        public MeshData GetMeshData(ItemStack gem)
        {
            if (!meshCache!.ContainsKey(gem.Attributes.GetString("shape")))
            {
                Enum.TryParse(gem.ItemAttributes["quality"]["dist"].AsString().ToUpper(), out EnumDistribution qualityEnum);
                Enum.TryParse(gem.ItemAttributes["size"]["dist"].AsString().ToUpper(), out EnumDistribution sizeEnum);
                api.Logger.Debug("tesselating");
                //capi!.Tesselator.TesselateItem(this, out MeshData mesh);
                byte[,,] voxels = new RockyShapeGrid(16, gem.Attributes.GetString("shape").ToInt(0), qualityEnum, sizeEnum).Cells; //new
                MeshData mesh = GenMesh(capi!, gem, voxels, out int tex);
                modularMeshCache![gem.Attributes.GetString("shape")] = new ModularMeshData().FromMeshData(mesh, getOrCreateTexPos(Textures["gem"].Base));
                meshRefCache![gem.Attributes.GetString("shape")] = capi!.Render.UploadMultiTextureMesh(mesh);
                meshCache[gem.Attributes.GetString("shape")] = mesh;
            }
            return meshCache![gem.Attributes.GetString("shape")];
        }

        //public void ChangeMeshAndRef(ItemStack gem)
        //{
        //    float[] vertices = meshCache![gem.Attributes.GetString("shape")].xyz;   
        //    meshCache[gem.Attributes.GetString("shape")].xyz = vertices;
        //    meshRefCache![gem.Attributes.GetString("shape")].Dispose();
        //    meshRefCache[gem.Attributes.GetString("shape")] = capi!.Render.UploadMultiTextureMesh(meshCache[gem.Attributes.GetString("shape")]);
        //}

        private void meshTest(MeshData first, MeshData second)
        {
            for (int i = 0; i < Math.Min(first.Uv.Length, second.Uv.Length); i++)
            {
                if (first.Uv[i] != second.Uv[i])
                {
                    api.Logger.Debug($"{i}: {first.Uv[i]}, {second.Uv[i]}");
                }
            }
        }

        public override void OnHeldInteractStop(float secondsUsed, ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel)
        {
            base.OnHeldInteractStop(secondsUsed, slot, byEntity, blockSel, entitySel);
        }

        //Voxels have [bitsPerPart] number of bits to represent a single aspect of a voxel.
        //This means that each byte can represent 8 / [partsPerByte] number of voxels with 
        //[partsPerByte] different aspects.

        //In a gem's case, there will be 2 aspects per voxel, each having 4 states. The aspects
        //being clarity and color, clarity determines opacity and color determines a color depending on the gemtype.
        //0 in both aspects means the voxel is empty
        public int BitsPerPart { get; set; }
        public int PartsPerVoxel { get; set; }

        public MeshData GenMesh(ICoreClientAPI capi, ItemStack workItemStack, byte[,,] voxels, out int textureId)
        {
            return GenMesh(capi, workItemStack, voxels, new byte[voxels.Length / voxels.Rank, voxels.Length / voxels.Rank, voxels.Length / voxels.Rank], out textureId);
        }
        public MeshData GenMesh(ICoreClientAPI capi, ItemStack workItemStack, byte[,,] voxels, byte[,,] voxelsMods, out int textureId)
        {
            textureId = 0;
            if (workItemStack == null) return new MeshData();

            MeshData workItemMesh = new MeshData(24, 36, false, true);
            workItemMesh.CustomBytes = new CustomMeshDataPartByte()
            {
                Conversion = DataConversion.NormalizedFloat,
                Count = workItemMesh.VerticesCount,
                InterleaveSizes = [1],
                Instanced = false,
                InterleaveOffsets = [0],
                InterleaveStride = 1,
                Values = new byte[workItemMesh.VerticesCount]
            };

            TextureAtlasPosition texGem = getOrCreateTexPos(Textures["gem"].Base);

            MeshData gemVoxelMesh = CubeMeshUtil.GetCubeOnlyScaleXyz(1 / 32f, 1 / 32f, new Vec3f(1 / 32f, 1 / 32f, 1 / 32f));
            CubeMeshUtil.SetXyzFacesAndPacketNormals(gemVoxelMesh);
            gemVoxelMesh.CustomBytes = new CustomMeshDataPartByte()
            {
                Conversion = DataConversion.NormalizedFloat,
                Count = gemVoxelMesh.VerticesCount,
                Values = new byte[gemVoxelMesh.VerticesCount]
            };
            textureId = texGem.atlasTextureId;
            for (int i = 0; i < 6; i++) gemVoxelMesh.AddTextureId(textureId);

            gemVoxelMesh.XyzFaces = (byte[])CubeMeshUtil.CubeFaceIndices.Clone();
            gemVoxelMesh.XyzFacesCount = 6;
            gemVoxelMesh.Rgba.Fill((byte)255);

            for (int i = 0; i < gemVoxelMesh.Uv.Length; i++)
            {
                if (i % 2 > 0)
                {
                    gemVoxelMesh.Uv[i] = texGem.y1 + gemVoxelMesh.Uv[i] * 2f / capi.BlockTextureAtlas.Size.Height;
                }
                else
                {
                    gemVoxelMesh.Uv[i] = texGem.x1 + gemVoxelMesh.Uv[i] * 2f / capi.BlockTextureAtlas.Size.Width;
                }
            }

            MeshData metVoxOffset = gemVoxelMesh.Clone();

            for (int x = 0; x < 16; x++)
            {
                for (int y = 0; y < 16; y++)
                {
                    for (int z = 0; z < 16; z++)
                    {
                        byte color = (byte)(voxels[x, y, z] & 0b00000011);
                        byte clarity = (byte)(voxels[x, y, z] & 0b00001100);
                        if (color == 0 && clarity == 0) continue;

                        float px = x / 16f;
                        float py = y / 16f * -1;
                        float pz = z / 16f;

                        MeshData mesh = gemVoxelMesh;
                        MeshData meshVoxOffset = metVoxOffset;

                        // assign new vertices based on position in voxel grid,
                        // also assign new uvs based on position to create the
                        // illusion of a single texture instead of tiled ones
                        for (int i = 0; i < mesh.xyz.Length; i += 3)
                        {
                            meshVoxOffset.xyz[i] = px + mesh.xyz[i];
                            meshVoxOffset.xyz[i + 1] = py + mesh.xyz[i + 1];
                            meshVoxOffset.xyz[i + 2] = pz + mesh.xyz[i + 2];
                        }

                        float textureSize = 32f / capi.BlockTextureAtlas.Size.Width;

                        float offsetX = px * textureSize;
                        float offsetY = (py * 32f) / capi.BlockTextureAtlas.Size.Width;
                        float offsetZ = pz * textureSize;

                        for (int i = 0; i < mesh.Uv.Length; i += 2)
                        {
                            meshVoxOffset.Uv[i] = mesh.Uv[i] + GameMath.Mod(offsetX + offsetY, textureSize);
                            meshVoxOffset.Uv[i + 1] = mesh.Uv[i + 1] + GameMath.Mod(offsetZ + offsetY, textureSize);

                            switch (color)
                            {
                                case 0:
                                    mesh.Rgba[i] /= 10;
                                    mesh.Rgba[i + 1] /= 10;
                                    mesh.Rgba[i + 2] /= 10;
                                    break;
                                case 1:
                                    mesh.Rgba[i] /= 5;
                                    mesh.Rgba[i + 1] /= 5;
                                    mesh.Rgba[i + 2] /= 5;
                                    break;
                                case 2:
                                    mesh.Rgba[i] /= 2;
                                    mesh.Rgba[i + 1] /= 2;
                                    mesh.Rgba[i + 2] /= 2;
                                    break;
                                case 3:
                                    break;
                            }
                            mesh.Rgba[i + 3] = (byte)(clarity * 10);

                        }

                        workItemMesh.AddMeshData(meshVoxOffset);
                    }
                }
            }
            //workItemMesh.AddTextureId(capi.ItemTextureAtlas.AtlasTextures[0].TextureId);
            return workItemMesh;
        }
    }
}
