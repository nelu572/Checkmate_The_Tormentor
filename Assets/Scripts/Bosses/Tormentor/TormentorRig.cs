using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>거신병의 FBX 클립과 실제 피격 부위를 연결하는 리그이다.</summary>
public sealed class TormentorRig : MonoBehaviour
{
    public enum Motion
    {
        Idle, Walk, Slam, Sweep, Stomp, Jump, Dash, DashBrake, PhaseRoar, RageIdle,
        Combo, ArmClub, PawnOrbit, KingDrop, StompBarrage, Stagger, StaggerRecover,
        BreakFront, BreakLeft, BreakRight, BreakFrontLRearR, BreakFrontRRearL, BreakBrace,
        WakeHammer, WakeSweepL, WakeSweepR, WakeVaultL, WakeVaultR, WakeBrace
    }

    public const float Fps = 60;
    const string Asset = "Models/Tormentor_Rig_v10";
    readonly Dictionary<Motion, AnimationClip> clips = new();
    GameObject model;
    Transform root;
    Transform[] bones;
    Pose[] poses;
    Motion previous;
    float blendStart;
    bool fallen, blending;
    SkinnedMeshRenderer skin;
    readonly Transform[] footSurfaces = new Transform[4];
    readonly MeshRenderer[] footShadows = new MeshRenderer[4];
    ContactShadows shadows;
    MaterialPropertyBlock wear;
    Vector4 damage, flashes;
    bool lit;

    // 배열 순서는 앞 오른발, 앞 왼발, 뒤 오른발, 뒤 왼발이다.
    public Transform[] Feet { get; private set; }
    internal Transform[] Bones => bones;
    public Transform LeftHand { get; private set; }
    public Transform RightHand { get; private set; }
    public Transform Head { get; private set; }
    public Vector3 LandingCenter { get; private set; }

    void LoadClips(string asset)
    {
        foreach (var clip in Resources.LoadAll<AnimationClip>(asset))
        {
            string name = clip.name.Substring(clip.name.LastIndexOf('|') + 1);
            if (System.Enum.TryParse(name, out Motion motion)) clips[motion] = clip;
        }
    }

    public void SetStagger(Motion fall, Motion rise)
    {
        clips[Motion.Stagger] = clips[fall];
        clips[Motion.StaggerRecover] = clips[rise];
    }

    public void Build()
    {
        model = Forge.CreateAnimatedModel(Asset, transform);
        LoadClips(Asset);
        LoadClips("Models/TormentorWake");

        skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
        root = skin.rootBone;
        bones = root.GetComponentsInChildren<Transform>();
        poses = new Pose[bones.Length];
        Transform Bone(string name) => System.Array.Find(bones, bone => bone.name == name);
        Feet = new[] { Bone("Foot.Front.R"), Bone("Foot.Front.L"), Bone("Foot.Rear.R"), Bone("Foot.Rear.L") };
        LeftHand = Bone("Forearm.L");
        RightHand = Bone("Forearm.R");
        Head = Bone("King");
        MarkTargets();

        // 회전하는 폰과 공중으로 솟는 킹도 기본 자세의 경계 밖에서 그려지도록 한다.
        skin.localBounds = new Bounds(new Vector3(0, 0, 9), new Vector3(34, 34, 30));
        var wood = new[] { "A86838", "D99553", "FFDBA2", "BE7B41", "EAB67E", "422622" };
        var materials = new Material[wood.Length];
        for (int i = 0; i < wood.Length; i++)
        {
            materials[i] = ChessWood.Material(wood[i], i == 5 ? .1f : .52f);
            materials[i].SetFloat("_UseUV", 1);
        }
        skin.sharedMaterials = materials;
        BuildShadows();
    }

    /// <summary>원본 메시를 보존하면서 각 폰의 균열과 킹의 약점이 붙을 정점을 표시한다.</summary>
    void MarkTargets()
    {
        var shell = Instantiate(skin.sharedMesh);
        var joints = skin.bones;
        var owners = System.Array.ConvertAll(joints, bone => System.Array.IndexOf(Feet, bone));
        var bind = shell.bindposes;
        var weights = shell.boneWeights;
        var vertices = shell.vertices;
        // 첫 값이 1~4면 폰의 로컬 좌표, -1이면 왕관의 발광 강도다.
        var targets = new Vector4[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            int bone = weights[i].boneIndex0;
            int index = owners[bone];
            var p = bind[bone].MultiplyPoint3x4(vertices[i]);
            if (index >= 0) targets[i] = new Vector4(index + 1, p.x, p.y, p.z);
            else if (joints[bone] == Head) targets[i] = new Vector4(-1, InverseLerp(3.1f, 3.7f, p.y), 0, 0);
            else if (joints[bone].parent == Head) targets[i] = new Vector4(-1, 1, 0, 0);
        }
        shell.SetUVs(3, targets);
        skin.sharedMesh = shell;

        // 각 폰은 한 본에만 묶여 있다. 렌더링용 자식만 접으면 본과 피격 위치는 계속 움직인다.
        for (int i = 0; i < Feet.Length; i++)
        {
            footSurfaces[i] = Forge.Group(Feet[i], "Pawn surface", Vector3.zero);
            joints[System.Array.IndexOf(joints, Feet[i])] = footSurfaces[i];
        }
        skin.bones = joints;
        wear = new MaterialPropertyBlock();
    }

    public void LightCrown(bool open)
    {
        if (lit == open) return;
        lit = open;
        wear.SetFloat("_CrownLight", open ? 1 : 0);
        skin.SetPropertyBlock(wear);
    }

    /// <summary>피격된 폰의 균열과 섬광을 갱신하고, 파괴와 복구 때만 표면과 그림자를 함께 바꾼다.</summary>
    public void PawnState(int index, float integrity, float flash)
    {
        float loss = 1 - Clamp01(integrity);
        if (damage[index] == loss && flashes[index] == flash) return;
        bool wasBroken = damage[index] == 1;
        damage[index] = loss;
        flashes[index] = flash;
        wear.SetVector("_PawnDamage", damage);
        wear.SetVector("_PawnFlash", flashes);
        skin.SetPropertyBlock(wear);

        bool broken = loss == 1;
        if (wasBroken == broken) return;
        footShadows[index].enabled = !broken;
        footSurfaces[index].localScale = broken ? Vector3.zero : Vector3.one;
    }

    void BuildShadows()
    {
        shadows = new ContactShadows();
        for (int i = 0; i < Feet.Length; i++)
            footShadows[i] = shadows.Add(Feet[i], 3.06f, 2.15f);
        shadows.Add(LeftHand, 3.45f, 1.65f);
        shadows.Add(RightHand, 3.45f, 1.65f);
        shadows.Add(Head, .34f, 2.6f);
    }

    void OnDestroy() => shadows?.Dispose();

    public float Frames(Motion motion) => Round(clips[motion].length * Fps);

    /// <summary>원본 자세에서 팔 길이를 유지하며 팔꿈치를 바깥쪽으로 접고 폰의 머리를 목표에 맞춘다.</summary>
    public Vector3 AimPiece(Motion motion, Vector3 target, float weight)
    {
        if (motion == Motion.PawnOrbit)
        {
            var pawn = Feet[0];
            var center = pawn.TransformPoint(Vector3.up * 1.2f);
            pawn.position += (target - center) * weight;
            return pawn.TransformPoint(Vector3.up * 1.2f);
        }

        // 뽑힌 왼팔은 오른손에 잡힌 어깨 쪽 끝을 축으로 회전한다.
        Transform hand = motion == Motion.Sweep ? RightHand : LeftHand;
        Transform arm = hand.parent;
        Vector3 shoulder = arm.position;
        float upper = Vector3.Distance(shoulder, hand.position);
        const float lower = 3.04f;
        Vector3 tip = hand.TransformPoint(Vector3.up * lower);
        Vector3 reach = Vector3.Lerp(tip, target, weight) - shoulder;
        float length = Clamp(reach.magnitude, Abs(upper - lower) + .01f, upper + lower - .01f);
        var axis = reach.normalized;
        float along = (upper * upper + length * length - lower * lower) / (2 * length);
        float height = Sqrt(Max(0, upper * upper - along * along));
        var side = transform.right * (motion == Motion.Combo ? -1 : 1);
        var bend = Vector3.ProjectOnPlane(side + Vector3.up * .38f - transform.forward * .3f, axis).normalized;
        Vector3 elbow = axis * along + bend * height;
        var rotate = Quaternion.FromToRotation(hand.position - shoulder, elbow);
        arm.rotation = Quaternion.Slerp(Quaternion.identity, rotate, weight) * arm.rotation;
        var turn = Quaternion.FromToRotation(hand.up, shoulder + axis * length - hand.position);
        hand.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * hand.rotation;
        return hand.TransformPoint(Vector3.up * lower);
    }

    /// <summary>판정과 같은 시각의 자세를 적용하고 돌진의 전진 거리를 본에서 분리한다.</summary>
    public float Sample(Motion motion, float frame, bool snap = false)
    {
        fallen = false;
        if (snap) blending = false;
        else if (motion != previous)
        {
            blending = true;
            blendStart = frame;
            for (int i = 1; i < bones.Length; i++)
                poses[i] = new Pose(bones[i].localPosition, bones[i].localRotation);
        }

        previous = motion;
        clips[motion].SampleAnimation(model, frame / Fps);
        float distance = transform.InverseTransformPoint(root.position).z;
        root.localPosition = Vector3.zero;

        if (blending)
        {
            float weight = SmoothStep(0, 1, (frame - blendStart) / (motion == Motion.PhaseRoar ? 26 : 9));
            blending = weight < 1;
            for (int i = 1; i < bones.Length; i++)
            {
                var bone = bones[i];
                bone.SetLocalPositionAndRotation(Vector3.Lerp(poses[i].position, bone.localPosition, weight),
                    Quaternion.Slerp(poses[i].rotation, bone.localRotation, weight));
            }
        }
        return distance;
    }

    /// <summary>마지막 전투 자세에서 각 기물을 분리하고 판 안쪽에 킹이 보이도록 쓰러뜨린다.</summary>
    public void Scatter(float elapsed)
    {
        if (!fallen)
        {
            fallen = true;
            var p = transform.position;
            LandingCenter = new Vector3(Clamp(p.x, -16, 16), 0, Clamp(p.z, -16, 16));
            for (int i = 1; i < bones.Length; i++)
                poses[i] = new Pose(bones[i].position, bones[i].rotation);
        }
        // 부모부터 월드 좌표를 적용하고 십자가는 킹과 함께 움직인다.
        for (int i = 1; i < bones.Length; i++)
        {
            Transform bone = bones[i];
            if (bone.parent == Head) continue;
            var start = poses[i];
            bool king = bone == Head;
            float spin = 137.5f * i;
            Vector3 radial = Quaternion.Euler(0, spin, 0) * Vector3.forward;
            Vector3 target = LandingCenter + transform.rotation * (king ? new Vector3(-1,0,5)
                : radial * (i % 2 == 0 ? 6.4f : 3.1f));
            var final = transform.rotation * Quaternion.Euler(0, king ? 75 : spin + 85, 0)
                * Quaternion.Euler(90, 0, 0);
            float radius = king ? 1.48f : bone.name.StartsWith("Strut") ? .68f :
                bone.name.StartsWith("Foot") || bone.name == "Chest" ? 1.13f : .97f;
            float center = king ? 2.35f : bone.name == "Pelvis" ? 0 : 1.54f;
            float time = .46f + .045f * start.position.y;
            float t = Clamp01(elapsed / time);
            Vector3 pos = Vector3.Lerp(start.position, target - final * Vector3.up * center, SmoothStep(0, 1, t));
            float bounce = Max(0, elapsed - time);
            pos.y = Lerp(start.position.y, radius, t*t) + Abs(Sin(16 * bounce)) * Exp(-6 * bounce);
            bone.SetPositionAndRotation(pos, Quaternion.Slerp(start.rotation, final, t));
        }
    }
}

/// <summary>한 보스의 발과 기물에 공통 메시와 재질로 접지 그림자를 만든다.</summary>
internal sealed class ContactShadows : System.IDisposable
{
    readonly Material shade = new(Resources.Load<Shader>("Shaders/ContactShadow"));
    readonly Mesh plane = new()
    {
        name = "Contact",
        vertices = new Vector3[] { new(-1, 0, -1), new(-1, 0, 1), new(1, 0, 1), new(1, 0, -1) },
        triangles = new[] { 0, 1, 2, 0, 2, 3 }
    };

    public MeshRenderer Add(Transform part, float y, float radius)
    {
        var shadow = Forge.Group(part, "Contact", Vector3.up * y);
        shadow.localScale = Vector3.one * radius;
        shadow.gameObject.AddComponent<MeshFilter>().sharedMesh = plane;
        var renderer = shadow.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = shade;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return renderer;
    }

    public void Dispose()
    {
        Object.Destroy(plane);
        Object.Destroy(shade);
    }
}
