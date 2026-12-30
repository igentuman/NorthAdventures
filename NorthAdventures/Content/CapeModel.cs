using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NorthAdventures.Content
{
    internal sealed class CapeModel
    {
        internal const string HoodName = "EikthyrHood";
        private enum Surface { GuardHair, Underfur, Frost, Horn, Leather, Bronze }

        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();

        internal static Material Pelt(Material source)
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Winter stag", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            var random = new System.Random(812);
            float Noise() => (float)random.NextDouble();
            for (int x = 0; x < size; ++x)
            {
                // The cape panel is centred at U=.481. The clasp and shoulder fringe
                // have separate UV islands to its right.
                float u = (x + .5f) / size;
                float side = Mathf.Abs(u - .481f);
                float bottom = .103f + .033f * Mathf.Cos(side * 49f) + .058f * Noise();
                float grain = .82f + .24f * Noise();
                for (int y = 0; y < size; ++y)
                {
                    float v = (y + .5f) / size;
                    if (u > .78f && v > .42f && v < .62f)
                    {
                        pixels[y * size + x] = new Color(.76f, .52f, .26f);
                        continue;
                    }
                    float width = .255f - v * .079f + .005f * Mathf.Sin(v * 157);
                    if (v < bottom || (v < .68f && side > width) || (v > .74f && u > .765f))
                        continue;
                    float streak = Mathf.PerlinNoise(side * 60, v * 9);
                    float shade = grain * (.7f + .46f * streak + .21f * Noise());
                    var brown = Color.Lerp(new Color(.18f, .10f, .088f), new Color(.45f, .255f, .193f),
                        Mathf.Clamp01(side * 13f) * (.55f + streak * .45f));
                    float frost = Mathf.Clamp01(.89f - (v - bottom) * 14f + Noise() * .32f);
                    var color = Color.Lerp(brown, new Color(.66f, .65f, .67f), frost) * shade;
                    color.a = 1;
                    pixels[y * size + x] = color;
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return new Material(source) { name = texture.name, mainTexture = texture };
        }

        internal static Material Trim(Material hood)
        {
            // Each strip runs from the dark root of a lock or tine to its light tip.
            var strips = new (Color32 root, Color32 tip)[]
            {
                (new Color32(47, 28, 24, 255), new Color32(123, 80, 57, 255)),
                (new Color32(66, 42, 34, 255), new Color32(185, 153, 117, 255)),
                (new Color32(85, 67, 59, 255), new Color32(226, 218, 198, 255)),
                (new Color32(100, 73, 48, 255), new Color32(246, 232, 198, 255)),
                (new Color32(56, 30, 20, 255), new Color32(132, 75, 38, 255)),
                (new Color32(132, 76, 33, 255), new Color32(227, 169, 86, 255))
            };
            var texture = new Texture2D(16, 16 * strips.Length, TextureFormat.RGBA32, false)
            {
                name = "Eikthyr trim", filterMode = FilterMode.Point
            };
            var noise = new System.Random(184);
            for (int i = 0; i < strips.Length; ++i)
            for (int x = 0; x < 16; ++x)
            {
                float value = (float)noise.NextDouble();
                float streak = i < (int)Surface.Horn ? .64f + .5f * value : .87f + .18f * value;
                for (int y = 0; y < 16; ++y)
                {
                    Color c = Color.Lerp(strips[i].root, strips[i].tip, y / 15f);
                    texture.SetPixel(x, 16 * i + y, c * (streak + .1f * (float)noise.NextDouble()));
                }
            }
            texture.Apply(false, true);
            var trim = new Material(hood) { name = texture.name, mainTexture = texture, color = Color.white };
            trim.DisableKeyword("_NORMALMAP");
            trim.SetTexture("_BumpMap", null);
            return trim;
        }

        internal static void Hood(Transform parent, SkinnedMeshRenderer original, Material trim)
        {
            var hood = Object.Instantiate(original, parent, false);
            hood.name = HoodName;
            hood.sharedMaterial = new Material(original.sharedMaterial) { color = new Color(.69f, .418f, .305f) };
            var mesh = Object.Instantiate(original.sharedMesh);
            hood.sharedMesh = mesh;
            var points = mesh.vertices;
            for (int i = 0; i < points.Length; i++)
            {
                points[i].x *= 1.26f;
                points[i].y *= 1.10f;
                // Round off the long rear point of the troll hood.
                if (points[i].z > .018f && points[i].y > .0012f)
                {
                    points[i].y = Mathf.Min(.00145f, points[i].y);
                    points[i].z = Mathf.Max(.0187f, points[i].z);
                }
            }
            mesh.vertices = points;
            mesh.RecalculateBounds();

            // The face opening sits on the left UV seam of the troll hood. Keep the
            // jaw and neck weights along it so the trim moves with the cloth.
            var coords = mesh.uv;
            var skin = mesh.boneWeights;
            var weights = new List<BoneWeight>();
            var fur = new CapeModel();
            var toBody = Matrix4x4.TRS(hood.transform.localPosition, hood.transform.localRotation, hood.transform.localScale);
            var random = new System.Random(713);
            for (int side = -1; side <= 1; side += 2)
            {
                var rim = Enumerable.Range(0, points.Length)
                    .Where(i => coords[i].x < .04f && side * points[i].x > -.00001f)
                    .OrderByDescending(i => points[i].z).ToArray();
                for (int i = 1; i < rim.Length; i++)
                {
                    int a = rim[i - 1], b = rim[i];
                    var start = toBody.MultiplyPoint3x4(points[a]);
                    var end = toBody.MultiplyPoint3x4(points[b]);
                    int count = Mathf.RoundToInt(Vector3.Distance(start, end) / .011f);
                    for (int j = 0; j < count; ++j)
                    {
                        float t = (j + .5f) / count;
                        var at = Vector3.Lerp(start, end, t);
                        float length = .025f + (float)random.NextDouble() * .046f;
                        float scatter = (float)random.NextDouble();
                        at += new Vector3(side * (scatter - .5f) * .023f, .01f * scatter, .016f * scatter);
                        var sweep = new Vector3(side * (.72f - scatter * .98f),
                            at.y > 1.951f ? -.46f : -.95f, .42f - scatter * .56f);
                        var shade = scatter < .25f ? Surface.GuardHair : (Surface)random.Next(1, 3);
                        fur.Tube(shade, (at + Vector3.back * .034f, .011f), (at, .022f),
                            (at + sweep * length * .56f + Vector3.forward * .007f, .014f), (at + length * sweep, 0));
                        var tuft = new Vector3(side * .033f, -.024f * scatter, -.043f);
                        fur.Tube(shade, (at, .014f), (at + tuft * .4f, .013f), (at + tuft, 0));
                        while (weights.Count < fur.vertices.Count) weights.Add(skin[t < .5f ? a : b]);
                    }
                }
            }
            var inverse = toBody.inverse;
            for (int i = 0; i < fur.vertices.Count; ++i)
                fur.vertices[i] = inverse.MultiplyPoint3x4(fur.vertices[i]);
            var edging = new GameObject("Fur").AddComponent<SkinnedMeshRenderer>();
            edging.transform.SetParent(hood.transform, false);
            var border = fur.Build("Hood edging");
            border.bindposes = mesh.bindposes;
            border.boneWeights = weights.ToArray();
            edging.sharedMesh = border;
            edging.localBounds = hood.localBounds;
            edging.sharedMaterial = trim;
        }

        internal static GameObject Mantle(Material trim)
        {
            var model = new CapeModel();
            var random = new System.Random(441);
            float Noise() => (float)random.NextDouble();
            for (int layer = 0; layer < 3; layer++)
            for (int i = 0; i < 48; i++)
            {
                float a = (i + layer * .38f + Noise() * .25f) * Mathf.PI / 24;
                float x = Mathf.Sin(a), z = Mathf.Cos(a);
                float rise = .103f * Mathf.Abs(x) + .052f * (1 - z);
                float length = .06f + Noise() * .108f - .026f * layer;
                if (z > .96f) length *= .65f;
                float height = .049f + rise * .75f + .021f * layer + .017f * Noise();
                float spread = .36f - .033f * layer + .033f * Noise();
                float drift = .099f * (Noise() - .5f);
                var root = new Vector3(.105f * x, height, .025f + .113f * z);
                var bend = new Vector3((spread - .088f) * x, height + .003f, .02f + .176f * z);
                var tip = new Vector3(spread * x + drift * z, height - length, .004f + (.221f + .054f * Noise()) * z - drift * x);
                float fluff = .032f + .02f * Noise() - .005f * layer;
                var shade = (Surface)Mathf.Clamp(layer + random.Next(-1, 1), 0, 2);
                model.Tube(shade, (root, .032f), (bend, fluff),
                    (Vector3.Lerp(bend, tip, .46f) + Vector3.up * .016f, fluff * .62f), (tip, 0));
                if (layer == 0) continue;
                var wisp = tip + new Vector3(.027f * z, -.055f * Noise(), -.027f * x);
                model.Tube(Noise() > .83f ? Surface.Frost : Surface.Underfur,
                    (bend, .025f), (Vector3.Lerp(bend, wisp, .47f) + Vector3.up * .021f, .016f), (wisp, 0));
            }
            for (int side = -1; side <= 1; side += 2) model.Antler(side);
            // The leather tab and bronze bezel sit over the join between the two pelts.
            model.Tube(Surface.Leather, (new Vector3(0, .074f, .187f), .047f),
                (new Vector3(0, .027f, .252f), .04f), (new Vector3(0, -.048f, .261f), 0));
            model.Tube(Surface.Bronze, (new Vector3(0, .027f, .247f), .039f),
                (new Vector3(0, .027f, .292f), .034f), (new Vector3(0, .027f, .296f), .022f));
            model.Tube(Surface.Horn, (new Vector3(0, .027f, .292f), .023f),
                (new Vector3(0, .027f, .308f), 0));
            var mantle = new GameObject("Mantle");
            mantle.AddComponent<MeshFilter>().sharedMesh = model.Build("Stag mantle");
            mantle.AddComponent<MeshRenderer>().sharedMaterial = trim;
            return mantle;
        }

        private void Antler(int side)
        {
            Vector3 At(float x, float y, float z) => new Vector3(side * x, y, z);
            var root = At(.19f, .205f, .07f);
            var fork = At(.343f, .278f, .046f);
            Tube(Surface.Horn, (root, .044f), (At(.271f, .263f, .088f), .04f), (fork, .031f),
                (At(.411f, .303f, .008f), .025f), (At(.46f, .36f, -.041f), .018f),
                (At(.478f, .438f, -.081f), .011f), (At(.467f, .505f, -.103f), 0));
            Tube(Surface.Horn, (fork, .025f), (At(.389f, .32f, .077f), .018f),
                (At(.403f, .369f, .089f), .012f), (At(.397f, .431f, .082f), 0));
            Tube(Surface.Horn, (At(.28f, .264f, .085f), .023f), (At(.303f, .29f, .133f), .015f),
                (At(.312f, .35f, .155f), 0));
            Tube(Surface.Horn, (At(.245f, .246f, .089f), .028f), (At(.304f, .213f, .159f), .021f),
                (At(.387f, .193f, .189f), .014f), (At(.444f, .219f, .202f), 0));
            Tube(Surface.Horn, (root, .029f), (At(.22f, .209f, .157f), .023f),
                (At(.205f, .164f, .205f), .018f), (At(.18f, .088f, .229f), 0));
            var a = At(.195f, .206f, .073f);
            var b = At(.27f, .263f, .085f);
            Tube(Surface.Leather, (a, .054f), (b, .048f));
            for (int i = 0; i < 3; i++)
            {
                float t = i * .42f, r = .057f - .006f * t;
                Tube(Surface.Bronze, (Vector3.Lerp(a, b, t), r), (Vector3.Lerp(a, b, t + .13f), r));
            }
        }

        private void Tube(Surface surface, params (Vector3 center, float radius)[] path)
        {
            int sides = surface < Surface.Horn ? 5 : 7;
            var u = Vector3.forward;
            for (int row = 0; row < path.Length; row++)
            {
                var (center, radius) = path[row];
                var before = path[Mathf.Max(0, row - 1)].center;
                var after = path[Mathf.Min(row + 1, path.Length - 1)].center;
                var axis = (after - before).normalized;
                if (Mathf.Abs(Vector3.Dot(axis, u)) > .99f) u = Vector3.right;
                var v = Vector3.Cross(axis, u).normalized;
                u = Vector3.Cross(v, axis);
                for (int i = 0; i <= sides; i++)
                {
                    float angle = 2 * Mathf.PI * i / sides;
                    int n = vertices.Count;
                    vertices.Add(center + radius * (Mathf.Cos(angle) * u + Mathf.Sin(angle) * v));
                    float t = row / (float)(path.Length - 1);
                    uv.Add(new Vector2(i / (float)sides, ((int)surface + .04f + .92f * t) / 6));
                    if (i == 0 || row == 0) continue;
                    int prev = n - sides - 1;
                    Triangle(prev - 1, prev, n);
                    if (radius > 0) Triangle(prev - 1, n, n - 1);
                }
            }
        }

        private void Triangle(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        private Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        }
    }
}
