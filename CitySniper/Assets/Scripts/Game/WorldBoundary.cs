using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>由真实地面碰撞范围生成闭合围挡，并在异常跌落时回到最近安全位置。</summary>
public sealed class WorldBoundary : MonoBehaviour
{
    const float Inset = 2f;
    const float WallHeight = 12f;
    const float WallThickness = 1f;
    Bounds groundBounds;
    Collider ground;
    FirstPersonController player;
    CharacterController controller;
    Vector3 safePosition;
    Quaternion safeRotation;
    bool ready;
    Material fenceMaterial;
    Transform fenceRoot;

    public static void Install(Camera view)
    {
        if (!view || FindAnyObjectByType<WorldBoundary>()) return;
        var groundObject = GameObject.Find("Ground_Grass");
        var actor = view.GetComponentInParent<FirstPersonController>();
        if (!groundObject || !actor || !groundObject.TryGetComponent<Collider>(out var floor)) return;
        var boundary = actor.gameObject.AddComponent<WorldBoundary>();
        boundary.Initialize(floor, actor, view);
    }

    void Initialize(Collider floor, FirstPersonController actor, Camera view)
    {
        ground = floor;
        groundBounds = floor.bounds;
        player = actor;
        controller = actor.GetComponent<CharacterController>();
        safePosition = actor.transform.position;
        safeRotation = view.transform.rotation;
        fenceRoot = new GameObject("Map boundary / perimeter").transform;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader)
        {
            fenceMaterial = new Material(shader) { name = "Boundary / concrete" };
            fenceMaterial.SetColor("_BaseColor", new Color(.29f, .33f, .34f));
            fenceMaterial.SetFloat("_Smoothness", .2f);
        }
        float minX = groundBounds.min.x + Inset, maxX = groundBounds.max.x - Inset;
        float minZ = groundBounds.min.z + Inset, maxZ = groundBounds.max.z - Inset;
        float y = groundBounds.max.y;
        BuildSide(new Vector3(minX, y, minZ), new Vector3(maxX, y, minZ));
        BuildSide(new Vector3(minX, y, maxZ), new Vector3(maxX, y, maxZ));
        BuildSide(new Vector3(minX, y, minZ), new Vector3(minX, y, maxZ));
        BuildSide(new Vector3(maxX, y, minZ), new Vector3(maxX, y, maxZ));
        ready = true;
    }

    void BuildSide(Vector3 start, Vector3 end)
    {
        Vector3 direction = end - start;
        float length = direction.magnitude;
        Quaternion rotation = Quaternion.LookRotation(direction.normalized);
        var wall = new GameObject("Boundary collision");
        wall.transform.SetParent(fenceRoot, false);
        wall.transform.SetPositionAndRotation((start + end) * .5f + Vector3.up * (WallHeight * .5f - 1f), rotation);
        var collider = wall.AddComponent<BoxCollider>();
        collider.size = new Vector3(WallThickness, WallHeight, length + WallThickness);
        AddVisual((start + end) * .5f + Vector3.up * .55f, rotation, new Vector3(.75f, 1.1f, length));
        AddVisual((start + end) * .5f + Vector3.up * 2.1f, rotation, new Vector3(.15f, .12f, length));
        int sections = Mathf.CeilToInt(length / 8f);
        for (int i = 0; i <= sections; i++)
            AddVisual(Vector3.Lerp(start, end, i / (float)sections) + Vector3.up * 1.55f,
                rotation, new Vector3(.22f, 1.1f, .22f));
    }

    void AddVisual(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = "Perimeter barrier";
        part.transform.SetParent(fenceRoot, false);
        part.transform.SetPositionAndRotation(position, rotation);
        part.transform.localScale = scale;
        var collider = part.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        var renderer = part.GetComponent<MeshRenderer>();
        if (fenceMaterial) renderer.sharedMaterial = fenceMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    bool Inside(Vector3 point, float margin)
    {
        return point.x > groundBounds.min.x + margin && point.x < groundBounds.max.x - margin &&
            point.z > groundBounds.min.z + margin && point.z < groundBounds.max.z - margin;
    }

    void LateUpdate()
    {
        if (!ready || !player || !controller || !ground) return;
        Vector3 position = player.transform.position;
        if (position.y < groundBounds.min.y - 8f || !Inside(position, 0f))
        {
            player.SetViewPose(safePosition, safeRotation);
            return;
        }
        if (!controller.isGrounded || !Inside(position, Inset + 2f)) return;
        // 仅在原始地面附近更新返回点，避免把悬空道具或屋顶记为地面安全点。
        float foot = controller.bounds.min.y;
        if (Mathf.Abs(foot - groundBounds.max.y) > .5f) return;
        safePosition = position;
        if (player.cameraPivot) safeRotation = player.cameraPivot.rotation;
    }

    void OnDestroy()
    {
        if (fenceRoot) Destroy(fenceRoot.gameObject);
        if (fenceMaterial) Destroy(fenceMaterial);
    }
}
