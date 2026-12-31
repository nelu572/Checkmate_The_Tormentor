using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>시한폭탄과 주포의 섬광, 치솟는 불덩이와 그을음을 한 메시로 그린다.</summary>
internal sealed class OmegaBlast
{
    const float Duration = 1.08f;
    readonly MeshRenderer renderer;
    readonly Material material;
    float age;

    public OmegaBlast(Transform parent)
    {
        material = new Material(Resources.Load<Shader>("Shaders/OmegaBlast"));
        var sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        var directions = sphere.vertices;
        var indices = sphere.triangles;
        for (int i = 0; i < directions.Length; i++) directions[i].Normalize();

        var points = new List<Vector3>();
        var triangles = new List<int>();
        var lobes = new List<Vector4>();
        var shapes = new List<Vector4>();
        // 각 덩어리의 중심과 반경, 높이, 지연 시간, 열기, 요철 위상을 정점에 담는다.
        void Add(Vector3 center, float radius, float height, float delay, float heat)
        {
            int start = points.Count;
            float seed = start / directions.Length * 2.39996f;
            var lobe = new Vector4(center.x, center.y, center.z, radius);
            var shape = new Vector4(height, delay, heat, seed);
            points.AddRange(directions);
            foreach (int index in indices) triangles.Add(start + index);
            for (int j = 0; j < directions.Length; j++)
            {
                lobes.Add(lobe);
                shapes.Add(shape);
            }
        }

        Add(Vector3.up * .94f, 3.32f, 2.78f, 0, 1.24f);
        Add(Vector3.up * 3.8f, 2.36f, 3.82f, .032f, 1.06f);
        // 낮게 퍼지는 불길과 그 위로 말려 올라가는 두 겹의 연기다.
        for (int i = 0; i < 19; i++)
        {
            float angle = i * 2.39996f;
            var radial = new Vector3(Cos(angle), 0, Sin(angle));
            float v = .5f + .5f * Sin(i * 4.73f);
            if (i < 8)
                Add(radial * 2.87f + Vector3.up * (.18f + v), 1.55f + .24f * v, 1.95f, .024f * v, .91f);
            else if (i < 14)
                Add(radial * 2.19f + Vector3.up * (2.12f + v), 1.86f, 1.92f + .75f * v, .028f + v * .03f, .79f);
            else
                Add(radial * 1.56f + Vector3.up * (4.05f + 1.43f * v), 1.83f, 2.31f, .058f + v * .033f, .68f);
        }
        // 섬광은 같은 구를 길게 뽑아 뾰족한 방향으로 터뜨린다.
        for (int i = 0; i < 12; i++)
        {
            float angle = i * PI / 6;
            var ray = new Vector3(Cos(angle), 0, Sin(angle)) * (5.22f + .76f * Sin(i * 2.4f));
            ray.y = i % 3 == 0 ? 6.5f : .45f + i % 4;
            Add(ray, .64f, 0, 0, 1);
        }

        var root = Forge.MeshPart(parent, "Bomb blast", points.ToArray(), triangles.ToArray(), material);
        var mesh = root.GetComponent<MeshFilter>().sharedMesh;
        mesh.SetUVs(0, lobes);
        mesh.SetUVs(1, shapes);
        renderer = root.GetComponent<MeshRenderer>();
        renderer.localBounds = new Bounds(Vector3.up * 5, new Vector3(18, 18, 18));
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        Clear();
    }

    public void Burst(Vector3 center, bool counter)
    {
        renderer.transform.SetPositionAndRotation(center, Quaternion.identity);
        renderer.transform.localScale = Vector3.one;
        renderer.enabled = true;
        material.SetFloat("_Counter", counter ? 1 : 0);
        age = 0;
        material.SetFloat("_Age", age);
    }

    public void BurstLine(Vector3 center, Vector3 wing, float radius)
    {
        Burst(center, false);
        // 폭발이 포격 선을 따라 낮게 퍼져 반대쪽 주포를 가리지 않게 한다.
        renderer.transform.right = wing.normalized;
        renderer.transform.localScale = new Vector3((wing.magnitude + radius) / 4.6f, .37f, radius / 5);
    }

    public void Tick(float dt)
    {
        if (!renderer.enabled) return;
        age += dt;
        if (age >= Duration) Clear();
        else material.SetFloat("_Age", age);
    }

    public void Clear() => renderer.enabled = false;
}
