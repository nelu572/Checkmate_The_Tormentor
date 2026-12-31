using UnityEngine;
using static BigRookRig.Motion;
using Motion = BigRookRig.Motion;

/// <summary>빅룩의 기물 분리와 다리 전개에 맞춰 공격 궤적, 접지 그림자와 연기를 갱신한다.</summary>
public sealed class BigRookEffects : System.IDisposable
{
    static readonly string[] Feet = { "Foot.FR", "Foot.FL", "Foot.BR", "Foot.BL" };
    static readonly string[] Legs = { "FootFR", "FootFL", "FootBR", "FootBL" };
    static readonly string[] Teeth = { "Tooth0", "Tooth1", "Tooth2", "Tooth3", "Tooth4", "Tooth5" };
    readonly BigRookRig rig;
    readonly RookBalance balance;
    readonly Transform anchor;
    readonly AttackStrokes strokes;
    readonly RageSmoke smoke;
    readonly ContactShadows shadows = new();
    readonly MeshRenderer[] contacts = new MeshRenderer[12]; // 발 네 개, 받침, 머리, 성가퀴 여섯 개
    int count;
    Motion previous;
    float last;

    internal BigRookEffects(Transform root, BigRookRig rig, RookBalance balance)
    {
        this.rig = rig;
        this.balance = balance;
        anchor = Forge.Group(root, "Rook effects", Vector3.zero);
        strokes = new AttackStrokes(anchor);
        smoke = new RageSmoke(anchor);
        for (int i = 0; i < contacts.Length; i++)
        {
            contacts[i] = shadows.Add(anchor, 0, 1);
            contacts[i].enabled = false;
        }
    }

    void Contact(Vector3 point, float radius)
    {
        if (point.y >= 2.65f) return;
        var shadow = contacts[count++];
        point.y = Mathf.Max(0, point.y);
        shadow.transform.position = point;
        shadow.transform.localScale = Vector3.one * radius;
        shadow.enabled = true;
    }

    public void Tick(float dt, Motion motion, float frame, bool enraged, bool recalling = false)
    {
        if (motion != previous || frame < last)
        {
            strokes.Clear();
            last = -1;
        }
        strokes.Advance(dt);
        var hub = rig.Part("Hub");
        bool split = hub != null;
        var center = split ? hub : rig.Part("Spider") ?? rig.Part("Root");
        anchor.position = new Vector3(center.position.x, 0, center.position.z);
        float scale = center.lossyScale.x;
        var heel = split ? rig.Part("HeelL") : rig.Part("Base");
        var head = split ? rig.Part(motion == Toss ? "Cap" : "HeadL") : rig.Part("Visor");
        var bottom = split ? heel.position : heel.position + heel.up * (1.525f * scale);
        var top = split ? head.position : head.position + head.up * (2 * scale);
        int used = count;
        count = 0;
        // 눕힌 룩은 축의 중심보다 테두리가 먼저 지면에 닿는다.
        float lean = Vector3.Cross(heel.up, Vector3.up).magnitude;
        Contact(bottom - Vector3.up * (scale * Mathf.Lerp(1.525f, 3.7f, lean)), scale * 4.2f);
        Contact(top - Vector3.up * (scale * 3.12f), scale * 3.4f);
        if (motion == Scatter) Contact(rig.BodyEnd - Vector3.up * (scale * 2.22f), scale * 2.6f);
        if (enraged || motion == RearUp)
        {
            var feet = split ? Legs : Feet;
            for (int i = 0; i < feet.Length; i++)
            {
                var foot = rig.Part(feet[i]);
                if (foot && foot.localScale.x > 0) Contact(foot.position, scale * .77f);
            }
            float amount = motion == RearUp ? Mathf.InverseLerp(147, 240, frame) : 1;
            var side = anchor.right * scale;
            var crown = motion == Rollers || motion == Toss && frame > 176
                ? center.position : top;
            smoke.Tick(dt, amount, center.position, center.position + side * 2.5f,
                center.position - side * 2.5f, crown, side);
        }
        else smoke.Clear();

        // 공격을 끊고 부품을 회수하는 동안에는 지나간 타격 효과를 다시 내지 않는다.
        if (!recalling) TraceAttack(motion, frame, bottom, top, scale);
        for (int i = count; i < used; i++) contacts[i].enabled = false;
        strokes.Draw(enraged ? 1 : 0);
        previous = motion;
        last = frame;
    }

    void TraceAttack(Motion motion, float frame, Vector3 bottom, Vector3 top, float scale)
    {
        switch (motion)
        {
            case Scatter:
                if (frame >= 48 && frame < 360)
                {
                    if (frame < 326) strokes.Sample(bottom, 0);
                    if (frame < 343) strokes.Sample(rig.BodyEnd, 1);
                    strokes.Sample(top, 2);
                }
                break;
            case Rampage:
                if (frame >= 161 && frame < 299 || frame >= 347 && frame < 549)
                {
                    strokes.Sample(bottom, 0);
                    strokes.Sample(top, 1);
                }
                break;
            case Fracture:
                if (frame < 162 || frame >= 201 && frame < 379)
                {
                    strokes.Sample(bottom, 0);
                    strokes.Sample(top, 1);
                }
                if (last < 379 && frame >= 379) strokes.Burst(top);
                break;
            case BodyCheck:
                if (last < 62 && frame >= 62) strokes.Burst(top);
                break;
            case SideRoll:
            case Brake:
            case Hinge:
            case Rollers:
                bool fast = motion switch
                {
                    SideRoll => frame >= 78 && frame < 126,
                    Brake => frame >= 39 && frame < 93 || frame >= 156 && frame < 216,
                    Hinge => frame >= 34 && frame < 106 || frame >= 127 && frame < 207,
                    _ => frame >= 47 && frame < 194
                };
                if (fast)
                {
                    strokes.Sample(bottom, 0);
                    strokes.Sample(top, 1);
                    if (motion == Hinge)
                    {
                        // 공중에서 몸통을 휘두를 때 판 위에 남는 두 갈래의 바람 자국이다.
                        bottom.y = top.y = .24f;
                        strokes.Sample(bottom, 2);
                        strokes.Sample(top, 3);
                    }
                }
                if (motion == SideRoll && last < 62 && frame >= 62) strokes.Burst(bottom);
                if (motion == Brake && last < 94 && frame >= 94)
                    for (int i = 0; i < Legs.Length; i++)
                        if (balance.Exposed(i)) strokes.Burst(rig.Part(Legs[i]).position);
                break;
            case Claws:
                if (frame is >= 32 and < 51 or >= 78 and < 98)
                    for (int i = 0; i < 2; i++) strokes.Sample(rig.Part(Feet[i]).position, i);
                break;
            case Pierce:
                for (int i = 0; i < 2; i++)
                {
                    int hit = 38 + 30 * i;
                    if (frame < hit - 11 || last >= hit) continue;
                    var tip = rig.Part(Feet[i]).position;
                    strokes.Sample(tip, i);
                    if (frame >= hit) strokes.Burst(tip);
                }
                break;
            case Billiards:
                for (int i = 0; i < BigRook.Balls.Length; i++)
                {
                    var (part, strike, stop) = BigRook.Balls[i];
                    var shot = rig.Part(part);
                    if (shot.localScale.x <= 0) continue;
                    float r = shot.lossyScale.x;
                    Contact(shot.position - Vector3.up * r, r * 1.28f);
                    // 앞 구슬이 멈추기 전에 다음 구슬을 치므로 궤적도 번갈아 쓴다.
                    if (frame >= strike && frame < stop)
                        strokes.Sample(shot.position, i < 3 ? i % 2 : i - 1);
                }
                break;
            case Pincer:
                foreach (var name in Teeth)
                {
                    var tooth = rig.Part(name).position;
                    Contact(tooth - Vector3.up * (.76f * scale), scale * 1.35f);
                }
                break;
            case Toss:
                for (int i = 0; i < Teeth.Length; i++)
                {
                    int start = 62 + 18 * i;
                    if (frame < start) continue;
                    var tooth = rig.Part(Teeth[i]).position;
                    Contact(tooth - Vector3.up * (.79f * scale), scale * 1.27f);
                    if (frame < start + 37) strokes.Sample(tooth, i % 3);
                    if (last < start + 37 && frame >= start + 37) strokes.Burst(tooth);
                }
                if (frame >= 176 && frame < 214) strokes.Sample(top, 3);
                if (last < 214 && frame >= 214) strokes.Burst(top);
                break;
        }
    }

    public void Clear()
    {
        strokes.Clear();
        smoke.Clear();
        for (int i = 0; i < count; i++) contacts[i].enabled = false;
        count = 0;
        last = -1;
    }

    public void Dispose()
    {
        strokes.Dispose();
        smoke.Dispose();
        shadows.Dispose();
        if (anchor) Object.Destroy(anchor.gameObject);
    }
}
