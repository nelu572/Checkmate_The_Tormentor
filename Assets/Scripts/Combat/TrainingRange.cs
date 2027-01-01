using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>체스 시계로 무기 연습과 기물 회피를 오가는 훈련장이다.</summary>
internal sealed class TrainingRange : BossEncounter, IDuelBoss
{
    static readonly Vector3 Spawn = new(0, 0, -14);
    readonly PracticeClock clock;
    readonly DodgeDrill drill;
    readonly Transform shooting;
    readonly PracticeGallery gallery;
    readonly CombatEffects effects;
    readonly CombatAudio sound;
    Vector3 previous = Spawn;
    PracticePiece arrowTarget;
    Vector3 arrowLocal;
    float flight, arrowDistance;

    public bool Dodging { get; private set; }
    public Vector3 ClockPosition => clock.Root.position;
    public bool NearClock { get; private set; }
    public int Streak => drill.Streak;
    public int Lives => drill.Lives;
    public int Score => drill.Score;
    public int BestScore => drill.BestScore;
    public int BestStreak => drill.BestStreak;
    public bool NewRecord => drill.NewRecord;
    public float Countdown => drill.Countdown;
    public bool Waiting => Dodging && (Countdown > 0 || Lives == 0);
    public float FallTime => drill.FallTime;
    public bool Warning => drill.Warning;
    public bool Jumpable => drill.Jumpable;
    public bool PressureWarning => drill.PressureWarning;
    public float Remaining => drill.Remaining;
    public DodgeBoard Board => drill.Board;

    public int Arrows { get; private set; }
    public int BowHits { get; private set; }
    public int Swings { get; private set; }
    public int SwordHits { get; private set; }
    public float Feedback { get; private set; }
    public string PieceName { get; private set; }
    public bool UpperHit { get; private set; }
    public int Distance { get; private set; }
    public float BowImpact { get; private set; }

    public TrainingRange(BossContext context) : base(context)
    {
        effects = context.Effects;
        sound = context.Sound;
        root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        clock = new PracticeClock(root);
        clock.Root.position = new Vector3(Spawn.x, 0, -Court.PlayerLimit + .55f);
        clock.Root.rotation = Quaternion.LookRotation(Vector3.back);
        shooting = Forge.Group(root, "Practice targets", Vector3.zero);
        gallery = new PracticeGallery(shooting);
        drill = new DodgeDrill(context, gallery.KnightShape);
    }

    public override IDuelBoss Boss => this;
    public override (Vector3 position, float pitch, bool bow) Start(bool phaseTwo)
        => (Spawn, -4f, true);

    public Vector3 KeepClear(Vector3 player)
    {
        player = Outside(player, ClockPosition, 1.28f);
        if (!Dodging)
        {
            foreach (var target in gallery.Targets)
                if (target.Clearance > 0) player = Outside(player, target.Root.position, target.Clearance);
        }
        previous = player;
        return player;
    }

    Vector3 Outside(Vector3 player, Vector3 center, float radius)
    {
        center.y = 0;
        Vector3 offset = player - center;
        if (offset.sqrMagnitude >= radius * radius) return player;
        // 한 프레임에 기물 중심을 넘는 대시도 진입한 쪽에서 멈춘다.
        Vector3 from = previous - center;
        if (Vector3.Dot(offset, from) <= 0) offset = from;
        return center + offset.normalized * radius;
    }

    public bool UpdateClock(float dt, PlayerMotor player, bool interact)
    {
        drill.Yaw = player.Yaw;
        NearClock = !Waiting && (player.Position - ClockPosition).sqrMagnitude <= 3.8f * 3.8f;
        clock.Tick(dt, Dodging, NearClock);
        if (!NearClock || !interact) return false;
        SetMode(player, !Dodging);
        sound.Play("confirm");
        return true;
    }

    public void SetMode(PlayerMotor player, bool dodge)
    {
        Dodging = dodge;
        // 결과에서 무기 연습으로 돌아올 때는 쓰러진 자리에 표적이 있을 수 있다.
        if (Dodging || Lives == 0)
        {
            previous = Dodging ? Vector3.zero : Spawn;
            player.Reset(previous, Dodging ? 0 : -4f);
            shots.Grade();
            drill.Yaw = 0;
            NearClock = false;
        }
        arrowTarget = null;
        Feedback = BowImpact = 0;
        effects.ResetEffects();
        shooting.gameObject.SetActive(!Dodging);
        drill.ResetWave(Dodging);
    }

    /// <summary>조준선에 먼저 닿은 부위와 발사 당시 거리를 고정하고, 화살이 도착한 뒤에만 명중을 센다.</summary>
    public void Shoot(Vector3 eye, Vector3 direction, Vector3 tip, float pull)
    {
        Arrows++;
        float distance = direction.y < 0 ? Min(70, -eye.y / direction.y) : 70;
        arrowTarget = null;
        Ray ray = new(eye, direction);
        // 발사 직전까지 움직인 기물의 렌더링 위치와 물리 판정을 일치시킨다.
        Physics.SyncTransforms();
        distance = gallery.Limit(ray, distance);
        foreach (var target in gallery.Targets)
        {
            if (!target.Raycast(ray, distance, out var hit)) continue;
            distance = hit.distance;
            arrowTarget = target;
            arrowLocal = target.Root.InverseTransformPoint(hit.point);
            Vector3 center = target.Root.position;
            center.y = hit.point.y;
            arrowDistance = Vector3.Distance(eye, center);
        }
        flight = Clamp(distance / Lerp(78, 120, pull), .04f, .24f);
        effects.Arrow(tip, eye + direction * distance, flight, arrowTarget?.Root);
        sound.Play("arrow");
    }

    public int Tick(float dt, Vector3 player, bool evading)
    {
        if (Dodging) return drill.Tick(dt, player, evading);
        BowImpact = 0;
        Feedback = MoveTowards(Feedback, 0, dt * 1.45f);
        foreach (var target in gallery.Targets) target.Tick(dt);
        if (arrowTarget != null)
        {
            flight -= dt;
            if (flight <= 0)
            {
                BowHits++;
                bool high = arrowTarget.IsUpper(arrowLocal);
                BowImpact = high ? 1 : .46f;
                Contact(arrowTarget, arrowTarget.Root.TransformPoint(arrowLocal), arrowDistance, high, high);
                arrowTarget = null;
            }
        }
        return 0;
    }

    public bool Strike(Vector3 eye, Vector3 forward, bool finisher, out bool heavy)
    {
        Swings++;
        heavy = false;
        PracticePiece target = null;
        float best = float.PositiveInfinity;
        Vector3 contact = default;
        Physics.SyncTransforms();
        foreach (var piece in gallery.Targets)
        {
            Vector3 center = piece.Root.position;
            float low = center.y > eye.y ? .58f : .12f;
            center.y += Clamp(eye.y - center.y, low * piece.Height, .9f * piece.Height);
            Vector3 offset = center - eye;
            float distance = offset.magnitude;
            float along = Vector3.Dot(offset, forward);
            if (distance > PlayerWeapons.SwordReach || along < distance * .65f) continue;
            float score = distance + 2 * (distance - along);
            if (score >= best || gallery.Limit(new Ray(eye, offset), distance) < distance) continue;
            best = score;
            target = piece;
            contact = center;
        }
        if (target == null) return false;
        SwordHits++;
        heavy = finisher;

        // 검의 넓은 베기 범위는 유지하고, 조준선이 닿으면 그 표면에 피격 효과를 낸다.
        var ray = new Ray(eye, forward);
        Vector3 point = target.Raycast(ray, gallery.Limit(ray, PlayerWeapons.SwordReach), out var hit)
            ? hit.point : Vector3.MoveTowards(contact, eye, target.Height * .16f);
        bool high = target.IsUpper(target.Root.InverseTransformPoint(point));
        Contact(target, point, Vector3.Distance(eye, contact), high, heavy);
        return true;
    }

    void Contact(PracticePiece target, Vector3 point, float distance, bool high, bool heavy)
    {
        target.Flash(high);
        PieceName = target.Name;
        UpperHit = high;
        Distance = RoundToInt(distance);
        Feedback = 1;
        if (heavy) effects.Clash(point);
        else effects.Sparks(point, false);
        sound.Play(heavy ? "heavy" : "hit");
    }

    public override void Dispose()
    {
        drill.Dispose();
        clock.Dispose();
        gallery.Dispose();
    }

    // 훈련에서는 보스전의 페이즈와 승패 판정을 쓰지 않는다.
    public float Health => 1;
    public float Tremor => drill.Tremor;
    public Vector3 SweepDirection => Vector3.zero;
    public bool Enraged => false;
    public bool Transitioning => false;
    public void Finish(float elapsed) { }
    public override void Intro(float previous, float elapsed, Vector3 player) { }
    public override float PhaseProgress => 0;
    public override Vector3 BeginPhase(Vector3 player, bool fromHit) => player;
    public override Vector3 AdvancePhase(float dt, Vector3 player, bool skip) => player;
}
