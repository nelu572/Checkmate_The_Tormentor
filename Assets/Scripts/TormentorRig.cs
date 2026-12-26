using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>네 개의 폰 위에 기물을 끼워 조립한 거신병이다.</summary>
public sealed class TormentorRig : MonoBehaviour
{
    // 발의 바닥을 기준으로 쓴다. 앞 오른발은 발 구르기 위치에 맞춰 안쪽으로 내딛는다.
    public Transform[] Feet { get; } = new Transform[4];
    public Transform LeftHand { get; private set; }
    public Transform RightHand { get; private set; }
    public Transform Head { get; private set; }
    public Vector3 LandingCenter { get; private set; }

    readonly Transform[] spokes = new Transform[4];
    readonly Transform[] arms = new Transform[2];
    readonly Transform[] clubs = new Transform[2];
    readonly List<Transform> pieces = new();
    Pose[] standing;
    Transform waist, trunk;
    bool fallen;

    public void Build()
    {
        var maple = ChessWood.Material("EAB67E");
        var pear = ChessWood.Material("F0C18B", .48f);
        var honey = ChessWood.Material("D89D63", .49f);
        Transform Add(string kind, float height, Material wood)
        {
            var piece = ChessWood.Make(transform, kind, height, wood);
            pieces.Add(piece);
            return piece;
        }

        for (int i = 0; i < 4; i++)
        {
            Feet[i] = Add("pawn", 3.44f, maple);
            spokes[i] = Add("pawn", 3.38f, pear);
        }
        waist = Add("pawn", 3.05f, honey);
        trunk = Add("pawn", 4.35f, maple);
        for (int i = 0; i < 2; i++)
        {
            arms[i] = Add("pawn", 2.93f, honey);
            clubs[i] = Add("pawn", 3.83f, pear);
        }
        LeftHand = Forge.Group(transform, "Left pawn", Vector3.zero);
        RightHand = Forge.Group(transform, "Right pawn", Vector3.zero);
        Head = Add("king", 3.95f, pear);
        BuildShadows();
        standing = new Pose[pieces.Count];
        Pose("idle", 0, 0, 0, 0);
    }

    // 받침과 구슬의 접지 그림자는 부품의 높이에 따라 흐려진다.
    void BuildShadows()
    {
        var shade = new Material(Resources.Load<Shader>("ContactShadow"));
        var plane = new Mesh
        {
            name = "Contact",
            vertices = new Vector3[] { new(-1, 0, -1), new(-1, 0, 1), new(1, 0, 1), new(1, 0, -1) },
            triangles = new[] { 0, 1, 2, 0, 2, 3 }
        };
        void Contact(Transform part, float y, float radius)
        {
            var shadow = Forge.Group(part, "Contact", Vector3.up * y);
            shadow.localScale = Vector3.one * radius;
            shadow.gameObject.AddComponent<MeshFilter>().sharedMesh = plane;
            var renderer = shadow.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = shade;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        foreach (Transform part in pieces)
        {
            Contact(part, 0, part == Head ? .55f : .67f);
            Contact(part, .806f, .42f);
        }
    }

    static float Ease(float a, float b, float t) => SmoothStep(0, 1, InverseLerp(a, b, t));

    /// <summary>관절의 중심을 폰의 구슬 끝에 두고 공격 시점에 맞춰 몸을 기울인다.</summary>
    public void Pose(string action, float t, float stride, float moving, float hurt)
    {
        if (action == "dead")
        {
            Scatter(t);
            return;
        }
        fallen = false;
        float lift = Ease(0, .36f, t) * (1 - Ease(.36f, .55f, t));
        float down = Ease(.36f, .55f, t) * (1 - Ease(.78f, 1, t));
        float raised = action == "slam" ? lift : 0;
        float smash = action == "slam" ? down : 0;
        float step = action == "stomp" ? lift : 0;
        float land = action == "stomp" ? down : 0;
        float sweep = action == "sweep" ? Ease(0, .38f, t) * (1 - Ease(.68f, 1, t)) : 0;
        float angle = SmoothStep(75, -75, InverseLerp(.44f, .65f, t));
        float rock = Sin(stride) * moving;
        float breathe = Sin(Time.time * 1.83f);
        Vector3 hub = new(.16f * rock - .43f * step, 3.14f - .13f * Abs(rock) + .045f * breathe
            - .36f * smash - .3f * sweep - .47f * land, .08f * rock);

        for (int i = 0; i < Feet.Length; i++)
        {
            int s = i % 2 == 0 ? -1 : 1;
            bool front = i < 2;
            float phase = stride + ((front ? s : -s) > 0 ? 0 : PI);
            float footLift = Max(0, Cos(phase)) * moving;
            Vector3 basePoint = new(s * (front ? 2.81f : 1.25f), 0, front ? .51f : -2.47f);
            Vector3 pos = basePoint + new Vector3(0, .87f * footLift, 1.14f * Sin(phase) * moving);
            if (i == 1)
            {
                pos += new Vector3(.07f, 2.55f, 1.25f) * step;
                pos = Vector3.Lerp(pos, new Vector3(1.6f, 0, .19f), land);
            }
            var tilt = Quaternion.Euler(-9 * footLift - (i == 1 ? 13 * step : 0), 0, -s * 5 * footLift);
            Feet[i].SetLocalPositionAndRotation(pos, tilt);
            Vector3 knee = pos + tilt * Vector3.up * 2.77f;
            Join(spokes[i], hub, knee);
        }

        float yaw = 6 * rock + 16 * raised - 36 * smash + sweep * (angle - 49);
        float pitch = 6 + 1.6f * breathe - 9 * hurt - 17 * raised + 48 * smash + 49 * sweep + 18 * land;
        float roll = 6 - 4 * rock + 8 * raised - 25 * smash - 25 * sweep + 13 * step;
        var lean = Quaternion.Euler(pitch, yaw, roll);
        var lower = Quaternion.Euler(.56f * pitch, yaw, .63f * roll);
        waist.SetLocalPositionAndRotation(hub, lower);
        Vector3 chest = hub + lower * Vector3.up * 2.23f;
        trunk.SetLocalPositionAndRotation(chest, lean);
        Vector3 neck = chest + lean * Vector3.up * 3.96f;
        Head.SetLocalPositionAndRotation(neck, Quaternion.Euler(pitch * .68f + 7, yaw * .7f, roll + 5 - 4 * hurt));

        Vector3 socket = chest + lean * Vector3.up * 2.97f;
        for (int i = 0; i < 2; i++)
        {
            int s = i == 0 ? -1 : 1;
            Vector3 shoulder = socket + lean * Vector3.right * (.54f * s);
            Vector3 hand = shoulder + lean * new Vector3(4.95f * s, -1.36f + .48f * s + .24f * breathe, 1.27f - rock * s);
            if (i == 1)
            {
                hand = Vector3.Lerp(hand, new Vector3(3.1f, 12.6f, .67f), raised);
                hand = Vector3.Lerp(hand, new Vector3(0, .74f, 5), smash);
                hand += new Vector3(0, 3, 8) * (raised * smash);
                hand = Vector3.Lerp(hand, Quaternion.Euler(0, angle, 0) * new Vector3(0, 1.46f, 7), sweep);
            }
            else
            {
                hand = Vector3.Lerp(hand, new Vector3(-4.6f, 3.15f, 3.55f), smash);
                hand = Vector3.Lerp(hand, shoulder + lean * new Vector3(-4.55f, -.86f, -.92f), sweep);
            }
            // 준비 동작에서 구슬이 길게 늘어나지 않게 하고 타격할 때는 예고한 지점까지 뻗는다.
            Vector3 resting = shoulder + Vector3.ClampMagnitude(hand - shoulder, 5.52f);
            hand = Vector3.Lerp(resting, hand, Max(smash, sweep));
            (i == 0 ? LeftHand : RightHand).localPosition = hand;
            Vector3 axis = hand - shoulder;
            Vector3 pole = lean * new Vector3(s, .15f, -1);
            const float upper = 2.93f * .806f, lowerArm = 3.83f * .806f;
            float along = axis.magnitude > upper + lowerArm ? .434f * axis.magnitude :
                .5f * (axis.magnitude + (upper * upper - lowerArm * lowerArm) / axis.magnitude);
            float bend = Sqrt(Max(0, upper * upper - along * along));
            Vector3 elbow = shoulder + along * axis.normalized + Vector3.ProjectOnPlane(pole, axis).normalized * bend;
            Join(arms[i], shoulder, elbow);
            Join(clubs[i], elbow, hand);
        }
    }

    // 시작점은 넓은 밑판, 끝점은 폰 머리 중심이다.
    static void Join(Transform part, Vector3 start, Vector3 end)
    {
        Vector3 axis = end - start;
        part.SetLocalPositionAndRotation(start, Quaternion.FromToRotation(Vector3.up, axis));
        float width = part.localScale.x;
        part.localScale = new Vector3(width, axis.magnitude / .806f, width);
    }

    /// <summary>마지막 공격 자세에서 관절이 풀리고 기물들이 판 위로 떨어진다.</summary>
    void Scatter(float t)
    {
        if (!fallen)
        {
            fallen = true;
            Vector3 root = transform.position;
            LandingCenter = new Vector3(Clamp(root.x, -16.5f, 16.5f), root.y, Clamp(root.z, -16.5f, 16.5f));
            for (int i = 0; i < pieces.Count; i++)
                standing[i] = new Pose(pieces[i].localPosition, pieces[i].localRotation);
        }
        Vector3 origin = transform.InverseTransformPoint(LandingCenter);
        for (int i = 0; i < pieces.Count; i++)
        {
            Transform part = pieces[i];
            var start = standing[i];
            bool king = part == Head;
            float travel = Ease(0, king ? .95f : .8f, t);
            float h = part.localScale.y;
            // 판 가장자리에서도 기물이 떨어지지 않게 하고, 킹이 맨 앞에 구르도록 비워 둔다.
            bool outer = i < 8;
            float spin = outer ? 14 + i * 40 : 6 + (i - 8) * 60;
            var radial = Quaternion.Euler(0, spin + 4 * Sin(i * 4), 0);
            Vector3 center = origin + radial * Vector3.forward * (outer ? 5.82f : 2.9f);
            if (king) center = origin + new Vector3(-2.53f, 0, 5.02f);
            float floor = part.localScale.x * (king ? .244f : .31f);
            float slope = (floor - part.localScale.x * (king ? .14f : .194f)) / (.806f * h);
            var final = Quaternion.Euler(0, king ? 68 : spin + 87 + (i % 2) * 180 + 10 * Cos(i), 0)
                * Quaternion.Euler(90 + Asin(Clamp01(slope)) * Rad2Deg, 0, 0);
            Quaternion rot = Quaternion.Slerp(start.rotation, final, travel);
            Vector3 pos = Vector3.Lerp(start.position, center - final * Vector3.up * h * .48f, travel);
            float airTime = king ? .72f : .31f + start.position.y * .043f;
            float drop = Clamp01(t / airTime);
            float bounce = Max(0, t - airTime);
            pos.y = Lerp(start.position.y, floor, drop * drop) + Abs(Sin(bounce * 19)) * 1.22f * Exp(-8 * bounce);
            pos.y = Max(pos.y, part.localScale.x * (king ? .14f : .194f) - (rot * Vector3.up).y * h * .806f);
            part.SetLocalPositionAndRotation(pos, rot);
        }
    }
}
