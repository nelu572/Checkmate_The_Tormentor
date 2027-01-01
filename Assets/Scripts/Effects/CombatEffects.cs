using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>보스의 공격 범위와 화살, 검격, 나무 파편을 표시한다.</summary>
public sealed class CombatEffects : MonoBehaviour
{
    struct Flight
    {
        public Transform body, trail, pawn;
        public Vector3 start, end;
        public float elapsed, duration;
    }

    struct Fragment
    {
        public Vector3 position, velocity, size;
        public Quaternion rotation;
        public float remaining, scale;
        public Finish finish;
        public bool chip;
    }

    struct FragmentVertex
    {
        public Vector3 position, normal;
    }

    enum Finish { Gold, White, Walnut, Maple } // 파편 메시의 서브메시와 재질 순서
    enum Shape { Circle, Lane, Ring, Wave, Glint, Pulse, Surge, LockedLane, Sight, Pincer, DangerCircle, RollPath, Trajectory }

    Flight shot; // 다음 화살을 메기 전에 직전 화살이 도착한다.
    readonly Fragment[] fragments = new Fragment[48];
    readonly List<MeshRenderer> zones = new(4);
    MeshRenderer marker;
    int next, zoneCount, visibleZones;
    Mesh debris;
    MeshRenderer debrisRenderer;
    Vector3[] cube, cubeNormals;
    FragmentVertex[] vertices;
    int[] cubeIndices;
    List<int>[] indices;
    bool fragmentsMoved, fragmentsChanged;
    MaterialPropertyBlock warning;

    public void Build()
    {
        var white = Forge.Mat("FFDF9E", 0, .25f, 3.7f);
        var walnut = Forge.Mat("83512F", .04f);
        BuildArrow(walnut, white);
        BuildFragments(new[] { Forge.Mat("FF9528", 0, .25f, 3), white, walnut, Forge.Mat("F5C88B", 0, .38f, .12f) });

        warning = new MaterialPropertyBlock();
        var material = new Material(Resources.Load<Shader>("Shaders/CombatWarning"));
        Vector3[] corners = { new(-1, 0, -1), new(-1, 0, 1), new(1, 0, 1), new(1, 0, -1) };
        var zone = Forge.MeshPart(transform, "Impact area", corners, new[] { 0, 1, 2, 0, 2, 3 }, material);
        zones.Add(zone.GetComponent<MeshRenderer>());
        zones[0].shadowCastingMode = ShadowCastingMode.Off;
        zones[0].enabled = false;
        ReserveWarnings(4);

        marker = Instantiate(zones[0], transform);
        marker.name = "Piece marker";
        // 셰이더에서 화면 크기에 맞춰 펼치는 원이 가장자리에서 일찍 잘리지 않게 한다.
        marker.localBounds = new Bounds(Vector3.zero, Vector3.one * 10);
    }

    internal void ReserveWarnings(int count)
    {
        while (zones.Count < count) zones.Add(Instantiate(zones[0], transform));
    }

    void BuildFragments(Material[] materials)
    {
        var block = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        cube = block.vertices;
        cubeNormals = block.normals;
        cubeIndices = block.triangles;
        vertices = new FragmentVertex[cube.Length * fragments.Length];
        indices = new List<int>[materials.Length];
        for (int i = 0; i < indices.Length; i++)
            indices[i] = new List<int>(cubeIndices.Length * fragments.Length);

        debris = new Mesh { name = "Fragments" };
        debris.MarkDynamic();
        debris.SetVertexBufferParams(vertices.Length,
            new VertexAttributeDescriptor(VertexAttribute.Position),
            new VertexAttributeDescriptor(VertexAttribute.Normal));
        debris.subMeshCount = materials.Length;
        var root = Forge.Group(transform, "Fragments", Vector3.zero).gameObject;
        root.AddComponent<MeshFilter>().sharedMesh = debris;
        debrisRenderer = root.AddComponent<MeshRenderer>();
        debrisRenderer.sharedMaterials = materials;
        debrisRenderer.shadowCastingMode = ShadowCastingMode.Off;
        debrisRenderer.enabled = false;
    }

    void OnDestroy() => Destroy(debris);

    void BuildArrow(Material walnut, Material white)
    {
        var arrow = Forge.Group(transform, "Arrow", Vector3.zero);
        var brass = Forge.Mat("E6AE51", .67f, .64f, .28f);
        var feather = Forge.Mat("FFEDBA", 0, .27f, .52f);
        // 화살촉 끝이 원점이며 시위에 올린 화살과 같은 길이로 만든다.
        Forge.Ring(arrow, Vector3.down * .055f, .11f, .034f, 0, Forge.Mat("DDE4EA", .7f, .66f), 4);
        Forge.Ring(arrow, Vector3.down * .495f, .77f, .007f, .007f, walnut, 8);
        Forge.Ring(arrow, Vector3.down * .13f, .04f, .012f, .012f, brass, 8);
        Forge.Ring(arrow, Vector3.down * .858f, .042f, .011f, .011f, brass, 8);
        for (int i = 0; i < 3; i++)
        {
            var angle = Quaternion.Euler(0, 120 * i, 0);
            var vane = Forge.Box(arrow, angle * new Vector3(.015f, -.79f, 0), new Vector3(.024f, .1f, .003f), feather);
            vane.localRotation = angle * Quaternion.Euler(0, 0, 8);
        }
        var trail = Forge.Ring(arrow, Vector3.zero, 1, 0, .022f, white, 6);
        foreach (var renderer in arrow.GetComponentsInChildren<MeshRenderer>())
            renderer.shadowCastingMode = ShadowCastingMode.Off;

        arrow.gameObject.SetActive(false);
        shot = new Flight { body = arrow, trail = trail };
    }

    public void Arrow(Vector3 start, Vector3 point, float seconds, Transform pawn)
    {
        shot.start = start;
        shot.pawn = pawn;
        shot.end = pawn ? pawn.InverseTransformPoint(point) : point;
        shot.elapsed = 0;
        shot.duration = seconds;
        shot.body.SetPositionAndRotation(start, Quaternion.FromToRotation(Vector3.up, point - start));
        shot.trail.localScale = Vector3.zero;
        shot.body.gameObject.SetActive(true);
    }

    // 발사 시 비어 있던 경로로 룩이 들어올 때 실제 화살 끝이 이동하는 구간이다.
    public (Vector3 start, Vector3 end) ArrowStep(float dt) =>
        (shot.body.position, Vector3.Lerp(shot.start, shot.end, (shot.elapsed + dt) / shot.duration));

    public void StopArrow()
    {
        shot.duration = 0;
        shot.body.gameObject.SetActive(false);
    }

    public void ClearWarnings()
    {
        zoneCount = 0;
        marker.enabled = false;
    }

    // 이번 프레임의 예고를 모두 받은 뒤 남는 표시만 꺼서 같은 자리를 매번 껐다 켜지 않는다.
    void HideUnusedWarnings()
    {
        while (visibleZones > zoneCount) zones[--visibleZones].enabled = false;
    }

    public void Glint(Vector3 point, float progress)
    {
        marker.transform.position = point;
        ApplyWarning(marker, Shape.Glint, progress, Vector2.one);
        marker.enabled = true;
    }

    public void Circle(Vector3 center, float radius, float progress, bool tracking = false) =>
        Show(Shape.Circle, center, Quaternion.identity, radius, progress, tracking: tracking);

    public void DangerCircle(Vector3 center, float radius, float progress) =>
        Show(Shape.DangerCircle, center, Quaternion.identity, radius, progress);

    public void Lane(Vector3 start, Vector3 end, float halfWidth, float progress, bool tracking = false) =>
        ShowLane(Shape.Lane, start, end, halfWidth, progress, tracking);

    public void RollPath(Vector3 start, Vector3 end, float halfWidth, float strength) =>
        ShowLane(Shape.RollPath, start, end, halfWidth, strength);

    public void CannonLane(Vector3 start, Vector3 end, float halfWidth, float progress, bool locked) =>
        ShowLane(locked ? Shape.LockedLane : Shape.Sight, start, end, halfWidth, progress);

    public void Pincer(Vector3 center, Quaternion rotation, float halfWidth, float halfDepth, float progress) =>
        Show(Shape.Pincer, center, rotation, halfWidth, progress, halfDepth);

    void ShowLane(Shape shape, Vector3 start, Vector3 end, float halfWidth, float progress, bool tracking = false)
    {
        Vector3 travel = end - start;
        travel.y = 0;
        var rotation = travel == Vector3.zero ? Quaternion.identity : Quaternion.LookRotation(travel);
        Show(shape, (start + end) * .5f, rotation, halfWidth, progress, travel.magnitude * .5f, tracking);
    }

    /// <summary>가슴 높이를 기준으로 한 탄도의 단면을 탄 한 발당 바닥 표시 하나로 그린다.</summary>
    public void Trajectory(Vector3 start, Vector3 end, float radius, float curve, float step, bool locked)
    {
        // 직선 탄도는 양 끝을 이은 선분 하나로 같은 경계를 그릴 수 있다.
        warning.SetVector("_Path", new Vector4(start.y, end.y, curve, curve == 0 ? 1 : step));
        ShowLane(Shape.Trajectory, start, end, radius, .58f, !locked);
    }

    public void Ring(Vector3 center, float radius, float halfWidth, float progress) =>
        Show(Shape.Ring, center, Quaternion.identity, radius, progress, halfWidth);

    public void Wave(Vector3 center, float radius, float progress) =>
        Show(Shape.Wave, center, Quaternion.identity, radius, progress);

    public void Surge(Vector3 center, float radius, float progress) =>
        Show(Shape.Surge, center, Quaternion.identity, radius, progress);

    public void WakePulse(Vector3 center, float radius, float strength, float front) =>
        Show(Shape.Pulse, center, Quaternion.identity, radius, strength, front);

    // 판정 경계 바깥에 빛 번짐을 그릴 공간을 남긴다.
    void Show(Shape shape, Vector3 center, Quaternion rotation, float radius, float progress, float extra = 0, bool tracking = false)
    {
        // 여러 포탄의 착탄 예고가 겹치면 부족한 만큼만 늘리고 다음 공격에 재사용한다.
        ReserveWarnings(zoneCount + 1);
        var zone = zones[zoneCount++];
        float x = radius + .65f + (shape == Shape.Ring ? extra : 0);
        float z = shape switch
        {
            Shape.Pincer => extra + .65f,
            Shape.Lane or Shape.LockedLane or Shape.Sight or Shape.RollPath or Shape.Trajectory => x + extra,
            _ => x
        };
        center.y = .032f;
        zone.transform.SetPositionAndRotation(center, rotation);
        zone.transform.localScale = new Vector3(x, 1, z);
        ApplyWarning(zone, shape, progress, new Vector3(x, z, tracking ? 1 : 0), radius, extra);
        if (zoneCount > visibleZones)
        {
            zone.enabled = true;
            visibleZones = zoneCount;
        }
    }

    void ApplyWarning(MeshRenderer zone, Shape shape, float progress, Vector3 extents, float radius = 0, float extra = 0)
    {
        warning.SetVector("_Attack", new Vector4(radius, Mathf.Clamp01(progress), (float)shape, extra));
        warning.SetVector("_Extents", extents);
        zone.SetPropertyBlock(warning);
    }

    // 광역 피격 때는 먼저 맞은 포의 불꽃과 나무 파편이 덮이지 않도록 나눠 쓴다.
    public void Sparks(Vector3 point, bool heavy, int targets = 1) =>
        Burst(point, heavy, false, Mathf.Min(heavy ? 32 : 15, fragments.Length / targets));

    public void Clash(Vector3 point, float scale = 1, int count = 36) => Burst(point, false, true, count, scale);

    /// <summary>일어서며 상체에서 튀어나온 불씨가 파동의 뒤를 따른다.</summary>
    public void WakeBurst(Vector3 origin)
    {
        for (int i = 0; i < 32; i++)
        {
            var direction = Random.onUnitSphere;
            var size = new Vector3(.034f, .034f, Random.Range(.09f, .29f));
            Emit(origin + direction * 2, direction * Random.Range(10f, 23f), size, i % 4 == 0 ? Finish.White : Finish.Gold, false);
        }
    }

    public void BreakPawn(Vector3 point, float scale = 1, int targets = 1)
    {
        int count = fragments.Length / targets;
        for (int i = 0; i < count; i++)
        {
            bool wood = i % 4 != 0;
            var direction = Random.onUnitSphere;
            var position = point + direction * (Random.Range(.13f, .65f) * scale);
            var velocity = direction * Random.Range(3f, 8f) + Vector3.up * 4;
            var size = wood
                ? new Vector3(i % 3 == 0 ? .22f : .08f, .075f, Random.Range(.26f, .74f))
                : new Vector3(.045f, .04f, Random.Range(.39f, .82f));
            var finish = wood ? (i % 5 == 0 ? Finish.Walnut : Finish.Maple) : (i % 8 == 0 ? Finish.White : Finish.Gold);
            Emit(position, velocity * scale, size * scale, finish, wood);
        }
    }

    void Emit(Vector3 position, Vector3 velocity, Vector3 size, Finish finish, bool chip)
    {
        ref Fragment f = ref fragments[next];
        next = (next + 1) % fragments.Length;
        f.chip = chip;
        f.remaining = chip ? .64f : Random.Range(.13f, .31f);
        f.finish = finish;
        f.position = position;
        f.rotation = Quaternion.LookRotation(velocity);
        f.velocity = velocity;
        f.size = size;
        f.scale = 1;
        fragmentsChanged = true;
    }

    void Burst(Vector3 point, bool heavy, bool clash, int count, float scale = 1)
    {
        for (int i = 0; i < count; i++)
        {
            bool chip = i % (clash ? 5 : heavy ? 2 : 3) == 0;
            Vector3 position, velocity;
            if (clash)
            {
                // 검이 부딪힌 한 점에서 짧고 가는 불꽃을 사방으로 뿌린다.
                var direction = Random.onUnitSphere;
                position = point + direction * (.12f * scale);
                velocity = (direction * Random.Range(4f, 10f) + Vector3.up * 2) * scale;
            }
            else
            {
                float angle = Random.value * Mathf.PI * 2;
                var outward = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
                position = point + outward * (heavy ? Random.Range(.3f, 1.3f) : .05f) + Vector3.up * .11f;
                velocity = outward * Random.Range(1.9f, heavy ? 9f : 6f)
                    + Vector3.up * (heavy ? Random.Range(2.5f, 8.5f) : Random.Range(-1.8f, 5.4f));
            }
            var size = chip ? new Vector3(.48f, .25f, 1.7f) * Random.Range(.08f, heavy ? .25f : .135f)
                : clash ? new Vector3(.021f, .024f, Random.Range(.25f, .64f))
                : new Vector3(.027f, .03f, Random.Range(.15f, .42f));
            Emit(position, velocity, size * scale, chip ? Finish.Walnut : (i % 3 == 1 ? Finish.White : Finish.Gold), chip);
        }
    }

    public void Tick(float dt)
    {
        if (shot.elapsed < shot.duration)
        {
            shot.elapsed += dt;
            if (shot.elapsed >= shot.duration)
                shot.body.gameObject.SetActive(false);
            else
            {
                Vector3 end = shot.pawn ? shot.pawn.TransformPoint(shot.end) : shot.end;
                shot.body.position = Vector3.Lerp(shot.start, end, shot.elapsed / shot.duration);
                shot.body.rotation = Quaternion.FromToRotation(Vector3.up, end - shot.start);

                // 발사 직후에는 짧게 유지하고 멀어질수록 가늘어 보이는 잔상을 보강한다.
                float distance = Vector3.Distance(shot.start, shot.body.position);
                float far = Mathf.InverseLerp(3f, 28f, distance);
                float length = Mathf.Min(Mathf.Lerp(1.45f, 2.3f, far), distance * .55f);
                float width = Mathf.Lerp(1f, 3.4f, far);
                shot.trail.localPosition = Vector3.down * (.88f + length * .5f);
                shot.trail.localScale = new Vector3(width, length, width);
            }
        }

        for (int i = 0; i < fragments.Length; i++)
        {
            ref Fragment f = ref fragments[i];
            if (f.remaining <= 0) continue;
            f.remaining -= dt;
            if (f.remaining <= 0 || f.position.y < 0)
            {
                f.remaining = 0;
                fragmentsChanged = true;
                continue;
            }

            f.velocity.y -= 25 * dt;
            f.position += f.velocity * dt;
            f.rotation = f.chip ? f.rotation * Quaternion.Euler(420 * dt, 200 * dt, 0) : Quaternion.LookRotation(f.velocity);
            f.scale = Mathf.Clamp01(f.remaining * 6);
            fragmentsMoved = true;
        }
    }

    /// <summary>이번 프레임에 쓴 예고만 남기고, 전투 중 발생한 파편을 한 메시로 모아 그린다.</summary>
    void LateUpdate()
    {
        HideUnusedWarnings();
        if (!fragmentsMoved && !fragmentsChanged) return;
        if (fragmentsChanged)
            foreach (var group in indices) group.Clear();

        int count = 0;
        Bounds bounds = default;
        float longest = 0;
        for (int i = 0; i < fragments.Length; i++)
        {
            ref var f = ref fragments[i];
            if (f.remaining <= 0) continue;
            int first = count++ * cube.Length;
            var rotation = Matrix4x4.Rotate(f.rotation);
            var size = f.size * f.scale;
            if (first == 0) bounds.center = f.position;
            else bounds.Encapsulate(f.position);
            longest = Mathf.Max(longest, size.sqrMagnitude);
            for (int j = 0; j < cube.Length; j++)
            {
                vertices[first + j].position = f.position + rotation.MultiplyVector(Vector3.Scale(cube[j], size));
                vertices[first + j].normal = rotation.MultiplyVector(cubeNormals[j]);
            }
            if (!fragmentsChanged) continue;
            var group = indices[(int)f.finish];
            foreach (int index in cubeIndices) group.Add(first + index);
        }

        debrisRenderer.enabled = count > 0;
        if (count > 0)
        {
            debris.SetVertexBufferData(vertices, 0, 0, count * cube.Length);
            if (fragmentsChanged)
                for (int i = 0; i < indices.Length; i++)
                    debris.SetTriangles(indices[i], i, false);

            // 회전한 파편도 들어가도록 가장 긴 대각선만큼 중심들의 경계를 넓힌다.
            bounds.Expand(Mathf.Sqrt(longest));
            debris.bounds = bounds;
        }
        fragmentsChanged = fragmentsMoved = false;
    }

    public void ResetEffects()
    {
        ClearWarnings();
        HideUnusedWarnings();
        StopArrow();
        System.Array.Clear(fragments, 0, fragments.Length);
        debrisRenderer.enabled = false;
        fragmentsChanged = fragmentsMoved = false;
    }
}
