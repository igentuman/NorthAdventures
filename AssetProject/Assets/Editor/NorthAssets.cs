using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class NorthAssets
{
    internal const string Generated = "Assets/Generated/";
    const string Models = "../NorthAdventures/models/";
    const string Sounds = "../NorthAdventures/sounds/";
    const string Hat = "NA_SantaHat";
    const string Gift = "NA_GiftBox";
    internal const string Sled = "NA_Sled";
    const string SledWood = "NA_SledWood";
    internal const string Monster = "NA_EvilSanta";

    [MenuItem("North Adventures/Build assets")]
    public static void Build()
    {
        const BuildTarget windows = BuildTarget.StandaloneWindows64;
        const BuildTarget linux = BuildTarget.StandaloneLinux64;
        foreach (var target in new[] { windows, linux })
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
                throw new InvalidOperationException($"Install Unity build support for {target}.");

        // Unity's default Windows API list can leave Vulkan out of the compiled shaders.
        PlayerSettings.SetUseDefaultGraphicsAPIs(windows, false);
        PlayerSettings.SetGraphicsAPIs(windows, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan });
        PlayerSettings.SetUseDefaultGraphicsAPIs(linux, false);
        PlayerSettings.SetGraphicsAPIs(linux, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLCore });

        Directory.CreateDirectory(Generated);
        AssetDatabase.Refresh();
        using (var hat = ZipFile.OpenRead(Models + "66f68b95f3054f649f73170b47019ed0_fbx.zip"))
        {
            CreateVisual(hat, Hat, "3d094db3-ed6a-4654-833e-c300f4403233.png",
                Quaternion.Euler(25, 0, 0), 0.30f);
        }
        using (var gift = ZipFile.OpenRead(Models + "7cae1c46-057b-4122-aab5-fd5fe32414fc_fbx.zip"))
        {
            CreateVisual(gift, Gift, "giftbox.png", Quaternion.identity, 0.50f);
        }
        using (var sled = ZipFile.OpenRead(Models + "NA_Sled.zip"))
        {
            CreateSled(sled);
        }
        var greeting = ImportSound("331333__metaepitome__santa-claus-merry-christmas-ho-ho-ho.mp3",
            "NA_SantaGreeting");
        var flyby = ImportSound("551326__sounds-mp3__santa-claus-laughing.mp3", "NA_SleighFlyby");
        AssetDatabase.SaveAssets();
        var winter = new[] { Hat + ".prefab", Gift + ".prefab", Sled + ".prefab",
            greeting, flyby, "NorthSnow.shader", "NorthLeaves.shader", "NorthFrost.shader", "NorthGlow.shader", "NorthFlame.shader" };
        BuildBundle(windows, "Build/win-x64", "northadventures_winter", winter);
        BuildBundle(linux, "Build/linux-x64", "northadventures_winter", winter);

        // Keep the restricted RigModels asset and its license outside the plugin output.
        const string local = "Build/LocalOnly";
        Directory.CreateDirectory(local);
        using (var monster = ZipFile.OpenRead(Models + "VLEQLYE4LRTRO69EG9RCQ36TL_FBX.zip"))
        {
            RequireEntry(monster, "License.txt").ExtractToFile(local + "/License.txt", true);
            CreateVisual(monster, Monster, "texture.jpg", Quaternion.Euler(0, -90, 0), 2.4f);
        }
        AssetDatabase.SaveAssets();
        BuildBundle(linux, local, "northadventures_evilsanta", Monster + ".prefab");
    }

    static string ImportSound(string source, string name)
    {
        string file = name + ".mp3";
        string path = Generated + file;
        File.Copy(Sounds + source, path, true);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        if (!AssetDatabase.LoadAssetAtPath<AudioClip>(path))
            throw new InvalidDataException($"Could not import {path}");
        return file;
    }

    static ZipArchiveEntry RequireEntry(ZipArchive archive, string file) =>
        archive.GetEntry(file) ?? throw new InvalidDataException($"Missing model archive entry: {file}");

    static T Import<T>(ZipArchiveEntry entry, string name) where T : Object
    {
        string path = Generated + name + Path.GetExtension(entry.Name);
        entry.ExtractToFile(path, true);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (!asset) throw new InvalidDataException($"Could not import {path}");
        return asset;
    }

    static void CreateVisual(ZipArchive archive, string name, string albedo, Quaternion rotation,
        float size)
    {
        var model = Import<GameObject>(archive.Entries.Single(e => e.Name.EndsWith(".fbx")), name);
        var filter = model.GetComponentsInChildren<MeshFilter>().Single();
        var mesh = Object.Instantiate(filter.sharedMesh);
        mesh.name = name;
        var transform = Matrix4x4.Rotate(rotation) * filter.transform.localToWorldMatrix;
        Vector3[] vertices = mesh.vertices.Select(transform.MultiplyPoint3x4).ToArray();
        var bounds = new Bounds(vertices[0], Vector3.zero);
        foreach (var vertex in vertices) bounds.Encapsulate(vertex);
        Vector3 origin = bounds.center;
        origin.y = bounds.min.y;
        float scale = size / bounds.size.y;
        if (name == Hat)
        {
            // The pompom shifts the full mesh centre away from the head opening.
            var rim = new Bounds(vertices.OrderBy(v => v.y).First(), Vector3.zero);
            foreach (var v in vertices)
                if (v.y < bounds.min.y + 0.32f * bounds.size.y) rim.Encapsulate(v);
            origin = rim.center;
            scale = size / rim.size.x;
        }
        mesh.vertices = vertices.Select(v => (v - origin) * scale).ToArray();
        var normals = transform.inverse.transpose;
        mesh.normals = mesh.normals.Select(n => normals.MultiplyVector(n).normalized).ToArray();
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        AssetDatabase.CreateAsset(mesh, Generated + name + ".asset");

        var material = new Material(Shader.Find(name == Monster ? "Standard (Specular setup)" : "Standard"));
        material.mainTexture = Import<Texture2D>(RequireEntry(archive, albedo), name + "_Albedo");
        material.SetFloat("_Glossiness", 0.15f);
        if (name == Monster)
        {
            material.SetTexture("_BumpMap", Import<Texture2D>(RequireEntry(archive, "texture_N.jpg"), name + "_Normal"));
            material.SetTexture("_SpecGlossMap", Import<Texture2D>(RequireEntry(archive, "texture_S.jpg"), name + "_Specular"));
            material.SetFloat("_GlossMapScale", 0.25f);
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_SPECGLOSSMAP");
        }
        AssetDatabase.CreateAsset(material, Generated + name + ".mat");

        var root = new GameObject(name);
        try
        {
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (name == Hat)
            {
                var snow = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/NorthFrost.shader"));
                snow.mainTexture = material.mainTexture;
                snow.SetFloat("_SnowOnly", 1f);
                AssetDatabase.CreateAsset(snow, Generated + name + "_Snow.mat");
                renderer.sharedMaterials = new[] { material, snow };
            }
            if (!PrefabUtility.SaveAsPrefabAsset(root, Generated + name + ".prefab"))
                throw new InvalidOperationException("Failed to save " + name);
            Debug.Log($"{name} bounds: {mesh.bounds:F4}, triangles: {mesh.triangles.Length / 3}");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // tools/SledModel/sled.py already exports the final size, orientation and origin.
    // Wood faces have their own slot in every mesh, so they can share the cart material in game.
    static void CreateSled(ZipArchive archive)
    {
        var model = Import<GameObject>(RequireEntry(archive, "sled.fbx"), Sled);
        var material = new Material(Shader.Find("Standard"));
        material.mainTexture = Import<Texture2D>(RequireEntry(archive, "albedo.png"), Sled + "_Albedo");
        material.SetTexture("_MetallicGlossMap", Import<Texture2D>(RequireEntry(archive, "metallic.png"), Sled + "_Metallic"));
        material.EnableKeyword("_METALLICGLOSSMAP");
        AssetDatabase.CreateAsset(material, Generated + Sled + ".mat");
        var wood = new Material(Shader.Find("Standard")) { mainTexture = Import<Texture2D>(RequireEntry(archive, "wood.png"), SledWood) };
        wood.SetFloat("_Glossiness", .12f);
        AssetDatabase.CreateAsset(wood, Generated + SledWood + ".mat");

        var root = Object.Instantiate(model);
        try
        {
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                // The imported slots are named after the materials in sled.py.
                renderer.sharedMaterials = renderer.sharedMaterials.Select(m => m.name == SledWood ? wood : material).ToArray();
                Debug.Log($"{Sled}/{renderer.name} bounds: {renderer.bounds:F4}, " +
                    string.Join(" + ", renderer.sharedMaterials.Select(m => m.name)));
                if (renderer.name == SledWood && renderer.sharedMaterials.Any(m => m != wood))
                    throw new InvalidDataException("Sled wood lost its material slot");
            }
            if (!PrefabUtility.SaveAsPrefabAsset(root, Generated + Sled + ".prefab"))
                throw new InvalidOperationException("Failed to save " + Sled);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    static string AssetPath(string file) =>
        file.EndsWith(".shader", StringComparison.Ordinal) ? "Assets/" + file : Generated + file;

    static void BuildBundle(BuildTarget target, string directory, string bundleName, params string[] files)
    {
        Directory.CreateDirectory(directory);
        var build = new AssetBundleBuild
        {
            assetBundleName = bundleName,
            assetNames = files.Select(file => AssetPath(file)).ToArray(),
            addressableNames = files.Select(Path.GetFileNameWithoutExtension).ToArray()
        };
        var manifest = BuildPipeline.BuildAssetBundles(directory, new[] { build },
            BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.ChunkBasedCompression, target);
        if (!manifest || !manifest.GetAllAssetBundles().Contains(bundleName))
            throw new InvalidOperationException($"Failed to build {bundleName} for {target}");

        var bundle = AssetBundle.LoadFromFile(Path.GetFullPath(Path.Combine(directory, bundleName)));
        if (!bundle) throw new InvalidOperationException("Failed to reopen " + bundleName);
        try
        {
            foreach (string file in files)
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (file.EndsWith(".shader", StringComparison.Ordinal))
                {
                    var shader = bundle.LoadAsset<Shader>(name);
                    if (!shader || ShaderUtil.ShaderHasError(shader))
                        throw new InvalidOperationException("Invalid shader " + name);
                    continue;
                }
                if (file.EndsWith(".mp3", StringComparison.Ordinal))
                {
                    var clip = bundle.LoadAsset<AudioClip>(name);
                    if (!clip || clip.samples <= 0 || clip.channels != 1)
                        throw new InvalidOperationException("Invalid positional sound " + name);
                    Debug.Log($"Verified {bundleName}/{name} ({clip.length:F2} s)");
                    continue;
                }
                var prefab = bundle.LoadAsset<GameObject>(name);
                if (!prefab) throw new InvalidOperationException("Missing prefab " + name);
                var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
                if (filters.Length != (name == Sled ? 7 : 1))
                    throw new InvalidOperationException("Unexpected mesh count in " + name);
                foreach (var filter in filters)
                {
                    var mesh = filter.sharedMesh;
                    var slots = filter.GetComponent<MeshRenderer>().sharedMaterials;
                    var mat = slots.FirstOrDefault();
                    if (!mesh || mesh.vertexCount == 0 || !mesh.HasVertexAttribute(VertexAttribute.Normal) ||
                        !mesh.HasVertexAttribute(VertexAttribute.TexCoord0) || slots.Any(m => !m || !m.mainTexture) || !mat ||
                        (name == Sled && (slots.Length != mesh.subMeshCount ||
                            slots.Any(m => m.name != SledWood && !m.GetTexture("_MetallicGlossMap")))) ||
                        (name == Monster && (!mesh.HasVertexAttribute(VertexAttribute.Tangent) ||
                            !mat.GetTexture("_BumpMap") || !mat.GetTexture("_SpecGlossMap"))))
                        throw new InvalidOperationException("Incomplete visual " + name);
                }
                Debug.Log($"Verified {bundleName}/{name}");
            }
        }
        finally
        {
            bundle.Unload(true);
        }
    }
}

class NorthAssetImporter : AssetPostprocessor
{
    void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith(NorthAssets.Generated, StringComparison.Ordinal)) return;
        // Both voices come from a single moving or stationary point in the world.
        ((AudioImporter)assetImporter).forceToMono = true;
    }

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(NorthAssets.Generated, StringComparison.Ordinal)) return;
        var importer = (ModelImporter)assetImporter;
        // Only the sled has several materials, and CreateSled needs their names to tell the slots apart.
        importer.materialImportMode = assetPath == NorthAssets.Generated + NorthAssets.Sled + ".fbx"
            ? ModelImporterMaterialImportMode.ImportViaMaterialDescription : ModelImporterMaterialImportMode.None;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
        importer.importAnimation = false;
        // The monster FBX has UVs but no vertex normals.
        if (assetPath == NorthAssets.Generated + NorthAssets.Monster + ".fbx")
            importer.importNormals = ModelImporterNormals.Calculate;
    }

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(NorthAssets.Generated, StringComparison.Ordinal)) return;
        var importer = (TextureImporter)assetImporter;
        if (assetPath.EndsWith("_Normal.jpg", StringComparison.Ordinal))
            importer.textureType = TextureImporterType.NormalMap;
        importer.maxTextureSize = 1024;
        // The metallic map keeps smoothness in its alpha channel.
        bool metallic = assetPath.EndsWith("_Metallic.png", StringComparison.Ordinal);
        importer.sRGBTexture = !metallic;
        importer.alphaSource = metallic ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        importer.mipmapEnabled = true;
        // Match the game's own small unfiltered textures.
        if (assetPath.StartsWith(NorthAssets.Generated + NorthAssets.Sled, StringComparison.Ordinal))
        {
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
        }
    }
}
