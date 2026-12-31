using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>빅룩의 원본 본과 분리되는 기물을 한 스킨에 묶어 60fps 자세로 재생한다.</summary>
public sealed class BigRookRig : IDisposable
{
    public enum Motion
    {
        Idle, Waddle, SplitCannon, SideRoll, CannonShot, BodyCheck, AirBurst, Pincer, RearUp, SpiderIdle, Stride,
        Pierce, Rollers, Billiards, Hinge, Toss, Brake, Fracture, Rampage, Scatter, Vault, Claws
    }

    struct Key
    {
        public Vector3 position, scale;
        public Quaternion rotation;
    }

    sealed class Clip
    {
        public int last;
        public bool constant = true;
        public readonly Dictionary<string, (Transform part, Key[] keys)> tracks = new();
    }

    // 한 삼각형의 세 정점은 모두 같은 본에 묶여 있어 로컬 좌표를 재사용할 수 있다.
    sealed class Surface
    {
        public Bounds bounds;
        public readonly List<(Vector3 a, Vector3 ab, Vector3 ac)> faces = new();
    }

    readonly Dictionary<Transform, Surface> surfaces = new();
    readonly Dictionary<Motion, Clip> clips = new();
    readonly Dictionary<Transform, Key> released = new();
    readonly HashSet<Transform> legParts = new();
    readonly List<(Transform hip, Transform knee, Transform ankle, Transform[] thigh, Transform[] shin, Transform[] tip)> legs = new();
    readonly List<Transform[]> weaponFeet = new();
    readonly List<Transform[]> brakeFeet = new();
    readonly List<(Transform thigh, Transform knee, Transform shin, Vector3 rest)> cueLegs = new();
    readonly List<(Transform piece, string stage, bool high, bool left)> waist = new();
    readonly Key hinge;
    bool waistVisible;
    static readonly float[] RollCenters = { 1.5f, 1.58f, 1.9f };
    readonly List<Vector3> footRim = new(), headRim = new();
    readonly List<Vector3> wholeRim = new(), splitRim = new(), brokenRim = new();
    List<Vector3> waistRim;
    readonly Transform model;
    readonly Mesh mesh;
    readonly SkinnedMeshRenderer skin;
    static readonly Bounds BattleBounds = new(new Vector3(0, 9, 18), new Vector3(90, 34, 80));
    readonly MaterialPropertyBlock light = new();
    readonly Material[] materials = new Material[10];
    Motion current;
    Clip active;
    bool reuseIdle;

    public BigRookRig(Transform parent)
    {
        model = Forge.Group(parent, "Big Rook", Vector3.zero);
        var data = Resources.Load<TextAsset>("Models/BigRook");
        using var stream = new GZipStream(new MemoryStream(data.bytes), CompressionMode.Decompress);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        buffer.Position = 0;
        using var reader = new BinaryReader(buffer);
        var bones = new Transform[reader.ReadInt32()];
        for (int i = 0; i < bones.Length; i++)
        {
            bones[i] = Forge.Group(model, reader.ReadString(), Vector3.zero);
            bones[i].localScale = Vector3.zero;
        }

        mesh = ReadMesh(reader, bones);
        var wood = new[] { "A86838", "D99553", "FFDBA2", "BE7B41", "EAB67E", "422622" };
        for (int i = 0; i < wood.Length; i++)
        {
            materials[i] = ChessWood.Material(wood[i], i == 5 ? .1f : .52f);
            materials[i].SetFloat("_UseUV", 1);
        }
        materials[6] = Forge.Mat("653D24", .55f);
        materials[7] = Forge.Mat("EBAB46", .24f, .62f, .65f);
        materials[8] = Forge.Mat("C3C8BA", .8f, .76f);
        materials[9] = Forge.Mat("382F2B", .56f, .36f);

        skin = model.gameObject.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh = mesh;
        skin.sharedMaterials = materials;
        skin.bones = bones;
        skin.rootBone = model;
        skin.quality = SkinQuality.Bone1;
        // 쌍둥이 롤러와 쇠구슬이 본체에서 멀어진 뒤에도 그림자를 그린다.
        skin.localBounds = BattleBounds;

        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            var motion = Enum.Parse<Motion>(reader.ReadString());
            var clip = new Clip { last = reader.ReadInt32() - 1 };
            int tracks = reader.ReadInt32();
            for (int j = 0; j < tracks; j++)
            {
                var part = bones[reader.ReadInt32()];
                var keys = new Key[reader.ReadInt32()];
                if (keys.Length > 1) clip.constant = false;
                for (int k = 0; k < keys.Length; k++)
                {
                    keys[k].position = ReadPoint(reader);
                    keys[k].rotation = new Quaternion(reader.ReadSingle(), reader.ReadSingle(),
                        reader.ReadSingle(), reader.ReadSingle());
                    keys[k].scale = ReadPoint(reader);
                }
                clip.tracks.Add(part.name, (part, keys));
            }
            clips.Add(motion, clip);
        }
        var fracture = clips[Motion.Fracture].tracks;
        foreach (var (name, track) in fracture)
        {
            if (!name.StartsWith("Waist.", StringComparison.Ordinal)) continue;
            var fields = name.Split('.');
            waist.Add((track.part, fields[1], fields[2] == "High", fields[3] == "L"));
        }
        hinge = fracture["Waist.Break.High.L"].keys[0];
        hinge.position -= fracture["Crown"].keys[0].position;
        BuildPincer();
        Sample(Motion.Idle, 0);
        foreach (string side in new[] { ".FR", ".FL", ".BR", ".BL" })
        {
            Transform Joint(string name) => clips[Motion.SpiderIdle].tracks[name + side].part;
            var thigh = new[] { Joint("Thigh"), Joint("Thigh1"), Joint("Knee") };
            var shin = new[] { Joint("Shin"), Joint("Shin1"), Joint("Shin2"), Joint("Shin3") };
            var tip = new[] { Joint("Ankle"), Joint("Tarsus"), Joint("Tarsus1"), Joint("Tarsus2"), Joint("Foot") };
            legs.Add((Joint("Pivot"), Joint("Knee"), tip[0], thigh, shin, tip));
            legParts.UnionWith(thigh);
            legParts.UnionWith(shin);
            legParts.UnionWith(tip);

            Transform Weapon(string name) => clips[Motion.Toss].tracks[name + side.Substring(1)].part;
            weaponFeet.Add(new[] { Weapon("Ankle"), Weapon("Tarsus"), Weapon("Foot") });
            Transform Folded(string name) => clips[Motion.Brake].tracks["Fold " + name + side].part;
            brakeFeet.Add(new[] { Folded("Tarsus"), Folded("Tarsus1"), Folded("Tarsus2") });
            var rest = clips[Motion.Billiards].tracks["Ankle" + side.Substring(1)].keys[0].position;
            cueLegs.Add((Weapon("Thigh"), Weapon("Knee"), Weapon("Shin"), rest));
        }
    }

    // 1페이즈의 몸통 위에 2페이즈 투척용 머리를 조립한다. 투척 준비 때의 회전과 다리 높이는 뺀다.
    void BuildPincer()
    {
        var clip = new Clip { last = 192 };
        var idle = clips[Motion.Idle].tracks;
        foreach (string name in new[] { "Root", "Base", "Base.L", "Base.R", "Crown", "Crown.L", "Crown.R", "Visor", "Spider", "Sleeve", "Saddle" })
            clip.tracks.Add(name, idle[name]);

        var toss = clips[Motion.Toss].tracks;
        var cap = toss["Cap"].keys[0];
        var center = idle["Visor"].keys[0].position + Vector3.up * 2;
        foreach (var (part, keys) in toss.Values)
        {
            if (part.name != "Cap" && !part.name.StartsWith("Tooth")) continue;
            var home = keys[0];
            home.position = center + Quaternion.Inverse(cap.rotation) * (home.position - cap.position);
            home.rotation = Quaternion.identity;
            clip.tracks.Add(part.name, (part, new[] { home }));
        }
        clips.Add(Motion.Pincer, clip);
    }

    static Vector3 ReadPoint(BinaryReader reader) =>
        new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    Mesh ReadMesh(BinaryReader reader, Transform[] bones)
    {
        // 거신병의 피격 셰이더에서 몸통 네 구역과 다리 네 개를 따로 밝힌다.
        var slots = new Vector2[bones.Length];
        var rims = new HashSet<Vector3>[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            string label = bones[i].name;
            if (label is "FootShell" or "HeadShell" || label.StartsWith("Waist.", StringComparison.Ordinal))
                rims[i] = new HashSet<Vector3>();
            slots[i].x = label switch
            {
                "Base.L" or "Base.R" or "FootShell" or "HeelL" or "HeelR" => 1,
                "Crown.L" or "Crown.R" or "NeckL" or "NeckR" => 2,
                var name when name.StartsWith("Waist.", StringComparison.Ordinal) => 2,
                "Visor.L" or "Visor.R" or "HeadShell" or "HeadL" or "HeadR" or "Cap" => 3,
                _ when label.EndsWith("FR", StringComparison.Ordinal) => 5,
                _ when label.EndsWith("FL", StringComparison.Ordinal) => 6,
                _ when label.EndsWith("BR", StringComparison.Ordinal) => 7,
                _ when label.EndsWith("BL", StringComparison.Ordinal) => 8,
                _ => 4
            };
            if (slots[i].x < 4 || label is "Sleeve" or "Saddle" or "Siege" or "Carrier" or "Ram"
                or "Turret" or "Trunnion" or "Gun" || label.StartsWith("Tooth", StringComparison.Ordinal))
                surfaces.Add(bones[i], new Surface());
        }
        int size = reader.ReadInt32();
        var points = new Vector3[size];
        var normals = new Vector3[size];
        var uv = new Vector2[size];
        var parts = new Vector2[size];
        var weights = new BoneWeight[size];
        for (int i = 0; i < size; i++)
        {
            points[i] = ReadPoint(reader);
            normals[i] = ReadPoint(reader);
            uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            weights[i] = new BoneWeight { boneIndex0 = reader.ReadByte(), weight0 = 1 };
            int owner = weights[i].boneIndex0;
            parts[i] = slots[owner];
            rims[owner]?.Add(points[i]);
        }

        // UV와 면 분할로 중복된 정점은 한 번만 남긴다. 허리는 현재 단계에 보이는 실금과 섬유도 접지에 쓴다.
        for (int i = 0; i < bones.Length; i++)
        {
            var rim = rims[i];
            if (rim == null) continue;
            string label = bones[i].name;
            if (label == "FootShell") footRim.AddRange(rim);
            else if (label == "HeadShell") headRim.AddRange(rim);
            else
            {
                string stage = label.Split('.')[1];
                if (stage is "Whole" or "Rest") wholeRim.AddRange(rim);
                if (stage is "Whole" or "First" or "Grain") splitRim.AddRange(rim);
                if (stage is "Break" or "Grain") brokenRim.AddRange(rim);
            }
        }
        waistRim = wholeRim;

        // 내보낼 때 각 정점을 담당 부품의 로컬 공간으로 옮겼다.
        var bind = new Matrix4x4[bones.Length];
        Array.Fill(bind, Matrix4x4.identity);
        var result = new Mesh
        {
            name = "Big Rook", indexFormat = IndexFormat.UInt32, vertices = points,
            normals = normals, uv = uv, uv4 = parts, bindposes = bind, boneWeights = weights,
            subMeshCount = materials.Length
        };
        for (int slot = 0; slot < materials.Length; slot++)
        {
            var indices = new int[reader.ReadInt32()];
            for (int i = 0; i < indices.Length; i++) indices[i] = reader.ReadInt32();
            result.SetTriangles(indices, slot, false);
            for (int i = 0; i < indices.Length; i += 3)
            {
                var owner = bones[weights[indices[i]].boneIndex0];
                if (!surfaces.TryGetValue(owner, out var surface)) continue;
                var a = points[indices[i]];
                var b = points[indices[i + 1]];
                var c = points[indices[i + 2]];
                if (surface.faces.Count == 0) surface.bounds = new Bounds(a, Vector3.zero);
                surface.bounds.Encapsulate(a);
                surface.bounds.Encapsulate(b);
                surface.bounds.Encapsulate(c);
                surface.faces.Add((a, b - a, c - a));
            }
        }
        result.RecalculateBounds();
        return result;
    }

    /// <summary>1페이즈에서 화살과 가장 먼저 만나는 외피나 포의 실제 표면을 찾는다.</summary>
    public Transform ArrowHit(Vector3 start, Vector3 direction, float range, out Vector3 point)
    {
        Transform hit = null;
        foreach (var (bone, surface) in surfaces)
        {
            if (bone.localScale.x <= 0) continue;
            var inverse = bone.worldToLocalMatrix;
            var origin = inverse.MultiplyPoint3x4(start);
            // 방향의 길이를 유지해야 확대된 부품도 월드 거리로 비교할 수 있다.
            var ray = inverse.MultiplyVector(direction);
            if (!surface.bounds.IntersectRay(new Ray(origin, ray), out float near)
                || near > range * ray.magnitude) continue;
            foreach (var (a, ab, ac) in surface.faces)
            {
                var p = Vector3.Cross(ray, ac);
                float det = Vector3.Dot(ab, p);
                if (Abs(det) < .000001f) continue;
                var delta = origin - a;
                float u = Vector3.Dot(delta, p) / det;
                if (u < -.00001f || u > 1.00001f) continue;
                var q = Vector3.Cross(delta, ab);
                float v = Vector3.Dot(ray, q) / det;
                if (v < -.00001f || u + v > 1.00001f) continue;
                float distance = Vector3.Dot(ac, q) / det;
                if (distance < 0 || distance > range) continue;
                range = distance;
                hit = bone;
            }
        }
        point = start + direction * range;
        return hit;
    }

    Clip Source(Motion motion) => clips[motion switch
    {
        Motion.AirBurst => Motion.SplitCannon,
        Motion.Vault or Motion.Claws => Motion.SpiderIdle,
        _ => motion
    }];

    public float Frames(Motion motion) => motion switch
    {
        Motion.BodyCheck => 104,
        Motion.Vault => 111,
        Motion.Claws => 120,
        _ => Source(motion).last
    };

    public void Flash(int part, float strength)
    {
        var glow = Vector4.one * (.33f * strength);
        glow[part] = strength;
        light.SetVector("_PawnFlash", glow);
        skin.SetPropertyBlock(light);
    }

    Vector4 legFlash;

    public void FlashLegs(Vector4 flashes)
    {
        if (legFlash == flashes) return;
        legFlash = flashes;
        light.SetVector("_LegFlash", flashes);
        skin.SetPropertyBlock(light);
    }

    public Transform Part(string name) =>
        active.tracks.TryGetValue(name, out var track) ? track.part : null;

    static void Apply(Transform part, Key from, Key to, float t)
    {
        if (t == 0)
        {
            part.SetLocalPositionAndRotation(from.position, from.rotation);
            part.localScale = from.scale;
            return;
        }
        part.SetLocalPositionAndRotation(Vector3.Lerp(from.position, to.position, t),
            Quaternion.Slerp(from.rotation, to.rotation, t));
        part.localScale = Vector3.Lerp(from.scale, to.scale, t);
    }

    public void Sample(Motion motion, float frame)
    {
        // 대기 자세가 한 키로 고정돼 있고 파손 연출로 바뀌지 않았다면 본을 다시 배치할 필요가 없다.
        if (reuseIdle && motion == current && frame > 0) return;

        if (waistVisible)
        {
            foreach (var panel in waist) panel.piece.localScale = Vector3.zero;
            waistVisible = false;
        }
        // 근접 공격은 구르기 직전의 착지까지만 쓰고, 같은 굽을 짚은 채 제자리로 일어난다.
        if (motion == Motion.BodyCheck)
        {
            if (frame > 72) frame = SmoothStep(62, 33, InverseLerp(72, Frames(motion), frame));
            motion = Motion.SideRoll;
        }
        if (released.Count > 0) released.Clear();
        if (active == null || current != motion)
        {
            if (active != null)
                foreach (var track in active.tracks.Values) track.part.localScale = Vector3.zero;
            if (current is Motion.Rampage or Motion.Scatter) skin.localBounds = BattleBounds;
            // 판 끝에서 갈라져 반대쪽 모서리로 굴러가도 세 조각을 함께 그린다.
            if (motion == Motion.Scatter) skin.localBounds = new Bounds(Vector3.up * 9, new Vector3(150, 34, 150));
            current = motion;
            active = Source(motion);
        }

        reuseIdle = active.constant && motion is (Motion.Idle or Motion.SpiderIdle);
        frame = Clamp(frame, 0, active.last);
        int start = FloorToInt(frame);
        int end = Min(active.last, start + 1);
        foreach (var (part, keys) in active.tracks.Values)
        {
            if (keys.Length == 1) Apply(part, keys[0], keys[0], 0);
            else Apply(part, keys[start], keys[end], frame - start);
        }
        if (motion == Motion.AirBurst) AimAirBurst(frame);
        // 폭주 원본은 120m를 달린다. 화면 밖 판정도 같은 중심을 따라가게 한다.
        if (motion == Motion.Rampage)
            skin.localBounds = new Bounds(Part("Root").localPosition + Vector3.up * 6, new Vector3(24, 28, 24));
    }

    /// <summary>원본의 포신 전개와 후퇴를 유지하며 공중 산탄의 조준각과 발사 반동을 적용한다.</summary>
    void AimAirBurst(float frame)
    {
        // 기본 거리에서 산탄이 체력 바 아래로 보이도록 수평선 위 32도까지 숙인다.
        float tilt = SmoothStep(0, 58, InverseLerp(51, 70, frame)) - SmoothStep(0, 58, InverseLerp(143, 158, frame));
        float kick = SmoothStep(0, 5, InverseLerp(111, 116, frame)) - SmoothStep(0, 5, InverseLerp(116, 130, frame));
        var mount = Part("Siege");
        var aim = Quaternion.AngleAxis(tilt - kick, Vector3.right);
        var turn = aim * Quaternion.Inverse(mount.localRotation);
        mount.localRotation = aim;
        Rotate(Part("Carrier"));
        Rotate(Part("Ram"));
        Rotate(Part("Bore"));

        void Rotate(Transform part)
        {
            var offset = part.localPosition - mount.localPosition;
            part.SetLocalPositionAndRotation(mount.localPosition + turn * offset, turn * part.localRotation);
        }
    }

    /// <summary>삼단 분리의 지정한 조각과 외피를 같은 월드 중심과 회전으로 옮긴다.</summary>
    public void SetRollPose(int index, Vector3 center, Quaternion rotation)
    {
        var origin = center - rotation * Vector3.up * (RollCenters[index] * model.lossyScale.y);
        foreach (var (name, track) in active.tracks)
        {
            if (name == "Root") continue;
            int group = name switch
            {
                "Base" or "FootShell" => 0,
                "Visor" or "HeadShell" => 2,
                _ => 1
            };
            if (group == index) track.part.SetPositionAndRotation(origin, rotation);
        }
    }

    /// <summary>현재 회전에서 가장 낮은 렌더 정점이 바닥에 닿는 구름 중심의 월드 높이를 구한다.</summary>
    public float RollHeight(int index, Quaternion rotation)
    {
        var rim = index == 0 ? footRim : index == 1 ? waistRim : headRim;
        var down = Quaternion.Inverse(rotation) * Vector3.down;
        float reach = float.NegativeInfinity;
        foreach (var p in rim) reach = Max(reach, Vector3.Dot(down, p));
        return (reach - down.y * RollCenters[index]) * model.lossyScale.y;
    }

    /// <summary>받침과 포구의 경로를 유지하며 남은 강도에 맞는 허리로 교체한다.</summary>
    public void Waist(float integrity, float flash)
    {
        // 그로기 중에는 원본에 들어 있는 균열과 복구 시점을 그대로 재생한다.
        if (current == Motion.Fracture) return;
        waistVisible = true;
        bool cracked = integrity <= 2f / 3;
        bool broken = integrity <= 1f / 3;
        waistRim = broken ? brokenRim : cracked ? splitRim : wholeRim;
        var neck = Part("Crown");
        var left = Part("Crown.L");
        var right = Part("Crown.R");
        if (left)
        {
            left.localScale = right.localScale = Vector3.zero;
        }
        else left = right = neck;

        // 도약 첫 자세의 파단 변환을 기준으로 피격 때 윗부분이 더 크게 꺾인다.
        // 뒤집혀 걷거나 구를 때는 머리가 바닥을 뚫지 않도록 접지 자세를 우선한다.
        float bend = broken ? .68f + .32f * (1 - integrity * 3) + .92f * Clamp01(flash) : 0;
        bend *= current == Motion.Scatter ? 0 : SmoothStep(0, 1, InverseLerp(.45f, .94f, neck.up.y));
        var turn = Quaternion.SlerpUnclamped(Quaternion.identity, hinge.rotation, bend);
        var offset = hinge.position * bend;

        foreach (var (piece, stage, high, side) in waist)
        {
            bool visible = stage switch
            {
                "Whole" => !broken,
                "Rest" => !cracked,
                "First" => cracked && !broken,
                "Grain" => cracked,
                "Break" => broken,
                _ => false
            };
            piece.localScale = visible ? Vector3.one : Vector3.zero;
            if (!visible) continue;
            var anchor = side ? left : right;
            var pos = anchor.localPosition;
            var rot = anchor.localRotation;
            if (high)
            {
                pos += rot * offset;
                rot *= turn;
            }
            piece.SetLocalPositionAndRotation(pos, rot);
        }

        if (bend <= 0) return;
        reuseIdle = false;
        // 개방된 좌우 성가퀴는 각자의 허리에 붙이고 이미 발사된 포탄과 협공 성벽은 건드리지 않는다.
        void Lean(string name, Transform anchor)
        {
            var part = Part(name);
            if (!part) return;
            var rotation = anchor.localRotation;
            var delta = rotation * turn * Quaternion.Inverse(rotation);
            var pivot = anchor.localPosition;
            Pose(part, delta, pivot - delta * pivot + rotation * offset);
        }

        Lean("Visor", neck);
        Lean("HeadShell", neck);
        Lean("Visor.L", left);
        Lean("Visor.R", right);
        Lean("Mirror.L", left);
        Lean("Mirror.R", right);
        Lean("Hatch.L", left);
        Lean("Hatch.R", right);
        if (current == Motion.Pincer)
        {
            var cap = Part("Cap");
            var center = cap.localPosition;
            Lean("Cap", neck);
            foreach (var (name, track) in active.tracks)
                if (name.StartsWith("Tooth", StringComparison.Ordinal) && (track.part.localPosition - center).sqrMagnitude < 9)
                    Lean(name, neck);
        }
    }

    public Vector3 BodyEnd => Part("Crown").TransformPoint(Vector3.up * 1.2f);

    /// <summary>발끝은 지면에 둔 채 몸통을 낮추고 네 무릎으로 하중을 받는다.</summary>
    public void Crouch(float depth, Vector3 toward = default, float advance = 0)
    {
        reuseIdle = false;
        var center = Part("Spider").localPosition;
        var turn = Quaternion.identity;
        if (toward != Vector3.zero)
            turn = Quaternion.AngleAxis(depth * 10, Vector3.Cross(Vector3.up, toward));
        var shift = center - turn * center + (Vector3.forward * advance - Vector3.up * depth) / model.lossyScale.y;
        BraceLegs(turn, shift);
        foreach (var (part, _) in active.tracks.Values)
            if (!legParts.Contains(part)) Pose(part, turn, shift);
    }

    /// <summary>파손된 다리를 걷어 올리고 남은 세 발로 몸을 받아 한쪽으로 기운 자세를 유지한다.</summary>
    public void Stumble(int index, float seconds)
    {
        float Ease(float from, float to) => SmoothStep(0, 1, InverseLerp(from, to, seconds));
        var leg = legs[index];
        var toward = Vector3.Lerp(leg.tip[4].localPosition, leg.ankle.localPosition, .56f);
        toward.y = 0;

        // 발목이 끊긴 뒤 몸이 가속해 내려앉고, 나머지 세 무릎이 한 번에 하중을 받는다.
        float fall = InverseLerp(.045f, .285f, seconds);
        float depth = 2.46f * fall * fall - 1.62f * Ease(.33f, .8f);
        Crouch(depth, toward);

        float kick = Ease(0, .1f) - Ease(.19f, .52f);
        if (kick > 0) SwingClaw(index, Sign(toward.x * toward.z) * 10 * kick, 9 * kick);
    }

    /// <summary>파손된 두 발을 걷어 올리고, 버티는 두 발에 하중이 걸린 뒤 굽부터 판에 부딪치게 한다.</summary>
    public void Buckle(int first, int second, Vector3 toward, float t, out float impact)
    {
        float Ease(float start, float end) => SmoothStep(0, 1, InverseLerp(start, end, t));
        bool rear = first >= 2 && second >= 2;
        bool front = first < 2 && second < 2;
        bool diagonal = first + second == 3;
        impact = front ? .24f : rear ? .38f : diagonal ? .34f : .3f;
        float drop = InverseLerp(rear ? .14f : .045f, impact, t);
        drop *= drop;
        float tuck = Ease(.41f, .62f);
        Sample(Motion.RearUp, Lerp(178, 132, drop) * (1 - tuck));

        var foot = legs[first].ankle.localPosition;
        var lean = Vector3.ProjectOnPlane(foot, Vector3.up).normalized;
        var side = Vector3.Cross(Vector3.up, toward);
        float change = Ease(0, impact);
        float recoil = Ease(impact, .57f);
        float tilt = Lerp(8.4f, front ? 30 : rear ? 22 : 26, change);
        float yaw = 0, lift = 0, slide = 0;
        if (rear)
        {
            // 뒷발이 꺾이면 앞발로 몸을 한 번 떠받친 뒤 뒤로 젖혀진다.
            lift = .94f * (Ease(0, .14f) - Ease(.14f, impact));
            tilt -= 12 * lift;
        }
        else if (diagonal)
        {
            // 대각선 두 발로 버티다가 두 번째로 부러진 모서리 쪽으로 비틀린다.
            yaw = Sign(toward.x * toward.z) * 37 * (Ease(0, .24f) - Ease(.3f, .6f));
            slide = yaw * .028f;
        }
        else if (!front)
        {
            // 한쪽 두 발을 잃으면 살아 있는 쪽을 밀어 옆으로 미끄러진다.
            slide = Sign(lean.z * toward.x) * 1.42f * (Ease(0, .24f) - Ease(.26f, .58f));
        }

        // 지지 발이 풀리면 접힌 룩의 옆구르기 착지 자세로 이어진다.
        tilt = Lerp(tilt, 15.3f, recoil);
        // 대각선 파손은 몸을 한 번 세웠다가 반대편으로 기울인다.
        var axis = Vector3.Lerp(lean, toward, change);
        if (diagonal) tilt *= axis.magnitude;
        var turn = Quaternion.AngleAxis(tilt, Vector3.Cross(Vector3.up, axis))
            * Quaternion.Euler(0, yaw, 0) * Quaternion.Inverse(Part("Base").localRotation);
        float edge = 3.7f * model.lossyScale.y;
        float height = Max(2.93f * (1 - drop) + lift, edge * Sin(tilt * Deg2Rad));
        var offset = Vector3.Lerp(-lean * .69f, toward * (edge * (1 - Cos(tilt * Deg2Rad))), change);
        var shift = (offset + side * slide + Vector3.up * height) / model.lossyScale.y
            - turn * Part("Base").localPosition;

        for (int i = 0; i < legs.Count; i++)
        {
            var leg = legs[i];
            var ankle = leg.ankle.localPosition;
            bool broken = i == first || i == second;
            float free = broken ? Ease(.04f, .2f) : Ease(impact, .43f);
            var goal = Vector3.Lerp(ankle, turn * ankle + shift, free);
            var twist = Quaternion.Slerp(Quaternion.identity, turn, free);
            // 발끝이 판에 닿으면 그 높이에서 무릎을 더 접는다.
            var toe = goal + twist * (leg.tip[4].localPosition - ankle);
            goal.y += broken ? Max(0, .32f - goal.y) : Max(0, .18f - toe.y);
            FitKnee(i, turn * leg.hip.localPosition + shift, goal);
            foreach (var part in leg.tip) Pose(part, twist, goal - twist * ankle);
        }
        foreach (var (part, _) in active.tracks.Values)
            if (!legParts.Contains(part)) Pose(part, turn, shift);
    }

    struct BrokenFoot
    {
        public Vector3 joint, axis, outward, center;
        public float time, flight;
    }

    readonly BrokenFoot[] brokenFeet = new BrokenFoot[4];
    public Vector3 BreakPoint(int index) => brokenFeet[index].joint;

    /// <summary>발목이 끊어지는 순간의 방향을 보존하고 파편이 튈 관절 위치를 반환한다.</summary>
    public Vector3 SnapFoot(int index)
    {
        var hub = Part("Hub");
        var limb = hub ? weaponFeet[index] : legs[index].tip;
        var ankle = limb[0].position;
        brokenFeet[index] = new BrokenFoot
        {
            joint = ankle,
            axis = (limb[^1].position - ankle).normalized,
            outward = Vector3.ProjectOnPlane(ankle - (hub ? hub : Part("Spider")).position, Vector3.up).normalized
        };
        return ankle;
    }

    /// <summary>발목 아래 한 마디를 꺾어 떼고, 월드 공간에서 낙하한 뒤 체스판에 남긴다.</summary>
    public bool DropFoot(int index, float dt)
    {
        reuseIdle = false;
        // 보행과 급제동은 세 조각짜리 발을 숨기고, 투척 자세의 통짜 부품을 낙하에 공용한다.
        var tip = legs[index].tip;
        for (int i = 1; i < tip.Length; i++) tip[i].localScale = Vector3.zero;
        foreach (var part in brakeFeet[index]) part.localScale = Vector3.zero;
        var pieces = weaponFeet[index];
        ref var foot = ref brokenFeet[index];
        const float snap = .085f, ground = .16f;
        float half = 2.62f * model.lossyScale.y;
        float t = (foot.time += dt) - snap;
        var axis = Vector3.Slerp(foot.axis, foot.outward, .55f * SmoothStep(0, 1, foot.time / snap));
        if (t < 0 || foot.flight == 0)
        {
            var ankle = Part("Hub") ? pieces[0] : tip[0];
            foot.center = ankle.position + axis * half;
            foot.center.y = Max(foot.center.y, ground + half * Abs(axis.y));
            if (t >= 0) foot.flight = Max(.1f, Sqrt((foot.center.y - ground) / 16));
        }

        var center = foot.center;
        if (t >= 0)
        {
            float u = Clamp01(t / foot.flight);
            float bounce = Clamp01((t - foot.flight) / .22f);
            var side = Vector3.Cross(Vector3.up, foot.outward) * (index % 2 == 0 ? 1 : -1);
            axis = Vector3.Slerp(axis, (foot.outward + side * .85f).normalized, u);
            center += (foot.outward * 1.65f + side * .65f) * (u + .2f * bounce);
            center.y = Max(ground + half * Abs(axis.y), center.y - 16 * t * t) + .17f * Sin(PI * bounce);
        }

        pieces[1].SetPositionAndRotation(center - axis * half, Quaternion.FromToRotation(Vector3.up, axis));
        pieces[2].SetPositionAndRotation(center + axis * half, Quaternion.FromToRotation(Vector3.down, axis));
        pieces[1].localScale = pieces[2].localScale = Vector3.one;
        return t >= foot.flight && t - dt < foot.flight;
    }

    public void ClearBrokenFeet()
    {
        FlashLegs(Vector4.zero);
        foreach (var limb in weaponFeet) limb[1].localScale = limb[2].localScale = Vector3.zero;
    }

    /// <summary>알 뒤로 자리를 옮길 때 대각선으로 두 발씩 디디고 나머지 발은 지면에 고정한다.</summary>
    public void StepBehind(Vector3 from, Quaternion start, Vector3 to, Quaternion end, float progress)
    {
        float stride = Vector3.Distance(from, to) + Quaternion.Angle(start, end) * .11f;
        float beats = stride > 11 ? 8 : stride > 5 ? 6 : 4;
        for (int i = 0; i < 4; i++)
        {
            float phase = i is 0 or 3 ? 0 : 1;
            float step = Floor((progress * beats - phase) / 2) * 2 + phase;
            float u = Clamp01(progress * beats - step);
            float begin = step <= 1 ? 0 : step >= beats ? 1 : (step - .5f) / beats;
            float finish = step < 0 ? 0 : step >= beats - 2 ? 1 : (step + 1.5f) / beats;
            float t = SmoothStep(0, 1, Lerp(begin, finish, SmoothStep(0, 1, u)));
            var facing = Quaternion.Slerp(start, end, t);
            var goal = Vector3.Lerp(from, to, t) + facing * (cueLegs[i].rest * model.lossyScale.y);
            goal.y += Sin(PI * u) * Min(1.46f, stride * .27f);
            FitWeaponFoot(i, goal, facing * Quaternion.Inverse(model.rotation));
        }
    }

    // 회전축인 발은 바닥에 남기고 룩이 낮게 휘둘러지도록 지지 다리만 접는다.
    public void BracePivot(int i, float drop) =>
        FitWeaponFoot(i, weaponFeet[i][0].position + Vector3.up * drop, Quaternion.identity);

    void FitWeaponFoot(int i, Vector3 goal, Quaternion turn)
    {
        var (thigh, knee, shin, _) = cueLegs[i];
        var foot = weaponFeet[i];
        var ankle = foot[0].position;
        var hip = thigh.position;
        var previous = knee.position;
        var joint = Joint(hip, previous, goal, (previous - hip).sqrMagnitude, (previous - ankle).sqrMagnitude);
        var swing = Quaternion.FromToRotation(previous - hip, joint - hip);
        var fold = Quaternion.FromToRotation(previous - ankle, joint - goal);
        thigh.rotation = swing * thigh.rotation;
        knee.SetPositionAndRotation(joint, swing * knee.rotation);
        shin.SetPositionAndRotation(joint + fold * (shin.position - previous), fold * shin.rotation);
        foreach (var part in foot)
            part.SetPositionAndRotation(goal + turn * (part.position - ankle), turn * part.rotation);
    }

    public Vector3 ClawPoint(int index, float angle)
    {
        var leg = legs[index];
        var pivot = leg.hip.position;
        return pivot + Quaternion.Euler(0, angle, 0) * (leg.tip[4].position - pivot);
    }

    /// <summary>앞다리의 세 마디를 어깨에서 함께 돌려 발톱이 호를 그리도록 한다.</summary>
    public void SwingClaw(int index, float angle, float lift)
    {
        var leg = legs[index];
        var pivot = leg.hip.localPosition;
        var axis = Vector3.Cross(Vector3.down, leg.tip[4].localPosition - pivot);
        var turn = Quaternion.Euler(0, angle, 0) * Quaternion.AngleAxis(lift, axis);
        var offset = pivot - turn * pivot;
        foreach (var part in leg.thigh) Pose(part, turn, offset);
        foreach (var part in leg.shin) Pose(part, turn, offset);
        foreach (var part in leg.tip) Pose(part, turn, offset);
    }

    static void Pose(Transform part, Quaternion rotation, Vector3 offset) =>
        part.SetLocalPositionAndRotation(rotation * part.localPosition + offset, rotation * part.localRotation);

    /// <summary>원본의 발 높이와 마디 길이를 유지하며 착지할 수평 위치에 다리를 맞춘다.</summary>
    public void PlantFoot(int index, Vector3 target, float weight)
    {
        var leg = legs[index];
        var foot = leg.tip[4];
        var hip = leg.hip.localPosition;
        var knee = leg.knee.localPosition;
        var ankle = leg.ankle.localPosition;
        var toe = foot.localPosition;
        var goal = Vector3.Lerp(toe, model.InverseTransformPoint(target), weight);
        goal.y = toe.y;

        // 발목을 평행이동할 수 없을 만큼 접히거나 펼쳐지면 마지막 마디도 발끝을 축으로 돌린다.
        var end = ankle + (goal - toe);
        float upper = Vector3.Distance(hip, knee);
        float lower = Vector3.Distance(knee, ankle);
        float span = Vector3.Distance(hip, end);
        float reach = Clamp(span, Abs(upper - lower) + .05f, upper + lower - .05f);
        if (reach != span)
            end = Joint(hip, end, goal, reach * reach, (toe - ankle).sqrMagnitude);

        FitKnee(index, hip, end);
        var turn = Quaternion.FromToRotation(ankle - toe, end - goal);
        foreach (var part in leg.tip)
            if (part != foot) Pose(part, turn, goal - turn * toe);
        foot.localPosition = goal;
    }

    void BraceLegs(Quaternion turn, Vector3 shift)
    {
        for (int i = 0; i < legs.Count; i++)
            FitKnee(i, turn * legs[i].hip.localPosition + shift, legs[i].ankle.localPosition);
    }

    void FitKnee(int index, Vector3 moved, Vector3 end)
    {
        var leg = legs[index];
        var hip = leg.hip.localPosition;
        var knee = leg.knee.localPosition;
        var ankle = leg.ankle.localPosition;
        var joint = Joint(moved, knee, end, (knee - hip).sqrMagnitude, (knee - ankle).sqrMagnitude);
        var lift = Quaternion.FromToRotation(knee - hip, joint - moved);
        var fold = Quaternion.FromToRotation(ankle - knee, end - joint);
        foreach (var part in leg.thigh) Pose(part, lift, moved - lift * hip);
        foreach (var part in leg.shin) Pose(part, fold, end - fold * ankle);
    }

    // 양 끝의 위치와 원래 굽힌 방향으로, 길이가 정해진 두 마디의 접점을 구한다.
    static Vector3 Joint(Vector3 start, Vector3 pole, Vector3 end, float upperSq, float lowerSq)
    {
        var axis = end - start;
        float along = (upperSq - lowerSq + axis.sqrMagnitude) / (2 * axis.magnitude);
        var bend = Vector3.ProjectOnPlane(pole - start, axis).normalized;
        return start + axis.normalized * along + bend * Sqrt(Max(0, upperSq - along * along));
    }

    /// <summary>분리된 기물과 균형을 잃은 룩을 현재 위치에서 대기 자세로 돌린다.</summary>
    public void Recover(float t, Vector3 origin)
    {
        var turn = current == Motion.Brake ? Quaternion.Euler(0, -90, 0) : Quaternion.identity;
        float u = SmoothStep(0, 1, t);
        // 재조준으로 달라진 실제 착지점에서 회수를 시작한다.
        if (released.Count == 0)
        {
            foreach (var (part, _) in active.tracks.Values)
                released.Add(part, new Key
                {
                    position = part.localPosition,
                    rotation = part.localRotation,
                    scale = part.localScale
                });
        }
        var center = model.InverseTransformPoint(origin);
        center.y = 0;
        foreach (var (name, track) in active.tracks)
        {
            var (part, keys) = track;
            var from = released[part];
            var to = keys[0];
            if (current == Motion.Toss && (name == "Cap" || name.StartsWith("Tooth", StringComparison.Ordinal)))
            {
                // 투척 첫 프레임의 머리는 이미 회전했으므로 대기 자세의 방향까지 되돌린다.
                to.position = Quaternion.Inverse(to.rotation) * to.position;
                to.rotation = Quaternion.identity;
            }
            to.position = center + turn * to.position;
            to.rotation = turn * to.rotation;
            if (current == Motion.Billiards && name.StartsWith("Shot", StringComparison.Ordinal))
            {
                to.position = from.position;
                to.scale = Vector3.zero;
            }
            Apply(part, from, to, u);
            if (current is Motion.Rollers or Motion.Toss or Motion.Pincer && (from.position - to.position).sqrMagnitude > 9)
                part.localPosition += Vector3.up * (Sin(PI * u) * 4);
        }
    }

    public void Dispose()
    {
        UnityEngine.Object.Destroy(mesh);
        if (model) UnityEngine.Object.Destroy(model.gameObject);
        for (int i = 0; i < 6; i++) UnityEngine.Object.Destroy(materials[i]);
    }
}
