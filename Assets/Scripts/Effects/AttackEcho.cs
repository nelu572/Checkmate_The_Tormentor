using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static TormentorRig.Motion;
using Motion = TormentorRig.Motion;

/// <summary>거신병의 근접 공격에는 기물만, 돌진과 도약에는 전신의 잔상을 남긴다.</summary>
public sealed class AttackEcho : System.IDisposable
{
    const float Exposure = .24f, MeleeExposure = .09f;
    static readonly int PoseId = Shader.PropertyToID("_Pose");
    static readonly int TintId = Shader.PropertyToID("_Tint");
    readonly TormentorRig rig;
    readonly Transform root;
    readonly Transform[] bones;
    readonly Matrix4x4[] bind;
    readonly Matrix4x4[] pose = new Matrix4x4[24];
    readonly Mesh silhouette;
    readonly Dictionary<Transform, Mesh> closeups = new();
    readonly Material ink;
    readonly MeshRenderer[] prints = new MeshRenderer[3];
    readonly MeshFilter[] filters = new MeshFilter[3];
    readonly MaterialPropertyBlock[] props = new MaterialPropertyBlock[3];
    readonly float[] life = new float[3];
    readonly bool[] melee = new bool[3];
    readonly AttackStrokes strokes;
    Motion action;
    float frame, previous, shutter;
    int nextPrint;

    public AttackEcho(TormentorRig rig)
    {
        this.rig = rig;
        var skin = rig.GetComponentInChildren<SkinnedMeshRenderer>();
        bones = skin.bones;
        bind = skin.sharedMesh.bindposes;
        root = Forge.Group(rig.transform, "Attack echo", Vector3.zero);
        ink = new Material(Resources.Load<Shader>("Shaders/AttackEcho"));
        silhouette = Silhouette(skin.sharedMesh);
        for (int i = 0; i < prints.Length; i++)
        {
            prints[i] = Layer(root, silhouette, ink);
            filters[i] = prints[i].GetComponent<MeshFilter>();
            props[i] = new MaterialPropertyBlock();
        }
        strokes = new AttackStrokes(root);
    }

    internal static MeshRenderer Layer(Transform root, Mesh mesh, Material material)
    {
        var obj = Forge.Group(root, mesh.name, Vector3.zero).gameObject;
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var layer = obj.AddComponent<MeshRenderer>();
        layer.sharedMaterial = material;
        layer.shadowCastingMode = ShadowCastingMode.Off;
        layer.receiveShadows = false;
        layer.localBounds = new Bounds(Vector3.up * 9, new Vector3(52, 38, 52));
        layer.enabled = false;
        return layer;
    }

    /// <summary>전신과 근접 공격에 쓰는 기물의 메시를 분리해 잔상마다 필요한 정점만 그린다.</summary>
    Mesh Silhouette(Mesh source)
    {
        var weights = source.boneWeights;
        var points = source.vertices;
        var normals = source.normals;
        var triangles = source.triangles;
        var uv = new Vector2[weights.Length];
        for (int i = 0; i < weights.Length; i++) uv[i].x = weights[i].boneIndex0;
        var mesh = new Mesh
        {
            name = "Ink silhouette", indexFormat = source.indexFormat, vertices = points,
            normals = normals, uv = uv, triangles = triangles
        };
        mesh.UploadMeshData(true);

        // 각 삼각형은 한 본에만 묶여 있다. 팔은 상박과 하박, 폰은 발 본의 렌더링용 자식만 남긴다.
        var remap = new int[weights.Length];
        var member = new bool[bones.Length];
        var positions = new List<Vector3>();
        var directions = new List<Vector3>();
        var joints = new List<Vector2>();
        var indices = new List<int>();
        foreach (var part in new[] { rig.RightHand, rig.LeftHand, rig.Feet[0] })
        {
            for (int i = 0; i < bones.Length; i++)
                member[i] = part == rig.Feet[0] ? bones[i].parent == part : bones[i] == part || bones[i] == part.parent;

            positions.Clear();
            directions.Clear();
            joints.Clear();
            for (int i = 0; i < weights.Length; i++)
            {
                if (!member[weights[i].boneIndex0]) continue;
                remap[i] = positions.Count;
                positions.Add(points[i]);
                directions.Add(normals[i]);
                joints.Add(uv[i]);
            }
            indices.Clear();
            foreach (int index in triangles)
                if (member[weights[index].boneIndex0]) indices.Add(remap[index]);

            var piece = new Mesh { name = part.name };
            piece.SetVertices(positions);
            piece.SetNormals(directions);
            piece.SetUVs(0, joints);
            piece.SetTriangles(indices, 0);
            piece.UploadMeshData(true);
            closeups.Add(part, piece);
        }
        return mesh;
    }

    public void Tick(float dt, Tormentor boss)
    {
        previous = action == boss.Action ? frame : 0;
        action = boss.Action;
        frame = boss.MotionFrame;
        float rage = boss.Enraged ? 1 : 0;
        shutter -= dt;
        for (int i = 0; i < prints.Length; i++)
        {
            if (life[i] <= 0) continue;
            life[i] -= dt / (melee[i] ? MeleeExposure : Exposure);
            if (life[i] <= 0) prints[i].enabled = false;
            else Fade(i, rage);
        }
        bool charging = action == Dash && frame >= 48 && frame < 76;
        bool fast = charging || action == Jump && (frame >= 49 && frame < 80 || frame >= 105 && frame < 131);
        if (shutter <= 0)
        {
            Transform part = MeleePart(boss);
            if (fast || part != null) Capture(part, rage);
        }

        strokes.Advance(dt);
        switch (action)
        {
            case Jump:
                for (int i = 0; i < rig.Feet.Length; i++)
                    if (boss.Integrity(i) > 0) Trace(rig.Feet[i], 3.06f, 134, i);
                break;
            case Dash when charging:
                for (int i = 0; i < 2; i++)
                    if (boss.Integrity(i) > 0) strokes.Sample(rig.Feet[i].TransformPoint(Vector3.up * 2.82f), i);
                break;
            case KingDrop: Trace(rig.Head, .34f, 106); break;
        }

        strokes.Draw(rage);
    }

    Transform MeleePart(Tormentor boss)
    {
        // 내려찍기는 접지 직전까지, 휘두르기는 타점을 지나 반대편까지 남긴다.
        bool Moving(int at, int follow = 0) => frame >= at - 8 && frame < at + follow;
        return action switch
        {
            Slam when Moving(76) => rig.RightHand,
            DashBrake when Moving(96) => rig.RightHand,
            Combo when Moving(54) => rig.RightHand,
            Sweep when Moving(66, 8) => rig.RightHand,
            Combo when Moving(108, 8) => rig.LeftHand,
            ArmClub when Moving(132, 8) => rig.LeftHand,
            PawnOrbit when Moving(70, 8) && boss.Integrity(0) > 0 => rig.Feet[0],
            _ => null
        };
    }

    void Capture(Transform part, float rage)
    {
        bool close = part != null;
        filters[nextPrint].sharedMesh = close ? closeups[part] : silhouette;
        for (int i = 0; i < bones.Length; i++)
            pose[i] = bones[i].localToWorldMatrix * bind[i];

        props[nextPrint].SetMatrixArray(PoseId, pose);
        melee[nextPrint] = close;
        life[nextPrint] = 1;
        Fade(nextPrint, rage);
        prints[nextPrint].enabled = true;
        nextPrint = (nextPrint + 1) % prints.Length;
        // 돌진과 도약의 전신 잔상은 한 번에 1~3장 남기되 근접 공격의 잔상 간격은 유지한다.
        shutter = close ? MeleeExposure * .5f : Exposure / (GameSettings.Quality + 1);
    }

    void Fade(int i, float rage)
    {
        props[i].SetVector(TintId, new Vector4(life[i], rage, melee[i] ? 1 : 0, 0));
        prints[i].SetPropertyBlock(props[i]);
    }

    void Trace(Transform part, float along, int at, int lane = 0)
    {
        if (frame < at - 16 || previous >= at) return;
        var p = part.TransformPoint(Vector3.up * along);
        strokes.Sample(p, lane);
        if (frame >= at) strokes.Burst(p);
    }

    public void Clear()
    {
        foreach (var print in prints) print.enabled = false;
        strokes.Clear();
        System.Array.Clear(life, 0, life.Length);
        frame = shutter = 0;
        nextPrint = 0;
    }

    public void Dispose()
    {
        if (root) Object.Destroy(root.gameObject);
        Object.Destroy(silhouette);
        foreach (var piece in closeups.Values) Object.Destroy(piece);
        Object.Destroy(ink);
        strokes.Dispose();
    }
}

/// <summary>보스의 움직이는 기물과 착지점에 먹선 궤적과 타격 섬광을 남긴다.</summary>
internal sealed class AttackStrokes : System.IDisposable
{
    const int Lanes = 4, Samples = 12, Bursts = 4;
    const int TrailCount = Lanes * Samples;
    static readonly int PointsId = Shader.PropertyToID("_Points");
    static readonly int RageId = Shader.PropertyToID("_Rage");
    readonly Mesh streaks;
    readonly Material light;
    readonly MeshRenderer strokes;
    readonly Vector4[] points = new Vector4[TrailCount + Bursts]; // 월드 위치와 남은 수명
    float sampleTime;
    int nextBurst;

    public AttackStrokes(Transform root)
    {
        // 앞쪽 사각형은 연속한 두 궤적 표본을 연결하고 마지막 네 개는 타격 섬광을 그린다.
        const int count = Lanes * (Samples - 1) + Bursts;
        var vertices = new Vector3[count * 4];
        var indices = new int[count * 6];
        for (int i = 0; i < count; i++)
        {
            int v = i * 4, t = i * 6;
            vertices[v] = new(-1, 0, i);
            vertices[v + 1] = new(-1, 1, i);
            vertices[v + 2] = new(1, 1, i);
            vertices[v + 3] = new(1, 0, i);
            indices[t] = indices[t + 3] = v;
            indices[t + 1] = v + 1;
            indices[t + 2] = indices[t + 4] = v + 2;
            indices[t + 5] = v + 3;
        }
        streaks = new Mesh { name = "Impact strokes", vertices = vertices, triangles = indices };
        light = new Material(Resources.Load<Shader>("Shaders/AttackEchoStroke"));
        strokes = AttackEcho.Layer(root, streaks, light);
    }

    public void Advance(float dt)
    {
        // 높은 주사율에서도 궤적 길이가 짧아지지 않게 표본 저장 간격만 제한한다.
        sampleTime += dt;
        for (int i = 0; i < points.Length; i++)
            points[i].w = Mathf.Max(0, points[i].w - dt / (i < TrailCount ? .145f : .19f));
        const float interval = 1f / 60;
        if (sampleTime >= interval)
        {
            for (int i = 0; i < TrailCount; i += Samples)
                System.Array.Copy(points, i, points, i + 1, Samples - 1);
            sampleTime %= interval;
        }
    }

    public void Sample(Vector3 p, int lane) => points[lane * Samples] = new Vector4(p.x, p.y, p.z, 1);

    public void Burst(Vector3 p)
    {
        points[TrailCount + nextBurst] = new Vector4(p.x, .14f, p.z, 1);
        nextBurst = (nextBurst + 1) % Bursts;
    }

    public void Draw(float rage)
    {
        bool active = false;
        for (int i = 0; i < points.Length; i++) active |= points[i].w > 0;
        if (active)
        {
            light.SetVectorArray(PointsId, points);
            light.SetFloat(RageId, rage);
        }
        if (strokes.enabled != active) strokes.enabled = active;
    }

    public void Clear()
    {
        strokes.enabled = false;
        System.Array.Clear(points, 0, points.Length);
        sampleTime = 0;
        nextBurst = 0;
    }

    public void Dispose()
    {
        Object.Destroy(streaks);
        Object.Destroy(light);
    }
}
