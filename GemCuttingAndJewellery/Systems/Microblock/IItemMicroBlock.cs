using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace GemCuttingAndJewellery.Systems.Microblock
{
    internal interface IItemMicroBlock 
    {
        //Voxels have [bitsPerPart] number of bits to represent a single aspect of a voxel.
        //This means that each byte can represent 8 / [partsPerByte] number of voxels with 
        //[partsPerByte] different aspects.

        //In a gem's case, there will be 2 aspects per voxel, each having 4 states. The aspects
        //being clarity and color, clarity determines opacity and color determines a color
        //depending on the gemtype.
        //0 in both aspects means the voxel is empty

        /// <summary>
        /// Number of bits per part, must be <= 8 and be a factor of 8
        /// </summary>
        int BitsPerPart { get; set; }
        /// <summary>
        /// Number of parts within a byte, calculated as 8 / bitsPerPart
        /// </summary>
        int partsPerByte { get => 8 / BitsPerPart; }
        /// <summary>
        /// Number of parts within a voxel, partsPerVoxel * bitsPerPart must be a factor of 8
        /// </summary>
        int PartsPerVoxel { get; set; }
        /// <summary>
        /// Number of voxels that can be represented in a single byte, 
        /// calculated as partsPerByte / partsPerVoxel
        /// </summary>
        int voxelsPerByte { get => partsPerByte / PartsPerVoxel; }
        /// <summary>
        /// Serializes a 3D array of voxels into a byte array. Condensing 
        /// voxel data based on the number of bits per part and parts per byte. 
        /// </summary>
        /// <param name="voxels"></param>
        /// <returns></returns>
        public byte[] serializeVoxels(byte[,,] voxels)
        {
            byte[] data = new byte[(voxels.GetLength(0) * voxels.GetLength(1) * voxels.GetLength(2) * voxelsPerByte)];
            int pos = 0;
            for (int i = 0; i<voxels.GetLength(0); i++)
            {
                for(int j = 0; j<voxels.GetLength(1); j++)
                {
                    for(int k = 0; k<voxels.GetLength(2); k++)
                    {
                        int bitPosWithinByte = BitsPerPart * (pos % partsPerByte);
                        data[pos / partsPerByte] |= (byte)(voxels[i, j, k] & (int)Math.Pow(2, BitsPerPart)-1 << bitPosWithinByte);
                        pos++;
                    }
                }
            }
            return data;
        }

        public byte[,,] deserializeVoxels(byte[] data, byte[,,] voxels)
        {
            byte[,,] tmpVoxels = new byte[voxels.GetLength(0), voxels.GetLength(1), voxels.GetLength(2)];
            if (data == null || data.Length < voxels.GetLength(0) * voxels.GetLength(1) * voxels.GetLength(2) / voxelsPerByte) return tmpVoxels;

            int pos = 0;
            for (int i = 0; i < voxels.GetLength(0); i++)
            {
                for (int j = 0; j < voxels.GetLength(1); j++)
                {
                    for (int k = 0; k < voxels.GetLength(2); k++)
                    {
                        int bitPosWithinByte = BitsPerPart * (pos % partsPerByte);
                        tmpVoxels[i, j, k] = (byte)((data[pos / partsPerByte] >> bitPosWithinByte) & (int)Math.Pow(2, BitsPerPart) - 1);
                        pos++;
                    }
                }
            }
            return tmpVoxels;
        }

        MeshData GenMesh(ICoreClientAPI capi, ItemStack workItemStack, byte[,,] voxels, out int textureId);

        MeshData GenMesh(ICoreClientAPI capi, ItemStack workItemStack, byte[,,] voxels, byte[,,] voxelsMods, out int textureId);

    }
}
