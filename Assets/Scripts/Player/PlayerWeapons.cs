using UnityEngine;
using UnityEngine.InputSystem;
using static UnityEngine.Mathf;

/// <summary>활과 검의 전환, 연속 공격 입력, 타격 판정과 무기 자세를 관리한다.</summary>
internal sealed class PlayerWeapons
{
    public const float SwordReach = 5.15f;
    const float DrawTime = .52f;
    const float NockTime = .26f;
    const float WheelQuietTime = .18f;
    static readonly float[] SwingDuration = { .32f, .30f, .36f, .31f, .42f };
    static readonly Vector2[] CutDirection = { new(-1, 1), new(1, -.45f), new(0, 1), new(-.55f, -1), new(1, 1) };

    readonly Blade sword;
    readonly Bow bow;
    readonly Transform eye;
    readonly CombatAudio sound;
    readonly BossEncounter encounter;
    readonly IDuelBoss boss;

    bool drawing, queuedCut;
    float pull, release, aim, wheelReadyAt;
    float swing, cutRecovery, idleTime, draw;
    float hit, impact, stop;
    int cutIndex;

    public bool BowEquipped { get; private set; }
    public bool Unarmed { get; private set; }
    public float AimWeight => SmoothStep(0, 1, aim);
    public float Hit => hit;
    public float Kick => hit * impact;
    public Vector2 SwingOffset
    {
        get
        {
            var direction = cutIndex < 0 ? Vector2.zero : CutDirection[cutIndex];
            float slash = swing < 0 ? 0 : Sin(PI * InverseLerp(.18f, .75f, swing));
            return direction * (slash * .85f - Kick * 1.45f);
        }
    }

    public PlayerWeapons(Blade sword, Transform eye, CombatAudio sound, BossEncounter encounter)
    {
        this.sword = sword;
        this.eye = eye;
        this.sound = sound;
        this.encounter = encounter;
        boss = encounter.Boss;
        sword.Build();
        bow = Forge.Group(eye, "Bow", Vector3.zero).gameObject.AddComponent<Bow>();
        bow.Build();
    }

    public void Show(bool visible)
    {
        visible &= !Unarmed;
        sword.gameObject.SetActive(visible && !BowEquipped);
        bow.gameObject.SetActive(visible && BowEquipped);
    }

    public void SetUnarmed(bool unarmed)
    {
        Unarmed = unarmed;
        ResetAttack();
        Show(true);
        if (!unarmed) EnterFight();
    }

    public void Equip(bool useBow)
    {
        BowEquipped = useBow;
        ResetAttack();
    }

    public void ResetAttack()
    {
        swing = -1;
        cutRecovery = 0;
        cutIndex = -1;
        idleTime = hit = impact = stop = 0;
        release = 0;
        CancelInput();
    }

    public void CancelInput()
    {
        drawing = queuedCut = false;
        pull = aim = 0;
    }

    public void EnterFight() => draw = 1;

    public void BeginPhaseHit()
    {
        hit = 1;
        impact = 1.25f;
    }

    public void AdvancePhaseHit(float dt, float slow, float t)
    {
        hit = 1 - SmoothStep(0, 1, t);
        draw = SmoothStep(0, 1, t);
        aim = MoveTowards(aim, 0, dt * 5);
        if (swing >= 0) swing = Min(1, swing + slow / SwingDuration[cutIndex]);
        release = MoveTowards(release, 0, slow / NockTime);
    }

    public void LowerOnDefeat(float step, float progress)
    {
        if (progress >= 1)
        {
            Show(false);
            return;
        }

        if (swing >= 0) swing = Min(1, swing + step / SwingDuration[cutIndex]);
        pull = MoveTowards(pull, 0, step / DrawTime);
        release = MoveTowards(release, 0, step / NockTime);
        draw = Max(draw, progress * 1.35f);
        Pose(0, 0, Vector2.zero, 0);
    }

    public void ReadInput(float dt, Keyboard keys, Mouse mouse)
    {
        if (Unarmed) return;
        // 휠을 한 번 길게 굴려도 첫 입력에만 전환하고, 마지막 입력부터 간격을 잰다.
        bool scrolled = mouse.scroll.ReadValue().y != 0;
        bool switchByWheel = scrolled && Time.unscaledTime >= wheelReadyAt;
        if (scrolled) wheelReadyAt = Time.unscaledTime + WheelQuietTime;

        bool equip = BowEquipped;
        if (keys.digit1Key.wasPressedThisFrame || keys.numpad1Key.wasPressedThisFrame) equip = true;
        else if (keys.digit2Key.wasPressedThisFrame || keys.numpad2Key.wasPressedThisFrame) equip = false;
        else if (switchByWheel) equip = !BowEquipped;
        if (BowEquipped != equip)
        {
            // 무기를 바꿔도 이미 휘두른 검의 남은 시간은 유지한다.
            if (swing >= 0) cutRecovery = (1 - swing) * SwingDuration[cutIndex];
            BowEquipped = equip;
            CancelInput();
            idleTime = 0;
            swing = -1;
            cutIndex = -1;
            draw = .74f;
        }
        if (mouse.leftButton.wasPressedThisFrame)
        {
            if (BowEquipped) drawing = true;
            else queuedCut = true;
        }

        // 시위를 놓는 순간에도 같은 조준 방향으로 쏘고, 발사 후에는 부드럽게 시야를 넓힌다.
        aim = MoveTowards(aim, drawing ? 1 : 0, dt / (drawing ? .28f : .16f));
    }

    public float ApplyHitStop(float dt)
    {
        // 타격 순간에도 시점과 회피 입력은 받는다.
        if (stop > 0)
        {
            float frozen = Min(dt, stop);
            stop -= frozen;
            dt -= frozen * .92f;
        }
        return dt;
    }

    public void Tick(float dt, PlayerMotor player, bool holding)
    {
        if (Unarmed) return;
        hit = MoveTowards(hit, 0, dt * 7);
        if (boss.BowImpact > 0)
        {
            impact = boss.BowImpact;
            hit = 1;
            if (impact > .8f) stop = encounter.ArrowHitStop;
        }
        draw = MoveTowards(draw, 0, dt * 3.8f);
        release = MoveTowards(release, 0, dt / NockTime);
        cutRecovery = Max(0, cutRecovery - dt);
        if (player.Health <= 0) return;

        if (!BowEquipped) Slash(dt, player);
        else if (drawing && release <= 0 && holding)
            pull = MoveTowards(pull, 1, dt / DrawTime);
    }

    /// <summary>그 프레임의 시점과 활 자세가 확정된 뒤 화살을 발사한다.</summary>
    public void ReleaseArrow(PlayerMotor player)
    {
        if (!drawing) return;
        drawing = false;
        if (player.Health > 0 && release <= 0)
        {
            boss.Shoot(eye.position, eye.forward, bow.ArrowTip, pull);
            release = 1;
            bow.Pose(0, release, 0, player.Step, 0, Vector2.zero);
        }
        pull = 0;
    }

    void Slash(float dt, PlayerMotor player)
    {
        if (swing < 0)
        {
            idleTime += dt;
            if (!queuedCut || cutRecovery > 0) return;
            if (idleTime > .48f) cutIndex = -1;
            queuedCut = false;
            idleTime = draw = 0;
            cutIndex = (cutIndex + 1) % sword.CutCount;
            swing = 0;
            sound.Play("swing");
        }
        // 다섯 동작 모두 검이 화면 중앙을 지나는 16프레임에 판정을 맞춘다.
        const float contact = 16f / 43;
        float last = swing;
        swing += dt / SwingDuration[cutIndex];
        if (last < contact && swing >= contact)
        {
            Vector3 forward = Quaternion.Euler(player.Pitch, player.Yaw, 0) * Vector3.forward;
            bool amplified = encounter.AmplifyStrike;
            var origin = player.Position + Vector3.up * PlayerMotor.EyeHeight;
            if (boss.Strike(origin, forward, cutIndex == sword.CutCount - 1, out bool heavy))
            {
                swing = contact;
                hit = 1;
                impact = amplified ? (heavy ? 1.15f : .83f) : (heavy ? 1 : .46f);
                float pause = amplified ? (heavy ? .068f : .04f) : (heavy ? .048f : .014f);
                stop = Max(stop, pause);
            }
        }
        if (swing >= 1) swing = -1;
    }

    public void Pose(float step, float moving, Vector2 look, float rush)
    {
        if (Unarmed) return;
        Show(true);
        if (bow.gameObject.activeSelf)
            bow.Pose(pull, release, draw * draw, step, moving, look);
        else sword.Pose(swing, cutIndex, step, moving, look, rush, draw * draw);
    }
}
