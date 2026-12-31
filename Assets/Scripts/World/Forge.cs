using System.Collections.Generic;
using UnityEngine;

/// <summary>경기장과 장비에 쓰는 입체 도형과 재질을 생성한다.</summary>
public static class Forge
{
    static readonly Dictionary<(string, float, float, float), Material> materials = new();
    static Mesh cube, sphere;
    static Material gilded;

    /// <summary>플레이어 빌드에서 일반 애니메이션 클립을 직접 샘플링할 수 있도록 모델 루트에 Animator를 준비한다.</summary>
    public static GameObject CreateAnimatedModel(string asset, Transform parent = null)
    {
        var model = Object.Instantiate(Resources.Load<GameObject>(asset), parent, false);
        if (!model.TryGetComponent<Animator>(out _)) model.AddComponent<Animator>();
        return model;
    }

    public static Material Mat(string hex, float metal = 0, float gloss = .42f, float glow = 0)
    {
        var key = (hex, metal, gloss, glow);
        if (materials.TryGetValue(key, out var existing) && existing) return existing;

        ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out Color color);
        if (!gilded) gilded = Resources.Load<Material>("Materials/Gilded");
        var mat = new Material(gilded) { name = hex };
        mat.DisableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", Color.black);
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Metallic", metal);
        mat.SetFloat("_Smoothness", gloss);
        if (glow > 0)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color.linear * glow);
        }
        materials[key] = mat;
        return mat;
    }

    public static Transform Group(Transform parent, string name, Vector3 localPos)
    {
        Transform child = new GameObject(name).transform;
        child.SetParent(parent, false);
        child.localPosition = localPos;
        return child;
    }

    static Transform Part(Transform parent, string name, Vector3 pos, Vector3 size, Mesh mesh, Material mat)
    {
        var part = Group(parent, name, pos);
        part.localScale = size;
        part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        part.gameObject.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return part;
    }

    public static Transform Box(Transform parent, Vector3 pos, Vector3 size, Material mat)
    {
        if (!cube) cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        return Part(parent, "Block", pos, size, cube, mat);
    }

    public static Transform Orb(Transform parent, Vector3 pos, Vector3 size, Material mat)
    {
        if (!sphere) sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        return Part(parent, "Orb", pos, size, sphere, mat);
    }

    public static Transform MeshPart(Transform parent, string name, Vector3[] vertices, int[] triangles, Material mat)
    {
        var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return Part(parent, name, Vector3.zero, Vector3.one, mesh, mat);
    }

    public static Transform Ring(Transform parent, Vector3 pos, float height, float bottomRadius, float topRadius,
        Material mat, int sides = 12)
    {
        var vertices = new Vector3[6 * sides + 2];
        var indices = new int[12 * sides];
        Vector3 up = Vector3.up * (height * .5f);
        vertices[^2] = -up;
        vertices[^1] = up;

        // 옆면과 덮개의 정점을 분리해 금속 모서리의 각을 살린다.
        Vector3 Radial(int i)
        {
            float angle = i * (2 * Mathf.PI / sides);
            return new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
        }
        for (int i = 0; i < sides; i++)
        {
            int v = i * 6, n = ((i + 1) % sides) * 6;
            vertices[v] = vertices[v + 4] = Radial(i) * bottomRadius - up;
            vertices[v + 1] = vertices[v + 5] = Radial(i) * topRadius + up;
            vertices[v + 2] = Radial(i + 1) * bottomRadius - up;
            vertices[v + 3] = Radial(i + 1) * topRadius + up;

            int j = i * 12;
            indices[j++] = v; indices[j++] = v + 1; indices[j++] = v + 2;
            indices[j++] = v + 2; indices[j++] = v + 1; indices[j++] = v + 3;
            indices[j++] = vertices.Length - 2; indices[j++] = v + 4; indices[j++] = n + 4;
            indices[j++] = vertices.Length - 1; indices[j++] = n + 5; indices[j] = v + 5;
        }
        var ring = MeshPart(parent, "Band", vertices, indices, mat);
        ring.localPosition = pos;
        return ring;
    }
}
