using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>지상 드릴 기체와 나이트를 얹은 공중 룩의 기물, 무기와 추진기를 움직이는 리그이다.</summary>
internal sealed class OmegaPair
{
    public readonly Transform DrillRoot, Rook, Head, Coronet, Chest;
    readonly Transform Belt;
    public Vector3 BeltPoint => Belt.TransformPoint(beltCenter);
    public Vector3 CoronetPoint => Coronet.TransformPoint(coronetTop);
    public Vector3 ChestPoint => Chest.TransformPoint(chestCenter);
    readonly Vector3 beltCenter, coronetTop, chestCenter;
    readonly Quaternion headRest;
    public readonly Transform[] Guns = new Transform[4], Tips = new Transform[4];
    public readonly Transform[] Feet = new Transform[2], Drills = new Transform[2], Points = new Transform[2];
    public Vector3 Crown => Head.TransformPoint(headCenter);
    public const float LandingTime = 1.25f;
    public Vector3 CrashPoint { get; private set; }
    const float PivotHeight = 7.4f;
    public Vector3 FlightPoint => Rook.TransformPoint(0, PivotHeight, 0) - Vector3.up * PivotHeight;

    readonly GameObject model;
    readonly Transform[] jets = new Transform[2], flames = new Transform[2], arms = new Transform[2];
    readonly MeshRenderer[] armor = new MeshRenderer[4]; // 추진기 두 개와 양손 드릴 순서
    readonly GameObject[] sockets = new GameObject[2];
    readonly Transform[,] sparks = new Transform[2, 3];
    readonly Quaternion[] nozzleRest = new Quaternion[2];
    readonly Vector3[] nozzleMounts = new Vector3[2];
    readonly float[] flameLengths = new float[2];
    readonly Vector3[] nozzles = new Vector3[2];
    readonly Vector3[][] rocketVertices = new Vector3[2][];
    readonly bool[] disabled = new bool[2];
    readonly Transform[] thighs = new Transform[2];
    readonly Dictionary<Transform, Transform> mounts = new();
    SkinnedMeshRenderer assembly;
    readonly Transform[] shoulders = new Transform[2], topSupports = new Transform[2], lowSupports = new Transform[2];
    readonly Transform keep;
    readonly Transform[] torso;
    readonly Transform[] embers = new Transform[4];
    readonly Transform[] parts;
    readonly Pose[] rest, falls;
    readonly (Pose pose, Vector3 scale)[] kneelStart;
    readonly Vector3[] restScale;
    readonly MeshRenderer[] drillSkins;
    readonly MeshRenderer[] wood;
    readonly Vector3 headCenter;
    Pose dropFrom, impact;
    Quaternion upright;
    Vector3 contact;
    float lowSide, slump, restart;
    readonly MaterialPropertyBlock wear = new();
    Vector4 loss, flashes;
    bool falling;
    float drillFlash;
    struct Fragment
    {
        public Transform piece;
        public Vector3 center, offset, scale, drift;
        public Quaternion start, end;
        public float launch, duration, radius;
    }

    readonly List<Fragment> fragments = new();
    Transform debris;
    float debrisTime;

    public OmegaPair(Transform parent)
    {
        model = Object.Instantiate(Resources.Load<GameObject>("Models/OmegaPair"), parent, false);
        var joints = new Dictionary<string, Transform>();
        foreach (var t in model.GetComponentsInChildren<Transform>()) joints[t.name] = t;
        DrillRoot = joints["KnightRoot"];
        Rook = joints["RookRoot"];
        Head = joints["Knight"];
        Coronet = joints["Coronet"];
        Chest = joints["Gorget"];
        Belt = joints["Belt"];
        keep = joints["Keep"];

        // 귀는 머리와 함께 룩으로 옮기고, 진주와 장식은 지상 왕관에 고정한다.
        Head.SetParent(Rook, false);
        Head.localPosition = new Vector3(0, 8.34f, .5f);
        Head.localScale = Vector3.one * 1.34f;
        headRest = Head.localRotation;
        foreach (var t in joints.Values)
            if (t.name.StartsWith("Crown")) t.SetParent(Coronet, true);
        Coronet.localScale = Vector3.one * 1.14f;

        var crownBounds = Coronet.GetComponent<MeshFilter>().sharedMesh.bounds;
        coronetTop = crownBounds.center + Vector3.forward * crownBounds.extents.z;
        chestCenter = Chest.GetComponent<MeshFilter>().sharedMesh.bounds.center;
        beltCenter = Belt.GetComponent<MeshFilter>().sharedMesh.bounds.center;
        var pieces = new List<Transform>();
        foreach (var t in joints.Values)
            if (t.parent == DrillRoot || t.parent == Rook) pieces.Add(t);
        parts = pieces.ToArray();
        torso = pieces.FindAll(p => p.parent == DrillRoot && !p.name.StartsWith("Greave") && !p.name.StartsWith("Spur")).ToArray();
        rest = new Pose[parts.Length];
        falls = new Pose[parts.Length];
        kneelStart = new (Pose, Vector3)[parts.Length];
        restScale = new Vector3[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            rest[i] = new Pose(parts[i].localPosition, parts[i].localRotation);
            restScale[i] = parts[i].localScale;
        }

        wood = System.Array.FindAll(model.GetComponentsInChildren<MeshRenderer>(),
            skin => !skin.name.StartsWith("Flame."));
        foreach (var skin in wood) OmegaRig.ApplyWood(skin);
        headCenter = Head.GetComponent<MeshFilter>().sharedMesh.bounds.center;
        drillSkins = System.Array.FindAll(DrillRoot.GetComponentsInChildren<MeshRenderer>(),
            skin => !skin.name.StartsWith("Bishop."));
        foreach (var skin in drillSkins) MarkGlow(skin);
        for (int i = 0; i < 4; i++)
        {
            string side = i % 2 == 0 ? ".L" : ".R";
            Guns[i] = joints[(i < 2 ? "Culverin" : "Bombard") + side];
            Tips[i] = joints[(i < 2 ? "Tip" : "MainTip") + side];
            embers[i] = Forge.Orb(Tips[i], Vector3.zero, Vector3.zero, Forge.Mat("FF681C", 0, .4f, 4));
            embers[i].GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (i >= 2) continue;
            Feet[i] = joints["Greave" + side];
            thighs[i] = joints["Spur" + side];
            shoulders[i] = joints["Pauldron" + side];
            topSupports[i] = joints["Top support" + side];
            lowSupports[i] = joints["Lower support" + side];
            arms[i] = joints["Arm" + side];
            Drills[i] = joints["Bishop" + side];
            Points[i] = joints["DrillTip" + side];
            jets[i] = joints["Gimbal" + side];
            flames[i] = joints["Flame" + side];
            armor[i] = joints["Rocket" + side].GetComponent<MeshRenderer>();
            armor[i + 2] = Drills[i].GetComponent<MeshRenderer>();
            MarkPart(i);
            MarkPart(i + 2);
            var nozzle = Jet(i).GetComponent<MeshFilter>().sharedMesh;
            nozzles[i] = nozzle.bounds.center;
            rocketVertices[i] = System.Array.ConvertAll(nozzle.vertices,
                v => Rook.InverseTransformPoint(Jet(i).TransformPoint(v)));
            nozzleRest[i] = jets[i].localRotation;
            nozzleMounts[i] = jets[i].localPosition;
            BuildExhaust(i);
            sockets[i] = BrokenSocket(Drills[i]);
            SetJet(i, true);
        }
        Show(false);
    }

    // 나뭇결 셰이더에서 발광할 정점을 표시한다.
    static void MarkGlow(MeshRenderer skin)
    {
        var mesh = skin.GetComponent<MeshFilter>().mesh;
        var data = new Vector4[mesh.vertexCount];
        System.Array.Fill(data, new Vector4(-1, 1, 0, 0));
        mesh.SetUVs(3, data);
    }

    public void Show(bool visible) => model.SetActive(visible);

    // 나뭇결 셰이더의 균열이 기물의 길이에 맞춰 중앙에서 양끝으로 번지게 한다.
    void MarkPart(int i)
    {
        var mesh = armor[i].GetComponent<MeshFilter>().mesh;
        var bounds = mesh.bounds;
        var points = mesh.vertices;
        var marks = new Vector4[points.Length];
        for (int j = 0; j < marks.Length; j++)
        {
            Vector3 p = points[j];
            marks[j] = new Vector4(i + 1, p.x, (p.z - bounds.min.z) * 2.9f / bounds.size.z, p.y);
        }
        mesh.SetUVs(3, marks);
    }

    static GameObject BrokenSocket(Transform wrist)
    {
        var socket = Forge.Group(wrist, "Broken wrist", Vector3.zero);
        var burnt = Forge.Mat("462321");
        var shard = Forge.Mat("CD8851");
        Forge.Ring(socket, Vector3.forward * .14f, .58f, .55f, .42f, burnt).localRotation = Quaternion.Euler(90, 0, 0);
        for (int j = 0; j < 5; j++)
        {
            var radial = Quaternion.AngleAxis(j * 72, Vector3.forward) * Vector3.right;
            var splinter = Forge.Ring(socket, Vector3.forward * .49f + radial * .28f,
                .32f + .16f * (j % 3), .136f, .014f, shard, 5);
            splinter.localRotation = Quaternion.FromToRotation(Vector3.up, Vector3.forward + radial * .27f);
        }
        socket.gameObject.SetActive(false);
        return socket.gameObject;
    }

    public Transform Jet(int i) => armor[i].transform;
    public Vector3 JetPoint(int i) => Jet(i).TransformPoint(nozzles[i]);
    public bool JetActive(int i) => !disabled[i];

    public void SetJet(int i, bool active)
    {
        if (!active && !disabled[1 - i]) lowSide = i == 0 ? -1 : 1;
        disabled[i] = !active;
        if (!active) flames[i].localScale = Vector3.zero;
        WearPart(i, active ? 0 : 1, 0);
    }

    public void SetDrill(int i, bool active)
    {
        armor[i + 2].enabled = active;
        sockets[i].SetActive(!active);
        WearPart(i + 2, active ? 0 : 1, 0);
    }

    public void WearPart(int i, float loss, float flash)
    {
        this.loss[i] = loss;
        flashes[i] = flash;
        PaintPart(i);
    }

    void PaintPart(int i)
    {
        var light = flashes;
        wear.Clear();
        if (i < 2)
        {
            if (disabled[i]) wear.SetColor("_BaseColor", new Color(.19f, .088f, .047f));
            else light[i] = Max(.31f, light[i]);
        }
        else light[i] = Max(drillFlash, light[i]);
        wear.SetVector("_PawnDamage", loss);
        wear.SetVector("_PawnFlash", light);
        armor[i].SetPropertyBlock(wear);
    }

    public void FlashDrill(float strength)
    {
        if (drillFlash == strength) return;
        drillFlash = strength;
        wear.Clear();
        wear.SetFloat("_CrownLight", strength);
        foreach (var skin in drillSkins) skin.SetPropertyBlock(wear);
        PaintPart(2);
        PaintPart(3);
    }

    public void ClearHeat()
    {
        foreach (var ember in embers) ember.localScale = Vector3.zero;
    }

    public void Rest()
    {
        ClearHeat();
        if (assembly) assembly.enabled = false;
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i].SetLocalPositionAndRotation(rest[i].position, rest[i].rotation);
            parts[i].localScale = restScale[i];
        }
    }

    public void Aim(int i, Vector3 target, float weight, float heat, float kick)
    {
        var gun = Guns[i];
        Turn(gun, Tips[i], target - gun.position, weight);
        gun.position -= (Tips[i].position - gun.position).normalized * (kick * .88f + heat * .19f);
        embers[i].localScale = Vector3.one * (i < 2 ? .79f : 1.62f) * heat;
    }

    static void Turn(Transform from, Transform tip, Vector3 dir, float weight)
    {
        var axis = tip.position - from.position;
        var turn = Quaternion.FromToRotation(axis, dir);
        from.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * from.rotation;
    }

    /// <summary>배기구에서 멀어질수록 불꽃이 식도록 원본 메시를 나누고 바깥쪽에 불길을 더한다.</summary>
    void BuildExhaust(int i)
    {
        var flame = flames[i];
        var mesh = flame.GetComponent<MeshFilter>().mesh;
        flameLengths[i] = mesh.bounds.max.z;
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        var bands = new[] { new List<int>(), new List<int>(), new List<int>() };
        for (int j = 0; j < triangles.Length; j += 3)
        {
            int a = triangles[j], b = triangles[j + 1], c = triangles[j + 2];
            float z = (vertices[a].z + vertices[b].z + vertices[c].z) / (3 * flameLengths[i]);
            var band = bands[z < .36f ? 0 : z < .64f ? 1 : 2];
            band.Add(a);
            band.Add(b);
            band.Add(c);
        }
        mesh.subMeshCount = 3;
        for (int j = 0; j < 3; j++) mesh.SetTriangles(bands[j], j);
        var renderer = flame.GetComponent<MeshRenderer>();
        var orange = Forge.Mat("FF600B", 0, .2f, 2.6f);
        renderer.sharedMaterials = new[] { Forge.Mat("FFB537", 0, .2f, 3.6f), orange, Forge.Mat("F53607", 0, .2f, 1.7f) };
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        for (int j = 0; j < 3; j++)
        {
            var spark = Forge.Ring(flame, Vector3.zero, 1, .16f, .01f, orange, 5);
            spark.localRotation = Quaternion.AngleAxis(120 * j, Vector3.forward) * Quaternion.Euler(83, 0, 0);
            spark.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sparks[i, j] = spark;
        }
    }

    void Exhaust(int i, float boost)
    {
        var flame = flames[i];
        if (disabled[i] || boost <= 0)
        {
            flame.localScale = Vector3.zero;
            return;
        }

        float phase = Time.time * 23 + i * 4.8f;
        float pulse = .055f * Sin(phase) + .078f * Sin(phase * .62f);
        float length = (.61f + 2.32f * boost) * (1 + pulse);
        float radius = Clamp(.69f + .29f * boost - pulse, .6f, 1.23f);
        length = Min(length, Max(0, flame.position.y - .24f));
        flame.localScale = new Vector3(radius, radius, length / flameLengths[i]);
        for (int j = 0; j < 3; j++)
        {
            var spark = sparks[i, j];
            float streak = flameLengths[i] * (.45f + .19f * Sin(phase * .77f + 2.1f * j));
            spark.localScale = new Vector3(1, streak, 1);
            spark.localPosition = spark.localRotation * (Vector3.back * .49f + Vector3.up * (streak * .5f + .54f));
        }
    }

    /// <summary>흉곽을 축으로 기울이고 노즐을 반대로 꺾어 제동과 가속을 구별한다.</summary>
    public void Fly(Vector3 point, Quaternion yaw, float roll, float pitch, float power, float strafe = 0)
    {
        Rook.SetPositionAndRotation(point, yaw);
        var pivot = Rook.TransformPoint(0, PivotHeight, 0);
        Rook.RotateAround(pivot, Rook.forward, roll);
        Rook.RotateAround(pivot, Rook.right, pitch);
        for (int i = 0; i < 2; i++)
        {
            float sway = 1.25f * Sin(Time.time * 15 + i * PI);
            jets[i].localRotation = Quaternion.Euler(-pitch * .56f, 0, -roll * .68f - strafe * 18 + sway) * nozzleRest[i];
            float boost = power * (1 + (i == 0 ? 1 : -1) * (.007f * roll + .12f * strafe));
            if (disabled[1 - i]) boost *= 1.35f;
            Exhaust(i, Min(2.35f, boost));
        }
    }

    public void RetractJets(float t)
    {
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1;
            var jet = jets[i];
            jet.localPosition = Vector3.Lerp(nozzleMounts[i], new Vector3(.35f * side, 5.18f, 0), t);
            jet.localRotation = Quaternion.Slerp(jet.localRotation, Quaternion.Euler(0, 0, -side * 90) * nozzleRest[i], t);
            jet.localScale = Vector3.one * (1 - t);
            flames[i].localScale *= 1 - Clamp01(t * 2.5f);
        }
    }

    public void Step(float stride, float weight)
    {
        for (int i = 0; i < 2; i++)
        {
            float phase = stride + i * PI;
            Vector3 knee = Feet[i].position + Vector3.up * 1.73f;
            Feet[i].localPosition += new Vector3(0, Max(0, Sin(phase)) * .86f, -Cos(phase) * .98f) * weight;
            Connect(thighs[i], knee, Feet[i].position + Vector3.up * 1.73f);
        }
    }

    public void BeginKneel()
    {
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.parent == DrillRoot)
                kneelStart[i] = (new Pose(part.localPosition, part.localRotation), part.localScale);
        }
    }

    /// <summary>추락 충격을 버틸 때는 무릎을 꿇지 않고 양쪽 드릴을 바닥으로 내린다.</summary>
    public void Brace(float enter, float amount)
    {
        Twist(0, 14 * amount, .44f * amount);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1;
            Drill(i, DrillRoot.TransformPoint(2.76f * side, 2.15f, 1.06f),
                DrillRoot.TransformDirection(.4f * side, -.51f, 1), amount, 0);
        }
        BlendDrillPose(enter);
    }

    /// <summary>마지막 드릴이 파괴된 자세에서 무릎을 벌려 왕관과 양팔을 전방으로 숙인다.</summary>
    public void Kneel(float enter, float amount)
    {
        // 마지막 순간에 하중이 실리고, 무릎을 짚은 뒤에는 팔보다 상체가 늦게 돌아온다.
        float load = enter < 1 ? enter * enter : amount * (2 - amount);
        Twist(0, 46 * load, 1.26f * load);
        float brace = 1.44f + .4f * Sin(PI * amount);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1;
            var knee = Feet[i].position + Vector3.up * 1.73f;
            Feet[i].localPosition += new Vector3(.46f * side, 0, .44f * -side) * amount;
            var hip = DrillRoot.TransformVector(.14f * side, -.96f, .22f) * amount;
            thighs[i].position += hip;
            Connect(thighs[i], knee + hip, Feet[i].position + Vector3.up * 1.73f);
            Drill(i, DrillRoot.TransformPoint(2.91f * side, brace, 1.92f),
                DrillRoot.TransformDirection(.38f * side, -.24f, 1), amount, 0);
        }
        BlendDrillPose(enter);
    }

    void BlendDrillPose(float enter)
    {
        if (enter >= 1) return;
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.parent != DrillRoot) continue;
            var (pose, scale) = kneelStart[i];
            part.SetLocalPositionAndRotation(Vector3.Lerp(pose.position, part.localPosition, enter),
                Quaternion.Slerp(pose.rotation, part.localRotation, enter));
            part.localScale = Vector3.Lerp(scale, part.localScale, enter);
        }
    }

    public void Look(Vector3 player)
    {
        // 선회한 룩을 기준으로 시선을 돌리고, 턱이 성가퀴에 묻히지 않도록 숙이는 각도를 줄인다.
        var look = Rook.InverseTransformDirection(player + Vector3.up * 1.72f - Head.position);
        float yaw = Atan2(look.x, look.z) * Rad2Deg + 9;
        float pitch = Clamp(Atan2(-look.y, new Vector2(look.x, look.z).magnitude) * Rad2Deg * .56f, -9, 16);
        var direction = Quaternion.Euler(pitch, yaw, 0) * Vector3.forward;
        var tracking = Quaternion.FromToRotation(headRest * Vector3.right, direction) * headRest;
        Head.localRotation = Quaternion.Slerp(tracking, Head.localRotation, slump);
        if (restart > 0 && restart < 1)
            for (int i = 0; i < Guns.Length; i++) Aim(i, player + Vector3.up * 1.2f, .56f * restart, 0, 0);
    }

    public void Twist(float yaw, float pitch, float sink)
    {
        var hip = DrillRoot.TransformPoint(0, 2.45f, 0);
        foreach (var part in torso)
        {
            part.RotateAround(hip, DrillRoot.right, pitch);
            part.RotateAround(hip, DrillRoot.up, yaw);
            part.position -= Vector3.up * sink;
        }
    }

    // 기물의 길이축만 늘려 팔과 비숍의 굽, 허벅지와 발목을 잇는다.
    static void Connect(Transform joint, Vector3 from, Vector3 to)
    {
        Vector3 old = from - joint.position, axis = to - joint.position;
        joint.rotation = Quaternion.FromToRotation(old, axis) * joint.rotation;
        joint.localScale = new Vector3(1, 1, joint.localScale.z * axis.magnitude / old.magnitude);
    }

    /// <summary>비숍의 굽을 팔꿈치에 둔 채 끝을 찌르거나 바닥 가까이 눕혀 휘두른다.</summary>
    public void Drill(int i, Vector3 goal, Vector3 direction, float weight, float turns)
    {
        var arm = arms[i];
        var drill = Drills[i];
        var wrist = Vector3.Lerp(drill.position, goal, weight);
        Connect(arm, drill.position, wrist);
        drill.position = wrist;
        Turn(drill, Points[i], direction, weight);
        drill.rotation = Quaternion.AngleAxis(turns * 360, Points[i].position - drill.position) * drill.rotation;
    }

    public void Exchange(int gun, int arm, float t)
    {
        if (t <= 0) return;
        var cannon = Guns[gun];
        var drill = Drills[arm];
        Vector3 from = cannon.position, to = drill.position;
        float lift = Sin(PI * t);
        float side = arm == 0 ? -1 : 1;
        var outboard = Vector3.Slerp(Rook.right, DrillRoot.right, t) * side;
        cannon.position = Vector3.Lerp(from, to, t) + (Vector3.up * 3.2f + outboard * 2.9f) * lift;
        drill.position = Vector3.Lerp(to, from, t) + (DrillRoot.forward * 3.6f - Vector3.up * .63f) * lift;

        // 대포는 손목 바깥쪽을 돌아 뒤를 향하고, 비숍은 낮은 앞쪽 경로로 포좌에 들어간다.
        var muzzle = Tips[gun].position - cannon.position;
        var recoil = -DrillRoot.forward + Vector3.down * .22f + DrillRoot.right * (side * .18f);
        var axis = t < .5f ? Vector3.Slerp(muzzle.normalized, outboard, 2 * t)
            : Vector3.Slerp(outboard, recoil, 2 * t - 1);
        Turn(cannon, Tips[gun], axis, 1);
        Turn(drill, Points[arm], Rook.forward + Vector3.down * .6f + Rook.right * (side * .21f), t);
        drill.rotation = Quaternion.AngleAxis(720 * t, Points[arm].position - drill.position) * drill.rotation;
    }

    // 아래의 결합 시점은 모션과 걸쇠 소리, 접촉 불꽃이 함께 사용한다.
    public const float Plant = .36f, Pelvis = .88f, Thorax = 1.22f, Waist = 1.54f;
    public const float Elbow = 1.94f, Collar = 2.31f, Battery = 2.61f, Helm = 3.14f;
    public const float Interval = .18f, AssemblyLength = Helm + .12f;

    /// <summary>기물을 결합부 앞까지 옮겨 정렬한 뒤 축 방향으로 밀어 잠근다. 분리할 때는 반대로 풀린다.</summary>
    public void Assemble(Transform root, OmegaRig rig, Transform[] guns, Transform[] tips, float phase)
    {
        if (phase <= 0) return;
        if (!assembly) assembly = rig.CreateAssembly(model.transform, mounts);
        assembly.enabled = true;
        float time = phase * AssemblyLength;
        float Stage(float from, float to) => SmoothStep(0, 1, InverseLerp(from, to, time));
        float Travel(float at, float duration) => Stage(at - duration, at - .215f);

        // 마지막 한 뼘은 직선으로 끼우고 잠금 직후에 짧게 되튄다.
        float Slide(float at)
        {
            float u = InverseLerp(at - .117f, at, time);
            float rebound = Stage(at, at + .039f) - Stage(at + .039f, at + .104f);
            return 1 - u * u + .075f * rebound;
        }

        void Seat(Transform piece, float at, float duration, Vector3 rail, Vector3 arc,
            Vector3 position, Quaternion rotation, Vector3 scale)
        {
            float u = Travel(at, duration);
            piece.SetPositionAndRotation(Vector3.Lerp(piece.position, position + rail * Slide(at), u) + arc * (4 * u * (1 - u)),
                Quaternion.Slerp(piece.rotation, rotation, u));
            piece.localScale = Vector3.Lerp(piece.localScale, scale, u);
        }

        // 모양이 다른 부품만 조립 도중 원본 리그로 넘긴다.
        void Lock(Transform piece, Transform bone, float at, float duration, Vector3 rail, Vector3 arc,
            Vector3 position, Quaternion rotation, Vector3 scale)
        {
            Seat(piece, at, duration, rail, arc, position, rotation, scale);
            var mount = mounts[bone];
            mount.SetPositionAndRotation(bone.position + rail * Slide(at), bone.rotation);
            mount.localScale = bone.lossyScale * Stage(at - .305f, at - .194f);
            piece.localScale *= 1 - Stage(at - .19f, at - .122f);
        }

        var hip = rig.Bone("Pelvis");
        var chest = rig.Bone("Thorax");
        var crown = rig.Bone("Coronet");
        var knight = rig.Bone("Knight");
        var up = root.up;
        var front = root.forward;
        var right = root.right;
        var upright = Quaternion.LookRotation(Vector3.up, Vector3.forward);
        RetractJets(Stage(.05f, .62f));

        // 흉곽이 굽 한쪽을 먼저 걸고 일어선다. 나이트와 양쪽 받침도 같은 축을 따라간다.
        var rider = keep.InverseTransformPoint(Head.position);
        var facing = Quaternion.Inverse(keep.rotation) * Head.rotation;
        Chest.position = Vector3.Lerp(Chest.position, hip.position, Stage(.17f, .81f));
        Chest.localScale *= 1 - Stage(.52f, .79f);
        Seat(keep, Thorax, .77f, up * 1.13f, -front * .76f, chest.position, chest.rotation, Vector3.one);
        float fold = Stage(.55f, .98f) - Stage(1.04f, Thorax);
        var edge = keep.position + right * 1.73f;
        var tilt = Quaternion.AngleAxis(-14 * fold, front) * Quaternion.AngleAxis(13 * fold, right);
        void Rock(Transform part) => part.SetPositionAndRotation(edge + tilt * (part.position - edge), tilt * part.rotation);
        Rock(keep);
        Seat(Belt, Pelvis, .83f, up * .73f, -front * .53f, hip.position, hip.rotation * upright,
            new Vector3(.840336f, .840336f, 1.098901f));

        // 왕관은 앞쪽에서 옆으로 누워 올라오고, 밑동부터 세우며 목에 꽂힌다.
        float lift = Stage(.13f, 1.19f);
        float flip = Stage(.18f, .92f) - Stage(1.24f, Collar - .06f);
        Coronet.position = Vector3.Lerp(Coronet.position, crown.position + front * 3.48f + right * 2.14f, lift);
        Lock(Coronet, crown, Collar, 1.18f, up * .93f, up * 1.72f, crown.position,
            crown.rotation * upright, new Vector3(1.163f, 1.163f, 1.389f));
        var rollCrown = Quaternion.AngleAxis(-39 * flip, front) * Quaternion.AngleAxis(28 * flip, right);
        Coronet.rotation = rollCrown * Coronet.rotation;
        mounts[crown].rotation = rollCrown * mounts[crown].rotation;

        // 말머리는 흉곽에 탄 채로 한 번 숙이고, 왕관이 들어설 때 뒤로 젖혔다가 정면을 본다.
        float rear = Stage(.86f, 2.13f);
        float glance = Stage(.68f, 1.76f) - Stage(2.23f, 2.99f);
        float nod = Stage(.94f, 1.29f) - Stage(1.29f, 1.86f);
        float toss = Stage(1.42f, 2.12f) - Stage(2.12f, Helm - .1f);
        Head.SetPositionAndRotation(Vector3.Lerp(keep.TransformPoint(rider),
            knight.position + up * 2.26f - front * 1.84f - right * 1.02f, rear), keep.rotation * facing);
        Lock(Head, knight, Helm, 1.03f, up * 1.08f, up * .54f, knight.TransformPoint(0, .11612f, -.46574f),
            knight.rotation * Quaternion.LookRotation(new Vector3(0, -.241922f, .970296f), Vector3.left),
            Vector3.one * 1.124f);
        var look = Quaternion.AngleAxis(-43 * glance, up) * Quaternion.AngleAxis(15 * nod - 23 * toss, right);
        Head.rotation = look * Head.rotation;
        mounts[knight].rotation = look * mounts[knight].rotation;

        for (int i = 0; i < 2; i++)
        {
            string suffix = i == 0 ? ".L" : ".R";
            float side = i == 0 ? -1 : 1;
            var outside = root.right * side;
            float delay = i * Interval;
            float step = Plant + delay;
            var foot = rig.Bone("Foot" + suffix);
            var thigh = rig.Bone("Thigh" + suffix);
            var sole = foot.TransformPoint(0, 4.11337f, 0);
            float stride = Stage(delay, step);
            var basePoint = Vector3.Lerp(Feet[i].position, sole, stride) + up * (1.8f * stride * (1 - stride));
            Feet[i].position = basePoint;
            Feet[i].rotation = Quaternion.AngleAxis(19 * Sin(PI * stride), right) * Feet[i].rotation;
            float unfold = Stage(step - .15f, step + .17f);
            var boot = mounts[foot];
            boot.SetPositionAndRotation(basePoint + (foot.position - sole) * unfold, foot.rotation);
            boot.localScale = Vector3.Scale(foot.lossyScale, new Vector3(Sqrt(unfold), unfold, Sqrt(unfold)));
            Feet[i].localScale *= 1 - Stage(step + .05f, step + .17f);
            Lock(thighs[i], thigh, step + .31f, .65f, outside * .39f, up * .4f,
                thigh.position, thigh.rotation * upright, new Vector3(1.587f, 1.587f, 1.37f));

            // 팔꿈치는 연결 축이 먼저 뻗고 비숍의 굽은 바깥을 돌아서 끼워진다.
            var upper = rig.Bone("UpperArm" + suffix);
            var elbow = rig.Bone("Forearm" + suffix);
            var bishop = new Vector3(.2307f * side, -.9689f, -.0892f);
            float armAt = Elbow + delay;
            float raised = Stage(.25f, 1.31f + delay);
            float swing = Stage(.18f, .95f + delay) - Stage(.95f + delay, armAt - .22f);
            var shoulder = upper.position + outside * 1.08f - front * (swing * .46f);
            shoulders[i].position = Vector3.Lerp(shoulders[i].position, shoulder, raised);
            shoulders[i].localScale *= 1 - Stage(1.13f, 1.48f + delay);
            arms[i].position = Vector3.Lerp(arms[i].position, shoulder, raised);
            var arm = arms[i];
            Lock(arm, upper, armAt - .24f, .97f, outside * .84f, front * .54f,
                upper.position, upper.rotation * upright, new Vector3(1.471f, 1.471f, 2.042f));
            var hand = Drills[i];
            // 비숍이 뒤집힐 때까지 굽을 위팔 끝에 붙여 둔다.
            var wrist = Vector3.Lerp(arm.TransformPoint(0, 0, 2.043f), elbow.position, Stage(armAt - .72f, armAt - .55f));
            hand.position = Vector3.Lerp(hand.position, wrist, raised);
            Turn(hand, Points[i], outside * .87f + front * .48f + up * .58f, swing);
            Lock(hand, elbow, armAt, .98f, outside * .83f - up * .21f, outside * 1.45f + up * .56f,
                elbow.TransformPoint(0, 3.50032f, 0), elbow.rotation * Quaternion.LookRotation(bishop, Vector3.forward),
                new Vector3(1.235f, 1.235f, 1.102f));

            // 위아래 포 받침의 끝 자세는 원본 흉곽과 골반에 붙은 기물의 본 기준 좌표다.
            var lower = Quaternion.LookRotation(new Vector3(-side * .553436f, .114864f, -.824933f),
                new Vector3(-side * .40951f, .824933f, .389598f));
            Seat(lowSupports[i], Pelvis, .83f, up * .73f, -front * .53f,
                hip.TransformPoint(-side * .896f, 1.44f, .224f), hip.rotation * lower, new Vector3(1, 1, 1.197019f));
            var upperMount = Quaternion.LookRotation(new Vector3(side * .23569f, -.449283f, -.86174f),
                new Vector3(side * .368797f, .86174f, -.348415f));
            Seat(topSupports[i], Thorax, .77f, up * 1.13f, -front * .76f,
                chest.TransformPoint(-side * 2.88f, 4.816f, .96f), chest.rotation * upperMount,
                new Vector3(.970874f, .970874f, .789365f));
            Rock(topSupports[i]);
            for (int g = i; g < 4; g += 2)
            {
                bool main = g >= 2;
                float at = (main ? Battery : Waist) + delay;
                var gun = guns[g];
                var axis = (tips[g].position - gun.position).normalized;
                // 먼저 포미를 받침에 건다. 긴 주포는 위에서 내려치고 허리포는 아래에서 퍼 올린다.
                var rail = main ? outside * .21f + up * .07f : axis * .46f;
                var arc = main ? -front * .48f : front * .65f;
                float open;
                float yaw;
                float pitch;
                if (main)
                {
                    var clear = Guns[g].position + (outside * 2.34f - up * .56f) * Stage(.06f, .56f);
                    var hinge = gun.position - front * .32f;
                    Guns[g].position = Vector3.Lerp(clear, hinge, Stage(.51f, 1.4f + delay));
                    open = Stage(.01f + delay * .42f, .68f + delay);
                    float raise = Stage(.64f + delay, at - .76f);
                    yaw = 61 - 26 * raise;
                    pitch = 18 + 24 * raise - 8 * Stage(at - .72f, at - .42f);
                }
                else
                {
                    // 팔꿈치가 펴지기 전에 포미를 골반 옆으로 당겨 포구가 팔 밑을 지난다.
                    var clear = Guns[g].position + (outside * 1.76f + up * .44f) * Stage(0, .35f);
                    var hinge = gun.position + outside * .36f + front * .63f;
                    Guns[g].position = Vector3.Lerp(clear, hinge, Stage(.37f, 1.04f + delay * .42f));
                    open = Stage(0, .43f + delay * .38f);
                    yaw = 57 - 35 * Stage(.42f, .97f + delay * .42f);
                    pitch = -24 + 9 * Stage(.58f, at - .27f);
                }
                var roll = new Vector3(-side * (main ? .4163f : .5697f), 0, main ? .9092f : .8219f);
                Lock(Guns[g], gun, at, main ? 1.15f : 1.04f, rail, arc, gun.position,
                    gun.rotation * Quaternion.LookRotation(Vector3.up, roll), Vector3.one / (main ? 1.06f : 1.38f));

                // 회전 중심은 포 뒤의 축이다. 맞물릴 때 포구만 한 번 더 흔들린다.
                var fan = root.rotation * Quaternion.Euler(-pitch, side * yaw, 0) * Vector3.forward;
                float close = InverseLerp(at - (main ? .51f : .35f), at, time);
                var direction = Vector3.Slerp(fan, axis, close * close);
                float bounce = Stage(at, at + .054f) - Stage(at + .054f, at + .21f);
                direction = Quaternion.AngleAxis((main ? 6 : -4) * bounce, right) * direction;
                var aim = Vector3.Slerp(Guns[g].forward, direction, open);
                if (main)
                {
                    var hook = (aim * .49f + up * .18f) * (Stage(.88f, 1.37f + delay) - Stage(at - .45f, at));
                    Guns[g].position -= hook;
                    mounts[gun].position -= hook;
                }
                float turn = Stage(at - .55f, at - .23f) - Stage(at - .08f, at + .04f);
                var twist = Quaternion.AngleAxis(side * (main ? 20 : 15) * turn, aim);
                Guns[g].rotation = twist * Quaternion.FromToRotation(Guns[g].forward, aim) * Guns[g].rotation;
                mounts[gun].rotation = twist * Quaternion.FromToRotation(axis, aim) * mounts[gun].rotation;
            }
        }
    }

    /// <summary>추락 순간의 자세를 보존하고 먼저 고장 난 추진기가 판에 닿을 지점을 고정한다.</summary>
    public void BeginFall(Vector3? obstacle = null)
    {
        dropFrom = new Pose(Rook.TransformPoint(0, PivotHeight, 0), Rook.rotation);
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].parent == Rook) falls[i] = new Pose(parts[i].localPosition, parts[i].localRotation);

        upright = Quaternion.LookRotation(Vector3.ProjectOnPlane(Rook.forward, Vector3.up));
        const float edge = Court.PlayerLimit - 4;
        Vector3 OnBoard(Vector3 p) => new(Clamp(p.x, -edge, edge), 0, Clamp(p.z, -edge, edge));
        var landing = OnBoard(FlightPoint + upright * new Vector3(lowSide * 2.7f, 0, 3.2f));
        if (obstacle.HasValue)
        {
            var drill = Vector3.ProjectOnPlane(obstacle.Value, Vector3.up);
            if (Vector3.Distance(landing, drill) < 7.5f)
            {
                var away = landing - drill;
                if (away.sqrMagnitude < .001f) away = -(upright * Vector3.forward);
                landing = OnBoard(drill + 7.5f * away.normalized);
                if (Vector3.Distance(landing, drill) < 7.49f) landing = drill - drill.normalized * 7.5f;
            }
        }
        CrashPoint = landing;
        var tilt = upright * Quaternion.Euler(17, 11 * lowSide, -31 * lowSide);
        contact = Sole(tilt);
        impact = new Pose(landing - tilt * contact, tilt);
        foreach (var flame in flames) flame.localScale = Vector3.zero;
    }

    // 기울기가 변해도 추진기의 가장 낮은 모서리가 판 아래로 들어가지 않도록 한다.
    Vector3 Sole(Quaternion angle)
    {
        var down = Quaternion.Inverse(angle) * Vector3.down;
        var lowest = rocketVertices[0][0];
        foreach (var vertices in rocketVertices)
            foreach (var v in vertices)
                if (Vector3.Dot(v - lowest, down) > 0) lowest = v;
        return lowest;
    }

    /// <summary>흉곽을 축으로 균형을 잃고 낙하한 뒤 충돌한 노즐을 짚고 되튄다.</summary>
    public void Fall(float elapsed, float remaining)
    {
        float t = Clamp01(elapsed / LandingTime);
        float after = Max(0, elapsed - LandingTime);
        float bounce = Clamp01(after / .32f);
        float hit = SmoothStep(0, 1, after / .065f) - SmoothStep(0, 1, InverseLerp(.065f, .29f, after));
        float settle = SmoothStep(0, 1, InverseLerp(.06f, .43f, after));
        float spinUp = InverseLerp(.55f, 0, remaining);
        restart = SmoothStep(0, 1, InverseLerp(.14f, 1, spinUp));
        var pivot = Vector3.up * PivotHeight;
        if (elapsed < LandingTime)
        {
            float lurch = SmoothStep(0, 1, t / .22f) - SmoothStep(0, 1, InverseLerp(.22f, .61f, t));
            var angle = Quaternion.Slerp(dropFrom.rotation, impact.rotation, t);
            angle *= Quaternion.Euler(-12 * lurch, 0, -16 * lowSide * lurch);
            var end = impact.position + impact.rotation * pivot;
            var center = Vector3.Lerp(dropFrom.position, end, t * (.56f + .44f * t));
            center.y = Lerp(dropFrom.position.y, end.y, t * t * t) + .64f * lurch;
            Rook.SetPositionAndRotation(center - angle * pivot, angle);
        }
        else
        {
            var restAngle = upright * Quaternion.Euler(13, 7 * lowSide, -17 * lowSide);
            var angle = Quaternion.Slerp(impact.rotation, restAngle, settle)
                * Quaternion.Euler(6 * hit, 0, -4 * lowSide * hit);
            angle = Quaternion.Slerp(angle, upright, restart);
            var pos = CrashPoint - angle * contact;
            pos.y = Lerp(-(angle * Sole(angle)).y, 1.8f, restart) + 2.24f * bounce * (1 - bounce);
            Rook.SetPositionAndRotation(pos, angle);
        }

        // 조준하던 포와 기울어진 노즐이 관성에 따라 한 박자 늦게 처진다.
        float release = SmoothStep(0, 1, elapsed / .57f);
        for (int i = 0; i < parts.Length && release < 1; i++)
        {
            var part = parts[i];
            if (part.parent != Rook) continue;
            part.SetLocalPositionAndRotation(Vector3.Lerp(falls[i].position, rest[i].position, release),
                Quaternion.Slerp(falls[i].rotation, rest[i].rotation, release));
        }
        slump = release * (1 - restart);
        Head.localRotation = Quaternion.Euler(15 + 10 * hit, 8 * lowSide, -6 * lowSide)
            * Quaternion.FromToRotation(headRest * Vector3.right, Vector3.forward) * headRest;
        for (int i = 0; i < Guns.Length; i++)
        {
            float droop = 6 * t + 12 * hit + (i < 2 ? 6 : 10) * settle;
            var gun = Guns[i];
            gun.localRotation = Quaternion.AngleAxis(droop * (1 - restart), Vector3.right) * gun.localRotation;
            float floor = i < 2 ? 1.1f : 1.72f;
            if (Tips[i].position.y < floor)
            {
                var axis = Tips[i].position - gun.position;
                float y = floor - gun.position.y;
                var flat = Vector3.ProjectOnPlane(axis, Vector3.up).normalized;
                Turn(gun, Tips[i], flat * Sqrt(Max(0, axis.sqrMagnitude - y * y)) + Vector3.up * y, 1);
            }
        }
        if (spinUp > 0)
        {
            for (int i = 0; i < 2; i++)
            {
                if (spinUp < .17f && (i == 0 ? -1 : 1) == lowSide) continue;
                if (disabled[i]) SetJet(i, true);
                Exhaust(i, Min(1.86f, spinUp * 6) - .86f * restart);
            }
        }
    }

    /// <summary>먼저 쓰러진 기체의 목재만 현재 자세로 복제해 이후의 전투 동작과 분리한다.</summary>
    public void BreakApart(bool air)
    {
        var root = air ? Rook : DrillRoot;
        debris = Forge.Group(model.transform, "Debris", Vector3.zero);
        foreach (var skin in wood)
        {
            var part = skin.transform;
            if (!skin.enabled || !part.IsChildOf(root)) continue;
            var mesh = part.GetComponent<MeshFilter>().sharedMesh;
            var piece = Forge.Group(debris, part.name, Vector3.zero);
            piece.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var copy = piece.gameObject.AddComponent<MeshRenderer>();
            copy.sharedMaterials = skin.sharedMaterials;
            skin.GetPropertyBlock(wear);
            copy.SetPropertyBlock(wear);
            piece.SetPositionAndRotation(part.position, part.rotation);
            piece.localScale = part.lossyScale;

            int i = fragments.Count;
            float yaw = i * 137.5f;
            var center = part.TransformPoint(mesh.bounds.center);
            float radius = mesh.bounds.extents.x * piece.localScale.x;
            float launch = 2.6f + .88f * (i % 5);
            fragments.Add(new Fragment
            {
                piece = piece, scale = piece.localScale, center = center,
                offset = Vector3.Scale(mesh.bounds.center, piece.localScale),
                start = part.rotation, end = Quaternion.Euler(0, yaw, 90),
                drift = Quaternion.Euler(0, yaw, 0) * Vector3.forward * (2.3f + i % 6),
                launch = launch, radius = radius,
                duration = (launch + Sqrt(launch * launch + 48 * Max(0, center.y - radius))) / 24
            });
        }
        root.gameObject.SetActive(false);
    }

    /// <summary>부품 중심 기준으로 회전시키고 판에 한 번 튀었다가 작아지며 사라지게 한다.</summary>
    public void TickDebris(float dt)
    {
        if (!debris) return;
        debrisTime += dt;
        bool visible = false;
        foreach (var f in fragments)
        {
            float t = Min(debrisTime, f.duration);
            float u = t / f.duration;
            float landed = debrisTime - f.duration;
            float size = 1 - SmoothStep(0, 1, (landed - .32f) / .52f);
            var center = f.center + f.drift * (u * (1.5f - .5f * u));
            center.y = landed < 0 ? Lerp(f.center.y, Max(f.center.y, f.radius), u) + t * (f.launch - 12 * t)
                : f.radius * size + .23f * Sin(PI * Clamp01(landed / .23f));
            var spin = Quaternion.Slerp(f.start, f.end, u) * Quaternion.AngleAxis(360 * u, Vector3.forward);
            f.piece.SetPositionAndRotation(center - spin * (f.offset * size), spin);
            f.piece.localScale = f.scale * size;
            visible |= size > 0;
        }
        if (visible) return;
        Object.Destroy(debris.gameObject);
        debris = null;
        fragments.Clear();
    }

    public void Scatter(float elapsed)
    {
        if (!falling)
        {
            falling = true;
            ClearHeat();
            foreach (var flame in flames) flame.localScale = Vector3.zero;
            for (int i = 0; i < parts.Length; i++)
                falls[i] = new Pose(parts[i].position, parts[i].rotation);
        }
        for (int i = 0; i < parts.Length; i++)
        {
            var pose = falls[i];
            float t = Clamp01(elapsed / (.46f + pose.position.y * .037f));
            var target = pose.position + Quaternion.Euler(0, i * 137.5f, 0) * Vector3.forward * (3 + i % 5);
            target.y = .96f;
            var p = Vector3.Lerp(pose.position, target, t * t);
            parts[i].SetPositionAndRotation(p, Quaternion.AngleAxis(90 * t, Vector3.forward) * pose.rotation);
        }
    }
}
