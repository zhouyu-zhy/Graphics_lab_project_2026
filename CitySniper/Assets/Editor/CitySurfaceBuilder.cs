using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>给生成的城市绑定实测尺度的 URP 材质，保留原纯色材质作为对照。</summary>
internal static class CitySurfaceBuilder
{
    public static void Apply(GraphicsQualityManager quality, Material asphalt, Material grass,
        Material concrete, Material metal)
    {
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        var groups = new List<GraphicsQualityManager.SurfaceGroup>();
        AddSurface(asphalt, "Asphalt", 3f);
        AddSurface(grass, "Grass", 2.51f);
        AddSurface(concrete, "Concrete", 3f);
        AddSurface(metal, "Metal", 2f);
        quality.citySurfaces = groups.ToArray();

        void AddSurface(Material original, string surface, float metersPerTile)
        {
            var targets = renderers.Where(r => r.sharedMaterial == original).ToArray();
            if (targets.Length == 0) return;

            string prefix = $"Assets/Textures/City/T_{surface}_";
            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Albedo.jpg");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Normal.jpg");
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Mask.png");
            if (!albedo || !normal || !mask)
            {
                Debug.LogWarning($"[CitySniper] {surface} 贴图不完整，沿用纯色材质。请检查 {prefix}*");
                return;
            }

            var lit = new Material(original) { name = original.name + "_PBR" };
            lit.SetColor("_BaseColor", Color.white);
            lit.SetTexture("_BaseMap", albedo);
            lit.SetTexture("_BumpMap", normal);
            lit.SetTexture("_MetallicGlossMap", mask);
            lit.SetTexture("_OcclusionMap", mask);
            lit.SetFloat("_SmoothnessTextureChannel", 0f);
            lit.SetFloat("_Smoothness", 1f);
            lit.EnableKeyword("_NORMALMAP");
            lit.EnableKeyword("_METALLICSPECGLOSSMAP");
            lit.EnableKeyword("_OCCLUSIONMAP");
            AssetDatabase.CreateAsset(lit, $"Assets/Materials/{lit.name}.mat");

            int meshIndex = 0;
            foreach (var target in targets)
            {
                target.sharedMaterial = lit;
                var filter = target.GetComponent<MeshFilter>();
                var mesh = ProjectUVs(filter, metersPerTile);
                mesh.name += "_" + meshIndex++;
                // 让重开场景和打包后的网格也能保留 UV。原始图元和碰撞体不受影响。
                AssetDatabase.AddObjectToAsset(mesh, lit);
                filter.sharedMesh = mesh;
            }
            groups.Add(new GraphicsQualityManager.SurfaceGroup
            {
                targets = targets,
                plain = original,
                textured = lit
            });
        }
    }

    // 当前场景使用坐标轴对齐的平面和方块。各面按世界坐标展开，
    // 路口共用 XZ 原点，墙面竖直方向按真实楼高重复。
    static Mesh ProjectUVs(MeshFilter filter, float metersPerTile)
    {
        var mesh = Object.Instantiate(filter.sharedMesh);
        mesh.name = filter.name + "_Tiled";
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var uv = new Vector2[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            var p = filter.transform.TransformPoint(vertices[i]);
            var n = filter.transform.TransformDirection(normals[i]);
            if (Mathf.Abs(n.y) > 0.5f)
                uv[i] = new Vector2(p.x, p.z);
            else if (Mathf.Abs(n.x) > 0.5f)
                uv[i] = new Vector2(-Mathf.Sign(n.x) * p.z, p.y);
            else
                uv[i] = new Vector2(Mathf.Sign(n.z) * p.x, p.y);
            uv[i] /= metersPerTile;
        }
        mesh.uv = uv;
        mesh.RecalculateTangents();
        return mesh;
    }
}
