using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.MathTools;

namespace GemCuttingAndJewellery.Systems.Microblock
{


    internal class SimplexNoise3D
    {
        private int[] perm;

        public SimplexNoise3D(int seed)
        {
            var rng = new Random(seed);
            perm = Enumerable.Range(0, 256)
                .OrderBy(_ => rng.Next())
                .Concat(Enumerable.Range(0, 256).OrderBy(_ => rng.Next()))
                .ToArray();
        }

        public float Sample(float x, float y, float z)
        {
            // Simple value noise — good enough for rocky shapes
            int xi = (int)Math.Floor(x) & 255;
            int yi = (int)Math.Floor(y) & 255;
            int zi = (int)Math.Floor(z) & 255;

            float xf = x - (float)Math.Floor(x);
            float yf = y - (float)Math.Floor(y);
            float zf = z - (float)Math.Floor(z);

            // Smoothstep
            float u = Fade(xf), v = Fade(yf), w = Fade(zf);

            int aaa = perm[perm[perm[xi] + yi] + zi];
            int aba = perm[perm[perm[xi] + yi + 1] + zi];
            int aab = perm[perm[perm[xi] + yi] + zi + 1];
            int abb = perm[perm[perm[xi] + yi + 1] + zi + 1];
            int baa = perm[perm[perm[xi + 1] + yi] + zi];
            int bba = perm[perm[perm[xi + 1] + yi + 1] + zi];
            int bab = perm[perm[perm[xi + 1] + yi] + zi + 1];
            int bbb = perm[perm[perm[xi + 1] + yi + 1] + zi + 1];

            return Lerp(w,
                Lerp(v, Lerp(u, aaa, baa), Lerp(u, aba, bba)),
                Lerp(v, Lerp(u, aab, bab), Lerp(u, abb, bbb))
            ) / 255f; // normalize to 0..1
        }

        float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);
        float Lerp(float t, float a, float b) => a + t * (b - a);
    }

    public class RockyShapeGrid
    {
        public byte[,,] Cells;
        public int Size;

        private (float, float, int) getGenerationParams(EnumDistribution qualityEnum, EnumDistribution sizeEnum)
        {
            //Returns noiseScale, noiseStrength, and distribution model as integer
            switch (qualityEnum, sizeEnum)
            {
                case (EnumDistribution.GAUSSIAN, EnumDistribution.GAUSSIAN):
                    return (0.2f, 0.2f, 1);
                case (EnumDistribution.GAUSSIAN, EnumDistribution.INVEXP):
                    return (0.3f, 0.5f, 1);
                case (EnumDistribution.INVEXP, EnumDistribution.GAUSSIAN):
                    return (0.2f, 0.4f, 4);
                case (EnumDistribution.INVEXP, EnumDistribution.INVEXP):
                    return (0.2f, 0.5f, 4);
                case (EnumDistribution.STRONGERINVEXP, EnumDistribution.INVEXP):
                    return (0.3f, 0.5f, 1);
                case (EnumDistribution.STRONGERINVEXP, EnumDistribution.STRONGERINVEXP):
                    return (0.2f, 0.3f, 3);
                case (EnumDistribution.INVEXP, EnumDistribution.STRONGINVEXP):
                    return (0.3f, 0.3f, 3);
                default:
                    return (0.4f, 0.2f, 2);
            }
        }

        public RockyShapeGrid(int size, int seed, EnumDistribution qualityEnum, EnumDistribution sizeEnum)
        {
            Size = size;
            byte[,,] cells = new byte[size, size, size];
            var noise = new SimplexNoise3D(seed);

            Vec3i center = new Vec3i(size / 2, 2, size / 2);
            float radius = center.X; // base sphere radius, slightly inset
            
            (float, float, int) parameters = getGenerationParams(qualityEnum, sizeEnum);
            float distributionFloat = 0;

            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    for (int z = 0; z < size; z++)
                    {
                        float dx = Math.Abs(x - center.X);
                        float dy = Math.Abs(y - center.Y);
                        float dz = Math.Abs(z - center.Z);
                        
                        //float dist = Math.Max(dx, Math.Max(dy, dz));
                        switch (parameters.Item3)
                        {
                            case 0:
                                distributionFloat = MengerDist(dx, dy, dz, 4);
                                break;
                            case 1:
                                distributionFloat = SierpinskiDist(dx, dy, dz, 4);
                                break;
                            case 2:
                                distributionFloat = MandelboxDist(dx, dy, dz, 2);
                                break;
                            case 3:
                                distributionFloat = SmoothMin(DodecahedronDist(dx, dy, dz), SierpinskiDist(dx,dy,dz,4), 0.2f);
                                break;
                            case 4:
                                distributionFloat = SmoothMin(MandelboxDist(dx, dy, dz, 4), DodecahedronDist(dx,dy,dz), 0.2f);
                                break;
                        }

                        // Sample noise at multiple frequencies (FBM)
                        float n = noise.Sample(x * parameters.Item1, y * parameters.Item1, z * parameters.Item1);
                        float n2 = noise.Sample(x * parameters.Item1 * 2f, y * parameters.Item1 * 2f, z * parameters.Item1 * 2f) * 0.5f;
                        float n3 = noise.Sample(x * parameters.Item1 * 4f, y * parameters.Item1 * 4f, z * parameters.Item1 * 4f) * 0.25f;
                        float fbm = (n + n2 + n3) / 1.75f; // normalized FBM

                        // Displace the sphere surface by noise
                        float threshold =  radius - parameters.Item2 * size * (fbm);
                        if (distributionFloat < threshold)
                        {
                            cells[x, y, z] = (byte)Random.Shared.Next(1, 7); // random gem color and clarity (1-6)
                        }
                    }
            Cells = FloodFillFromCenter(cells, Size, center);
        }
        private byte[,,] FloodFillFromCenter(byte[,,] cells, int size, Vec3i center)
        {
            byte[,,] connected = new byte[size, size, size];

            // If center isn't solid the shape is broken — just return as-is
            if (cells[center.X, center.Y, center.Z] == 0) return cells;

            var queue = new Queue<(int x, int y, int z)>();
            queue.Enqueue((center.X, center.Y, center.Z));
            connected[center.X, center.Y, center.Z] = cells[center.X, center.Y, center.Z];

            int[] dx = { 1, -1, 0, 0, 0, 0 };
            int[] dy = { 0, 0, 1, -1, 0, 0 };
            int[] dz = { 0, 0, 0, 0, 1, -1 };

            while (queue.Count > 0)
            {
                var (x, y, z) = queue.Dequeue();

                for (int f = 0; f < 6; f++)
                {
                    int nx = x + dx[f];
                    int ny = y + dy[f];
                    int nz = z + dz[f];

                    if (nx < 0 || ny < 0 || nz < 0
                     || nx >= size || ny >= size || nz >= size) continue;

                    if (cells[nx, ny, nz] == 0) continue;  // empty
                    if (connected[nx, ny, nz] != 0) continue; // already visited

                    connected[nx, ny, nz] = cells[nx, ny, nz];
                    queue.Enqueue((nx, ny, nz));
                }
            }

            return connected;
        }

        float SmoothMin(float a, float b, float k)
        {
            float h = Math.Max(k - Math.Abs(a - b), 0f) / k;
            return Math.Min(a, b) - h * h * k * 0.25f;
        }

        float OctahedronDist(float dx, float dy, float dz, float size)
        {
            // L1 norm — natural octahedron
            return (Math.Abs(dx) + Math.Abs(dy) + Math.Abs(dz)) - size;
        }

        float MandelboxDist(float x, float y, float z, int iterations, float scale = -3f)
        {
            float ox = x, oy = y, oz = z;
            float dr = 1f;

            for (int i = 0; i < iterations; i++)
            {
                // Box fold
                x = Math.Clamp(x, -1f, 1f) * 2f - x;
                y = Math.Clamp(y, -1f, 1f) * 2f - y;
                z = Math.Clamp(z, -1f, 1f) * 2f - z;

                // Sphere fold
                float r2 = x * x + y * y + z * z;
                if (r2 < 0.25f) { float k = 4f; x *= k; y *= k; z *= k; dr *= k; }
                else if (r2 < 1f) { float k = 1f / r2; x *= k; y *= k; z *= k; dr *= k; }

                x = x * scale + ox;
                y = y * scale + oy;
                z = z * scale + oz;
                dr = dr * Math.Abs(scale) + 1f;
            }

            float r = (float)Math.Sqrt(x * x + y * y + z * z);
            return r / Math.Abs(dr);
        }

        float DodecahedronDist(float x, float y, float z)
        {
            // Fold along dodecahedron symmetry planes
            float phi = (1f + (float)Math.Sqrt(5f)) / 2f; // golden ratio
            Vec3f n1 = new Vec3f(1, phi, 0).Normalize();
            Vec3f n2 = new Vec3f(0, 1, phi).Normalize();
            Vec3f n3 = new Vec3f(phi, 0, 1).Normalize();

            x = Math.Abs(x); y = Math.Abs(y); z = Math.Abs(z);
            float d1 = x * n1.X + y * n1.Y + z * n1.Z;
            float d2 = x * n2.X + y * n2.Y + z * n2.Z;
            float d3 = x * n3.X + y * n3.Y + z * n3.Z;

            return Math.Max(d1, Math.Max(d2, d3)) - 1f;
        }

        float SierpinskiDist(float x, float y, float z, int iterations)
        {
            float scale = 4f;
            for (int i = 0; i < iterations; i++)
            {
                // Fold space
                if (x + y < 0) { float t = x; x = -y; y = -t; }
                if (x + z < 0) { float t = x; x = -z; z = -t; }
                if (y + z < 0) { float t = y; y = -z; z = -t; }

                x = scale * x - 1f * (scale - 1f);
                y = scale * y - 1f * (scale - 1f);
                z = scale * z - 1f * (scale - 1f);
            }
            return (float)Math.Sqrt(x * x + y * y + z * z) * (float)Math.Pow(scale, -iterations);
        }

        float MengerDist(float x, float y, float z, int iterations)
        {
            float dist = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z))) - 1f;
            float scale = 2f;
            for (int i = 0; i < iterations; i++)
            {
                scale *= 3f;
                float ax = Math.Abs((x * scale % 2f) - 1f);
                float ay = Math.Abs((y * scale % 2f) - 1f);
                float az = Math.Abs((z * scale % 2f) - 1f);

                // Cross SDF — remove tubes along each axis
                float crossDist = Math.Min(
                    Math.Max(ax, ay),
                    Math.Min(Math.Max(ay, az), Math.Max(ax, az))
                ) - 1f / 3f;

                dist = Math.Max(dist, -crossDist / scale);
            }
            return dist;
        }

    }
}
