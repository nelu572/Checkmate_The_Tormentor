using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>오메가체스트론의 합체형과 분리된 두 기체의 기물, 무장, 동작을 연결하는 리그이다.</summary>
internal sealed class OmegaRig
{
    const float Fps = 60;
    readonly GameObject model;
    readonly SkinnedMeshRenderer skin;
    readonly Dictionary<string, AnimationClip> clips = new();
    readonly Dictionary<string, Transform> joints = new();
    readonly Transform[] bones;
    Transform[] barrels;
    readonly Pose[] poses;
    readonly Bounds[] pieces;
    readonly MaterialPropertyBlock wear = new();
    Vector4 damage, flashes;
    string previous;
    float blendStart;
    bool blending, fallen, lit;

    public OmegaRig(Transform parent, string asset)
    {
        string path = "Models/" + asset;
        model = Forge.CreateAnimatedModel(path, parent);
        foreach (var clip in Resources.LoadAll<AnimationClip>(path))
        {
            string name = clip.name.Substring(clip.name.LastIndexOf('|') + 1);
            clips[name.Substring(name.IndexOf('_') + 1)] = clip;
        }

        skin = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
        var root = System.Array.Find(model.GetComponentsInChildren<Transform>(true), t => t.name == "Root");
        bones = root.GetComponentsInChildren<Transform>(true);
        poses = new Pose[bones.Length];
        pieces = new Bounds[bones.Length];
        foreach (var bone in bones) joints.Add(bone.name, bone);

        // Unity는 각 FBX에서 처음 나타나는 면 순서로 재질을 정렬한다.
        ApplyWood(skin);
        MarkTargets(asset);
        // 분리된 비숍이 체스판 반대편에 다다를 때도 전체 스킨이 보이도록 한다.
        skin.localBounds = new Bounds(Vector3.zero, Vector3.one * 54);
        BuildShadows(asset);
    }

    public static void ApplyWood(Renderer renderer)
    {
        var materials = renderer.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
        {
            string color = materials[i].name switch
            {
                "Maple _ end grain" => "A86838",
                "Maple _ honey" => "D99553",
                "Maple _ light" => "FFDBA2",
                "Maple _ turned lip" => "BE7B41",
                "Felt _ underside" => "422622",
                _ => "EAB67E"
            };
            materials[i] = ChessWood.Material(color, color == "422622" ? .1f : .52f);
            materials[i].SetFloat("_UseUV", 1);
        }
        renderer.sharedMaterials = materials;
    }

    public Transform Bone(string name) => joints[name];
    public float Frames(string clip) => Round(clips[clip].length * Fps);

    /// <summary>합체 동작에 쓸 원본 스킨을 공유하고 기물별로 움직일 본을 연결한다.</summary>
    public SkinnedMeshRenderer CreateAssembly(Transform parent, Dictionary<Transform, Transform> mounts)
    {
        var root = Forge.Group(parent, "Assembly", Vector3.zero);
        var copy = root.gameObject.AddComponent<SkinnedMeshRenderer>();
        var parts = skin.bones;
        for (int i = 0; i < parts.Length; i++)
        {
            var joint = parts[i];
            if (System.Array.IndexOf(barrels, joint) >= 0) joint = joint.parent;
            var mount = Forge.Group(root, joint.name, Vector3.zero);
            mount.localScale = Vector3.zero;
            mounts.Add(joint, mount);
            parts[i] = mount;
        }
        copy.sharedMesh = skin.sharedMesh;
        copy.bones = parts;
        copy.rootBone = root;
        copy.sharedMaterials = skin.sharedMaterials;
        copy.localBounds = skin.localBounds;
        return copy;
    }

    /// <summary>포신의 균열과 머리의 발광 영역을 표시하고, 낙하 때 쓸 기물별 크기를 구한다.</summary>
    void MarkTargets(string asset)
    {
        string[] barrelNames = asset == "OmegaChesstron"
            ? new[] { "Culverin.L", "Culverin.R", "Bombard.L", "Bombard.R" }
            : new[] { "Barrel.L", "Barrel.R" };
        string head = asset == "OmegaRook" ? "Coronet" : "Knight";
        var mesh = Object.Instantiate(skin.sharedMesh);
        var skinBones = skin.bones;
        var owners = System.Array.ConvertAll(skinBones, bone => System.Array.IndexOf(bones, bone));
        var gun = System.Array.ConvertAll(bones, bone => System.Array.IndexOf(barrelNames, bone.name));
        // 포신을 잃어도 포구 좌표는 허리포의 견착 위치와 파괴 표시에 계속 쓰인다.
        barrels = new Transform[barrelNames.Length];
        for (int i = 0; i < skinBones.Length; i++)
        {
            int slot = gun[owners[i]];
            if (slot < 0) continue;
            barrels[slot] = skinBones[i] = Forge.Group(skinBones[i], "Barrel skin", Vector3.zero);
        }
        skin.bones = skinBones;
        var bind = mesh.bindposes;
        var weights = mesh.boneWeights;
        var vertices = mesh.vertices;
        var targets = new Vector4[vertices.Length];
        var started = new bool[bones.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            int index = weights[i].boneIndex0;
            int owner = owners[index];
            Vector3 p = bind[index].MultiplyPoint3x4(vertices[i]);
            if (started[owner]) pieces[owner].Encapsulate(p);
            else
            {
                pieces[owner] = new Bounds(p, Vector3.zero);
                started[owner] = true;
            }

            if (gun[owner] >= 0)
            {
                // 셰이더의 균열 중심이 서로 길이가 다른 두 포신의 가운데에 오도록 맞춘다.
                bool main = asset == "OmegaRook" || gun[owner] >= 2;
                targets[i] = new Vector4(gun[owner] + 1, p.x, main ? p.y * .52f : p.y, p.z);
            }
            else if (bones[owner].name == head) targets[i] = new Vector4(-1, 1, 0, 0);
        }
        mesh.SetUVs(3, targets);
        skin.sharedMesh = mesh;
    }

    public void Wear(int index, float loss, float flash)
    {
        if (damage[index] == loss && flashes[index] == flash) return;
        if (damage[index] != loss)
            barrels[index].localScale = loss >= 1 ? Vector3.zero : Vector3.one;
        damage[index] = loss;
        flashes[index] = flash;
        wear.SetVector("_PawnDamage", damage);
        wear.SetVector("_PawnFlash", flashes);
        skin.SetPropertyBlock(wear);
    }

    public void Light(bool enabled)
    {
        if (lit == enabled) return;
        lit = enabled;
        wear.SetFloat("_CrownLight", enabled ? 1 : 0);
        skin.SetPropertyBlock(wear);
    }

    void BuildShadows(string asset)
    {
        var shade = new Material(Resources.Load<Shader>("Shaders/ContactShadow"));
        var plane = new Mesh
        {
            name = "Contact",
            vertices = new Vector3[] { new(-1, 0, -1), new(-1, 0, 1), new(1, 0, 1), new(1, 0, -1) },
            triangles = new[] { 0, 1, 2, 0, 2, 3 }
        };
        void Contact(string name, float y, float radius)
        {
            var shadow = Forge.Group(Bone(name), "Contact", Vector3.up * y);
            shadow.localScale = Vector3.one * radius;
            shadow.gameObject.AddComponent<MeshFilter>().sharedMesh = plane;
            var renderer = shadow.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = shade;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        foreach (var side in new[] { "L", "R" })
        {
            Contact("Foot." + side, asset == "OmegaChesstron" ? 4.11337f : 0, asset == "OmegaKnight" ? 1.94f : 2.73f);
            if (asset == "OmegaChesstron") Contact("Forearm." + side, 3.50032f, 1.94f);
        }
    }

    /// <summary>기체별로 자세를 전환하고 전투 코드가 적용하는 이동량은 루트에서 제거한다.</summary>
    public void Sample(string clip, float frame, bool snap = false)
    {
        if (snap || fallen || previous == null) blending = false;
        else if (clip != previous)
        {
            blending = true;
            blendStart = frame;
            CapturePose();
        }
        previous = clip;
        fallen = false;
        clips[clip].SampleAnimation(model, frame / Fps);
        bones[0].localPosition = Vector3.zero;

        if (!blending) return;
        float weight = SmoothStep(0, 1, (frame - blendStart) / 9);
        blending = weight < 1;
        BlendPose(weight);
    }

    public void CapturePose()
    {
        for (int i = 1; i < bones.Length; i++)
            poses[i] = new Pose(bones[i].localPosition, bones[i].localRotation);
    }

    public void BlendPose(float weight)
    {
        for (int i = 1; i < bones.Length; i++)
        {
            var bone = bones[i];
            bone.SetLocalPositionAndRotation(Vector3.Lerp(poses[i].position, bone.localPosition, weight),
                Quaternion.Slerp(poses[i].rotation, bone.localRotation, weight));
        }
    }

    /// <summary>마지막 전투 자세에서 기물을 분리하고 각 기물의 옆면이 판에 닿도록 쓰러뜨린다.</summary>
    public void Scatter(float elapsed)
    {
        if (!fallen)
        {
            fallen = true;
            for (int i = 1; i < bones.Length; i++)
                poses[i] = new Pose(bones[i].TransformPoint(pieces[i].center), bones[i].rotation);
        }

        // 부모의 회전에 끌려가지 않도록 실제 기물이 붙은 본만 부모부터 월드 좌표로 배치한다.
        for (int i = 1; i < bones.Length; i++)
        {
            var piece = pieces[i];
            if (piece.size == Vector3.zero) continue;
            var start = poses[i];
            float spin = 137.5f * i;
            var yaw = Quaternion.Euler(0, spin, 0);
            var target = start.position + yaw * Vector3.forward * (2.5f + i % 3);
            target.x = Clamp(target.x, -21, 21);
            target.z = Clamp(target.z, -21, 21);
            target.y = piece.extents.z;

            float time = .4f + .05f * start.position.y;
            float t = Clamp01(elapsed / time);
            float bounce = Max(0, elapsed - time);
            var center = Vector3.Lerp(start.position, target, SmoothStep(0, 1, t));
            center.y = Lerp(start.position.y, target.y, t * t) + Abs(Sin(16 * bounce)) * Exp(-6 * bounce);
            var rotation = Quaternion.Slerp(start.rotation, yaw * Quaternion.Euler(90, 0, 0), t);
            bones[i].SetPositionAndRotation(center - rotation * piece.center, rotation);
        }
    }
}
