using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

/// <summary>사방에서 날아든 기물이 공중에서 거신병으로 결합해 체스판에 착지하는 연출이다.</summary>
public sealed class Summoning
{
    public const float FeetLock = .55f, ChestLock = .94f, Crown = 1.78f;
    const float LeftLock = 1.06f, RightLock = 1.45f;
    const float ArmWhoosh = RightLock - .24f, KingWindup = Crown - .38f;
    const float Drop = 1.91f;
    public const float Impact = 2.36f;
    public const float AssemblyHeight = 6.8f; // 기물이 결합할 때 네 발의 받침이 놓일 높이
    public const float PoseFrame = 8, Fov = 57, Roll = -10;
    public static readonly Vector3 Eye = new(7, 3, 16), Focus = new(0, 6.25f, 0);

    struct Flight
    {
        public Transform bone;
        public Pose seat;
        public Vector3 from, axis, arc;
        public float start, arrival, spin, pivot;
        public string cue;
    }

    readonly Flight[] pieces;
    readonly TormentorRig rig;
    readonly CombatEffects effects;
    readonly CombatAudio sound;
    readonly Camera view;
    readonly DuelCamera shots;
    readonly GameObject court;

    public Summoning(Camera view, Shader sky, CombatAudio sound)
    {
        this.view = view;
        this.sound = sound;
        view.cullingMask = ~0;
        view.clearFlags = CameraClearFlags.Skybox;
        view.allowHDR = true;
        view.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        court = new GameObject("Opening court");
        court.AddComponent<Court>().Build(sky);
        effects = court.AddComponent<CombatEffects>();
        effects.Build();
        rig = Forge.Group(court.transform, "The Tormentor", Vector3.forward * 6).gameObject.AddComponent<TormentorRig>();
        rig.transform.rotation = Quaternion.Euler(0, 166.5f, 0);
        rig.Build();
        rig.Sample(TormentorRig.Motion.Idle, 0, true);
        shots = new DuelCamera(view, rig.transform, court.AddComponent<Volume>());

        var bones = rig.Bones;
        pieces = new Flight[bones.Length];
        for (int i = 1; i < bones.Length; i++)
        {
            Transform bone = bones[i];
            // 십자가는 킹에 붙인 채 함께 움직인다.
            if (bone.parent != rig.Head) pieces[i] = Approach(bone);
        }
    }

    /// <summary>착지 반동을 카메라에 적용하고 삽화에도 같은 변위를 주도록 화면 높이 기준으로 돌려준다.</summary>
    public Vector2 Land(float t, bool contact)
    {
        if (contact)
        {
            rig.gameObject.SetActive(false);
            sound.Play("slam");
            sound.Play("land", .74f);
            sound.Play("start", .64f);
        }

        // 매 프레임 착지 구도에서 시작해 아래로 크게 내리친 뒤 두 번 작게 반동을 준다.
        shots.Assemble(Impact, 1);
        float decay = (1 - t) * (1 - .36f * t);
        var shake = new Vector2(.018f * Sin(4.1f * PI * t + .17f), -.056f * Cos(3.35f * PI * t - .69f)) * decay * GameSettings.Shake;
        float scale = 2 * Tan(Fov * .5f * Deg2Rad);
        view.transform.rotation *= Quaternion.Euler(Atan(shake.y * scale) * Rad2Deg, -Atan(shake.x * scale) * Rad2Deg, 0);
        return shake;
    }

    public void Finish()
    {
        view.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        view.clearFlags = CameraClearFlags.SolidColor;
        view.cullingMask = 0;
        view.allowHDR = false;
        Object.Destroy(court);
    }

    /// <summary>거신병을 기준으로 기물마다 날아오는 방향과 결합 시각을 정한다.</summary>
    Flight Approach(Transform bone)
    {
        float sign = bone.name.EndsWith(".L") ? -1 : 1;
        // 시간은 초, 회전 중심은 본을 따라 잰 거리다.
        Flight From(float arrival, float duration, float pivot, Vector3 origin, Vector3 arc, float spin, string cue = null) => new()
        {
            bone = bone,
            seat = new Pose(bone.position, bone.rotation),
            from = rig.transform.TransformPoint(origin),
            arc = rig.transform.TransformDirection(arc),
            axis = rig.transform.TransformDirection(new Vector3(.37f * sign, .45f, 1).normalized),
            start = arrival - duration,
            arrival = arrival,
            spin = spin,
            pivot = pivot,
            cue = cue
        };

        // 먼저 네 발을 세우고 왼팔은 아래에서, 오른팔은 머리 위에서 돌려 끼운다.
        return bone.name switch
        {
            "Foot.Rear.L" => From(.31f, .31f, 1.55f, new(-29, 8, -1), Vector3.up * 1.3f, 218, "step"),
            "Foot.Rear.R" => From(.38f, .36f, 1.55f, new(29, 8, -1), Vector3.up * 1.3f, -218, "step"),
            "Foot.Front.R" => From(.41f, .33f, 1.55f, new(25, 8, 8), Vector3.up * 1.3f, 276, "step"),
            "Foot.Front.L" => From(FeetLock, .45f, 1.55f, new(-25, 8, 8), Vector3.up * 1.3f, -276, "land"),
            "Pelvis" => From(.57f, .4f, 0, new(-7, 21, 0), Vector3.up * 2.7f, 276),
            "Strut.Rear.L" => From(.60f, .34f, 1.62f, new(-39, 9.6f, -1), Vector3.up * 2.7f, 218, "chip"),
            "Strut.Rear.R" => From(.68f, .31f, 1.62f, new(39, 12.4f, -1), Vector3.up * 2.7f, -218, "chip"),
            "Strut.Front.R" => From(.70f, .33f, 1.89f, new(25, 12.4f, 8), Vector3.up * 2.7f, 276, "chip"),
            "Strut.Front.L" => From(.76f, .39f, 1.89f, new(-25, 9.6f, 8), Vector3.up * 2.7f, -276, "chip"),
            "Waist" => From(.79f, .36f, 1, new(23, 12, 5), Vector3.up * 2.7f, 276, "step"),
            "Chest" => From(ChestLock, .4f, 1, new(-25, 14, 8), Vector3.up * 2.7f, 276, "heavy"),
            "UpperArm.L" => From(.99f, .35f, 1.18f, new(-25, 3.8f, 5), new(0, .75f, -.4f), -128, "chip"),
            "Forearm.L" => From(LeftLock, .32f, 1.72f, new(-21, 1.4f, 7), new(0, -.43f, .6f), -213, "step"),
            "UpperArm.R" => From(1.28f, .26f, 1.18f, new(30, 7.8f, 3.4f), new(0, -.65f, -.5f), 213, "chip"),
            "Forearm.R" => From(RightLock, .45f, 1.72f, new(15, 17.6f, 1), new(-1.45f, .6f, 1.8f), 416, "heavy"),
            "King" => From(Crown, .46f, 2.4f, new(0, 21, 1), Vector3.zero, 26, "select"),
            _ => throw new System.ArgumentException(bone.name)
        };
    }

    /// <summary>기물의 궤적을 독립적으로 계산하고 결합이 끝나면 같은 높이만큼 떨어뜨린다.</summary>
    public void Sample(float previous, float time)
    {
        effects.Tick(time - previous);
        float fall = InverseLerp(Drop, Impact, time);
        shots.Assemble(time, fall);
        if (previous < ArmWhoosh && time >= ArmWhoosh) sound.Play("swing", .32f);
        if (previous < KingWindup && time >= KingWindup) sound.Play("windup", .50f);
        if (previous < Drop && time >= Drop) sound.Play("dash", .56f);

        // 킹이 맞물리면 전신이 잠시 떠오른 뒤 같은 가속도로 내려온다.
        float rise = SmoothStep(0, 1, InverseLerp(RightLock, Drop, time));
        Vector3 lift = Vector3.up * ((AssemblyHeight + .45f * rise) * (1 - fall * fall));
        foreach (var p in pieces)
        {
            if (!p.bone) continue;
            float t = InverseLerp(p.start, p.arrival, time);
            bool crown = p.bone == rig.Head;
            float u = crown ? Pow(t, 1.5f) : 1 - Pow(1 - t, 1.38f);
            var rotation = Quaternion.AngleAxis(p.spin * (1 - SmoothStep(0, 1, t)), p.axis) * p.seat.rotation;
            Vector3 pivot = Vector3.up * p.pivot;
            Vector3 center = Vector3.Lerp(p.from, p.seat.position + p.seat.rotation * pivot, u) + lift;
            center += 4 * t * (1 - t) * p.arc;
            p.bone.SetPositionAndRotation(center - rotation * pivot, rotation);

            if (previous >= p.arrival || time < p.arrival) continue;
            if (p.cue != null) sound.Play(p.cue, crown || p.cue == "chip" ? .36f : .56f);
            if (!crown) effects.Sparks(p.bone.position, false);
        }

        SettleArm(rig.LeftHand, time - LeftLock, -17);
        SettleArm(rig.RightHand, time - RightLock, -23);
    }

    void SettleArm(Transform hand, float age, float swing)
    {
        if (age <= 0 || age >= .27f) return;
        float t = age / .27f;
        float angle = swing * Sin(2 * PI * t) * (1 - t) * (1 - t);
        hand.parent.rotation = Quaternion.AngleAxis(angle, rig.transform.forward) * hand.parent.rotation;
    }
}
