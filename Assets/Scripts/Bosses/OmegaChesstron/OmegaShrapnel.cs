using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>시한폭탄과 기상 폭발 때 판을 훑는 충격파와 불붙은 파편이다.</summary>
internal sealed class OmegaShrapnel
{
    const float Duration = .96f;
    const int Sides = 96;
    struct Shard
    {
        public Transform body, spark;
        public Vector3 velocity, size;
        public float spin;
    }

    readonly Transform root;
    bool bombWaves;
    readonly Shard[] shards = new Shard[18];
    readonly Vector3[] radial = new Vector3[Sides];
    readonly Vector3[] strip = new Vector3[Sides * 3];
    readonly Mesh[] waves = new Mesh[3];
    readonly MeshRenderer[] fronts = new MeshRenderer[3];
    float age, landingTime, landingRadius, landingReach;

    public OmegaShrapnel(Transform parent)
    {
        root = Forge.Group(parent, "Bomb debris", Vector3.zero);
        var wood = ChessWood.Material("D99553");
        var brass = Forge.Mat("EBAD56", .64f, .54f, .24f);
        var iron = Forge.Mat("302129", .42f, .56f);
        var gold = Forge.Mat("FFBE47", 0, .3f, 4);
        var hot = Forge.Mat("FF9020", 0, .3f, 3);
        var dust = Forge.Mat("BA845C", 0, .12f, .18f);
        for (int i = 0; i < shards.Length; i++)
        {
            ref Shard s = ref shards[i];
            var mat = i % 3 == 0 ? brass : i % 3 == 1 ? wood : iron;
            s.body = Forge.Box(root, Vector3.zero, Vector3.one, mat);
            s.spark = i < 2 ? Forge.Ring(root, Vector3.zero, 1, 0, 1, i == 0 ? gold : hot, 5)
                : Object.Instantiate(shards[i % 2].spark, root);
        }

        // 고리 단면에 마루를 세워 멀리서 수평으로 볼 때도 파면이 드러나게 한다.
        var indices = new int[Sides * 12];
        int k = 0;
        for (int i = 0; i < Sides; i++)
        {
            float angle = i * (2 * PI / Sides);
            radial[i] = new Vector3(Cos(angle), 0, Sin(angle));
            for (int j = 0; j < 2; j++)
            {
                int a = 3 * i + j, b = 3 * ((i + 1) % Sides) + j;
                indices[k++] = a; indices[k++] = b; indices[k++] = a + 1;
                indices[k++] = a + 1; indices[k++] = b; indices[k++] = b + 1;
            }
        }
        for (int i = 0; i < waves.Length; i++)
        {
            var part = Forge.MeshPart(root, i == 2 ? "Dust" : "Shock front", strip, indices,
                i == 0 ? gold : i == 1 ? hot : dust);
            fronts[i] = part.GetComponent<MeshRenderer>();
            waves[i] = part.GetComponent<MeshFilter>().sharedMesh;
            waves[i].MarkDynamic();
            waves[i].bounds = new Bounds(Vector3.zero, new Vector3(76, 4, 76));
        }
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        Clear();
    }

    public void Burst(Vector3 center, bool counter, bool skipBombWaves = false)
    {
        landingTime = 0;
        bombWaves = !skipBombWaves;
        if (!bombWaves)
            foreach (var front in fronts) front.enabled = false;
        root.position = new Vector3(center.x, 0, center.z);
        root.gameObject.SetActive(true);
        age = 0;
        for (int i = 0; i < shards.Length; i++)
        {
            ref Shard s = ref shards[i];
            float angle = i * 2.39996f + Random.Range(-.14f, .14f);
            var outward = new Vector3(Sin(angle), 0, Cos(angle));
            s.body.SetPositionAndRotation(center + outward * .79f, Random.rotation);
            s.size = new Vector3(.29f, .14f, Random.Range(.38f, .82f)) * (counter ? 1.18f : 1);
            s.spin = Random.Range(480f, 950f) * (i % 2 == 0 ? 1 : -1);
            float lift = i % 3 == 0 ? Random.Range(19f, 24f) : Random.Range(5f, 17f);
            s.velocity = outward * Random.Range(19f, 30f) + Vector3.up * (lift * (counter ? 1.26f : 1));
        }
        Tick(0);
    }

    /// <summary>착지 판정이 도달하는 거리와 시각에 맞춰 낮은 불꽃과 먼지를 퍼뜨린다.</summary>
    public void Land(Vector3 center, float radius, float reach, float travel, float elapsed)
    {
        Burst(center, false, skipBombWaves: true);
        landingRadius = radius;
        landingReach = reach;
        landingTime = travel;
        Tick(elapsed);
    }

    /// <summary>기상 폭발의 불길이 실제 타격 지점과 같은 속도로 퍼지게 한다.</summary>
    public void WakeFront(float radius, float progress)
    {
        Wave(0, progress, .65f, radius);
        Wave(1, progress, 1.05f, radius - .7f);
        Wave(2, progress, .88f, radius - 1.2f);
    }

    /// <summary>판 가장자리에서 파면을 잘라 내고 먼지는 끊어진 낮은 띠로 뒤따르게 한다.</summary>
    void Wave(int index, float t, float height, float radius = 0)
    {
        bool visible = t > 0 && t < 1;
        if (fronts[index].enabled != visible) fronts[index].enabled = visible;
        if (!visible) return;

        bool dust = index == 2;
        if (bombWaves) radius = OmegaBomb.Radius * (1 - (1 - t) * (1 - t));
        float fade = Min(Clamp01(t * 9), Clamp01((1 - t) * 3));
        float width = fade * (dust ? 1.4f : .64f);
        Vector3 center = root.position;
        for (int i = 0; i < Sides; i++)
        {
            // 판정이 닿는 바깥쪽 선은 고정하고 그 뒤의 불꽃 높이만 흔든다.
            float grain = dust ? Sin(i * 2.75f) * .38f + Sin(i * .98f) * .44f + .32f
                : bombWaves ? 1 : .63f + .45f * Sin(i * 2.27f + index * 4) + .32f * Sin(i * .92f - t * 9);
            float edge = radius - (dust ? .36f * grain * fade : 0);
            var p = center + radial[i] * edge;
            p.x = Clamp(p.x, -25, 25);
            p.z = Clamp(p.z, -25, 25);
            var outer = p - center;
            strip[3 * i] = outer - radial[i] * Min(width, radius);
            strip[3 * i + 1] = outer - radial[i] * (.24f * width) + Vector3.up * (height * fade * grain);
            strip[3 * i + 2] = outer;
        }
        waves[index].vertices = strip;
        waves[index].RecalculateNormals();
    }

    public void Tick(float dt)
    {
        if (!root.gameObject.activeSelf) return;
        age += dt;
        if (age >= Max(Duration, landingTime))
        {
            Clear();
            return;
        }

        if (landingTime > 0)
        {
            float progress = age / landingTime;
            float radius = Lerp(landingRadius, landingReach, progress);
            Wave(0, progress, .51f, radius);
            Wave(1, progress, .62f, radius - .55f);
            Wave(2, progress, .9f, radius - 1.35f);
        }
        else if (bombWaves)
        {
            Wave(0, (age + .02f) / .38f, .62f);
            Wave(1, (age - .061f) / .43f, .39f);
            Wave(2, (age - .04f) / .74f, .72f);
        }
        float drag = Exp(-2.35f * dt);
        float heat = Clamp01((.75f - age) * 3);
        for (int i = 0; i < shards.Length; i++)
        {
            ref Shard s = ref shards[i];
            var p = s.body.position + s.velocity * dt;
            s.velocity.y -= 52 * dt;
            s.velocity.x *= drag;
            s.velocity.z *= drag;
            if (p.y < .1f)
            {
                p.y = .1f;
                s.velocity.y *= -.31f;
                s.spin *= .56f;
            }
            s.body.position = p;
            s.body.Rotate(s.spin * dt, 280 * dt, s.spin * dt * .48f);
            s.body.localScale = s.size * Clamp01((Duration - age) * 5);

            // 불씨의 뾰족한 꼬리를 속도 반대쪽으로 뽑고 식을수록 짧게 줄인다.
            if (s.spark.gameObject.activeSelf != (heat > 0)) s.spark.gameObject.SetActive(heat > 0);
            if (heat <= 0) continue;
            var tail = s.velocity * (Min(age, .152f) * heat);
            s.spark.SetPositionAndRotation(p - tail * .5f, Quaternion.FromToRotation(Vector3.up, s.velocity));
            s.spark.localScale = new Vector3(.135f * heat, tail.magnitude, .135f * heat);
        }
    }

    public void Clear() => root.gameObject.SetActive(false);
}
