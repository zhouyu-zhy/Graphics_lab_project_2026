using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Stein Games M700 的静态近景外观；游戏逻辑仍由 WeaponController 负责。</summary>
public sealed class M700ViewModel : MonoBehaviour
{
    const string AssetRoot = "SteinM700/";
    static readonly string[] Sizes = { "512", "1024", "2048" };
    static readonly Vector3 MagazineAnchor = new Vector3(0f, -.048f, .319f);
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly List<GameObject> generatedRoots = new List<GameObject>();
    readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    Material gunMaterial;
    Material mountMaterial;
    Transform magazine;
    Texture2D albedo, normal, mask;
    int textureTier = -1;
    bool ready;

    public bool Ready => ready;
    public int TextureResolution => textureTier >= 0 ? int.Parse(Sizes[textureTier]) : 0;

    public static M700ViewModel TryInstall(Transform weaponRoot, Transform oldMagazine,
        Material opticMaterial, GraphicsQualityManager quality)
    {
        var data = Resources.Load<TextAsset>(AssetRoot + "M700");
        var shader = opticMaterial ? opticMaterial.shader : Shader.Find("Universal Render Pipeline/Lit");
        if (!data || !shader) return null;
        var visual = weaponRoot.gameObject.AddComponent<M700ViewModel>();
        try
        {
            visual.Build(data.bytes, shader, opticMaterial);
            visual.ApplyTextureTier(quality.CurrentTier);
            if (!visual.albedo || !visual.normal || !visual.mask)
                throw new InvalidDataException("M700 PBR textures were not imported.");
            visual.Hide(weaponRoot.GetComponent<Renderer>());
            if (oldMagazine) visual.Hide(oldMagazine.GetComponent<Renderer>());
            visual.ready = true;
            quality.RegisterM700(visual);
            Debug.Log("[M700] Loaded Stein Games mesh + PBR textures; original firing parameters preserved.");
            return visual;
        }
        catch (Exception error)
        {
            Debug.LogWarning("[M700] Keeping original visual: " + error.Message);
            visual.enabled = false;
            Destroy(visual);
            return null;
        }
    }

    void Hide(Renderer renderer)
    {
        if (!renderer || !renderer.enabled) return;
        hiddenRenderers.Add(renderer);
        renderer.enabled = false;
    }

    void Build(byte[] bytes, Shader shader, Material opticMaterial)
    {
        gunMaterial = new Material(shader) { name = "M700 / URP PBR", enableInstancing = true };
        gunMaterial.SetColor("_BaseColor", Color.white);
        gunMaterial.SetFloat("_Metallic", 1f);
        gunMaterial.SetFloat("_Smoothness", 1f);
        gunMaterial.SetFloat("_BumpScale", 1f);
        gunMaterial.SetFloat("_OcclusionStrength", 1f);
        gunMaterial.SetFloat("_SmoothnessTextureChannel", 0f);
        gunMaterial.EnableKeyword("_NORMALMAP");
        gunMaterial.EnableKeyword("_METALLICSPECGLOSSMAP");
        gunMaterial.EnableKeyword("_OCCLUSIONMAP");
        using var reader = new BinaryReader(new MemoryStream(bytes));
        int count = reader.ReadInt32();
        if (count != 3) throw new InvalidDataException("Unexpected M700 mesh format.");
        for (int part = 0; part < count; part++)
        {
            var name = new StringBuilder();
            byte value;
            while ((value = reader.ReadByte()) != 0) name.Append((char)value);
            int vertexCount = reader.ReadInt32();
            if (vertexCount <= 0 || vertexCount > 200000 || vertexCount % 3 != 0)
                throw new InvalidDataException("Invalid M700 vertex count.");
            var vertices = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var uvs = new Vector2[vertexCount];
            var indices = new int[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                vertices[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                uvs[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                indices[i] = i;
            }
            var mesh = new Mesh
            {
                name = "M700 / " + name,
                indexFormat = vertexCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                vertices = vertices,
                normals = normals,
                uv = uvs,
                triangles = indices
            };
            meshes.Add(mesh);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            var go = new GameObject("M700 / " + name);
            generatedRoots.Add(go);
            go.transform.SetParent(transform, false);
            go.layer = ScopeDisplay.ViewModelLayer;
            if (name.ToString() == "Magazine")
            {
                magazine = new GameObject("M700 / magazine pivot").transform;
                generatedRoots.Add(magazine.gameObject);
                magazine.SetParent(transform, false);
                magazine.localPosition = MagazineAnchor;
                go.transform.SetParent(magazine, false);
                go.transform.localPosition = -MagazineAnchor;
            }
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = name.ToString() == "Optic" ? opticMaterial : gunMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbesAndSkybox;
        }
        if (reader.BaseStream.Position != reader.BaseStream.Length)
            throw new InvalidDataException("Unexpected M700 mesh trailing bytes.");
        BuildMount(shader);
    }

    void BuildMount(Shader shader)
    {
        var mount = new GameObject("M700 / sight mount");
        generatedRoots.Add(mount);
        mount.transform.SetParent(transform, false);
        mount.layer = ScopeDisplay.ViewModelLayer;
        mountMaterial = new Material(shader) { name = "M700 / mount finish", enableInstancing = true };
        mountMaterial.SetColor("_BaseColor", new Color(.15f, .16f, .17f));
        mountMaterial.SetFloat("_Metallic", .72f);
        mountMaterial.SetFloat("_Smoothness", .48f);
        // Existing sight shell spans x ±.048, y .088...168, z .301...34.
        // Bridge the receiver rail (.025) to the shell without covering the lens window (.121...149).
        Piece(new Vector3(0f, .058f, .32f), new Vector3(.086f, .084f, .066f));
        Piece(new Vector3(-.056f, .126f, .32f), new Vector3(.018f, .084f, .066f));
        Piece(new Vector3(.056f, .126f, .32f), new Vector3(.018f, .084f, .066f));
        Piece(new Vector3(0f, .174f, .32f), new Vector3(.128f, .016f, .066f));

        void Piece(Vector3 center, Vector3 size)
        {
            var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            generatedRoots.Add(piece);
            piece.transform.SetParent(mount.transform, false);
            piece.transform.localPosition = center;
            piece.transform.localScale = size;
            piece.layer = ScopeDisplay.ViewModelLayer;
            var collider = piece.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            var renderer = piece.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = mountMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }

    public void ApplyTextureTier(int tier)
    {
        tier = Mathf.Clamp(tier, 0, 2);
        if (textureTier == tier || !gunMaterial) return;
        string size = Sizes[tier];
        var nextAlbedo = Resources.Load<Texture2D>(AssetRoot + "Albedo_" + size);
        var nextNormal = Resources.Load<Texture2D>(AssetRoot + "Normal_" + size);
        var nextMask = Resources.Load<Texture2D>(AssetRoot + "Mask_" + size);
        if (!nextAlbedo || !nextNormal || !nextMask)
            throw new InvalidDataException("Missing M700 texture tier " + size);
        gunMaterial.SetTexture("_BaseMap", nextAlbedo);
        gunMaterial.SetTexture("_BumpMap", nextNormal);
        gunMaterial.SetTexture("_MetallicGlossMap", nextMask);
        gunMaterial.SetTexture("_OcclusionMap", nextMask);
        ReleaseIfDifferent(albedo, nextAlbedo);
        ReleaseIfDifferent(normal, nextNormal);
        ReleaseIfDifferent(mask, nextMask);
        albedo = nextAlbedo;
        normal = nextNormal;
        mask = nextMask;
        textureTier = tier;
    }

    static void ReleaseIfDifferent(Texture2D old, Texture2D next)
    {
        if (old && old != next) Resources.UnloadAsset(old);
    }

    public void AnimateReload(float progress)
    {
        if (!magazine) return;
        float outBlend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.27f, .46f, progress));
        float inBlend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.55f, .74f, progress));
        float displacement = outBlend - inBlend;
        magazine.localPosition = MagazineAnchor + new Vector3(.15f, -.33f, -.045f) * displacement;
        magazine.localRotation = Quaternion.Euler(0, 14f * displacement, -9f * displacement);
    }

    void OnDestroy()
    {
        foreach (var renderer in hiddenRenderers)
            if (renderer) renderer.enabled = true;
        foreach (var go in generatedRoots)
            if (go) Destroy(go);
        foreach (var mesh in meshes)
            if (mesh) Destroy(mesh);
        if (gunMaterial) Destroy(gunMaterial);
        if (mountMaterial) Destroy(mountMaterial);
        // Textures are owned by Resources; shared imports are not destroyed here.
    }
}
