using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>한 판의 진행 상태와 1인칭 플레이어 조작을 관리한다.</summary>
public sealed class Duel : MonoBehaviour
{
    public enum State { Intro, Fighting, PhaseHit, Phase, Paused, Ending }
    public State Current { get; private set; }

    [SerializeField] Camera view;
    [SerializeField] Blade sword;
    [SerializeField] TormentorRig rig;
    [SerializeField] Court court;
    [SerializeField] Shader sky;

    const float IntroDuration = 4.1f;
    const float PhaseHitDuration = .30f;
    public const float MoveSpeed = 9.3f;
    const float DashDelay = 1.08f;
    const float DashDuration = .18f;
    const float JumpDuration = .55f;
    const float JumpHeight = 1.1f;
    const float DrawTime = .52f;
    const float NockTime = .26f;
    const float WheelQuietTime = .18f;
    static readonly float[] SwingDuration = { .32f, .30f, .36f, .31f, .42f };
    static readonly Vector2[] CutDirection = { new(-1, 1), new(1, -.45f), new(0, 1), new(-.55f, -1), new(1, 1) };
    IDuelBoss boss;
    ICrownBoss crownBoss;
    BigRook rook;
    Tormentor giant;
    OmegaChesstron omega;
    CombatEffects effects;
    CombatAudio sound;
    DuelUI ui;
    DuelCamera shots;
    GameObject boundary;
    Bow bow;
    RageSmoke smoke;
    State pausedFrom;
    SceneCut cut;
    AttackEcho echo;
    float fightTime;
    Vector3 position, dashDirection, sweepDirection;
    float jumpRemaining, cutRecovery;
    float yaw, pitch, dash, cooldown, invulnerable, swing, step, hurt, hit, stop, elapsed, knockback;
    int health, cutIndex;
    float idleTime, draw, impact;
    float pull, release, aim;
    float wheelReadyAt;
    float AimWeight => SmoothStep(0, 1, aim);
    bool bowEquipped, drawing, queuedCut;

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern bool Checkmate_HasPointerLock();
    bool pointerLocked;
#endif

    void Awake()
    {
        court.Build(sky);
        boundary = court.BuildBoundary();
        shots = new DuelCamera(view, rig, gameObject.AddComponent<Volume>(), DuelImpulse.Create());

        effects = gameObject.AddComponent<CombatEffects>();
        effects.Build();
        sound = gameObject.AddComponent<CombatAudio>();
        sound.Build();
        if (SceneCut.Rook)
        {
            rook = new BigRook(rig.transform, effects, sound);
            boss = rook;
        }
        else if (SceneCut.Omega)
        {
            omega = new OmegaChesstron(rig.transform, effects, sound);
            boss = omega;
        }
        else
        {
            giant = rig.gameObject.AddComponent<Tormentor>();
            giant.Setup(rig, effects, sound);
            smoke = new RageSmoke(rig);
            echo = new AttackEcho(rig);
            boss = giant;
        }
        sword.Build();
        bow = Forge.Group(view.transform, "Bow", Vector3.zero).gameObject.AddComponent<Bow>();
        bow.Build();
        ui = gameObject.AddComponent<DuelUI>();
        crownBoss = boss as ICrownBoss;
        cut = ui.Build(sound, crownBoss?.PawnDurability ?? 0);
        if (Application.platform == RuntimePlatform.WebGLPlayer) WarmCombatShaders();
        BeginDuel();
    }

    /// <summary>첫 공격 중 브라우저가 셰이더 링크를 기다리지 않도록 전환 화면 뒤에서 준비한다.</summary>
    void WarmCombatShaders()
    {
        var shaders = new ShaderVariantCollection();
        void Add(string name) => shaders.Add(new ShaderVariantCollection.ShaderVariant(
            Resources.Load<Shader>("Shaders/" + name), PassType.Normal));

        Add("CombatWarning");
        Add("CourtBoundary");
        Add("BladeSteel");
        if (giant)
        {
            Add("AttackEcho");
            Add("RageSmoke");
        }
        if (giant || rook != null) Add("AttackEchoStroke");
        if (omega != null) Add("OmegaBlast");

        shaders.WarmUp();
        Destroy(shaders);
    }

    void OnDestroy()
    {
        rook?.Dispose();
        smoke?.Dispose();
        echo?.Dispose();
        cut?.Dispose();
    }

    void Change(State state)
    {
        if (state == State.Paused)
        {
            pausedFrom = Current;
            drawing = queuedCut = false;
            pull = aim = 0;
        }
        Current = state;
        if (giant && (state is State.Ending or State.Phase)) rig.LightCrown(false);
        if (state == State.Ending) omega?.EndCombat();
        bool playing = state is not (State.Paused or State.Ending);
        bool firstPerson = (state == State.Paused ? pausedFrom : state) is State.Fighting or State.PhaseHit;
        boundary.SetActive(firstPerson);
        ShowWeapon(firstPerson);
        ui.Show(state);
        Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !playing;
    }

    void ShowWeapon(bool visible)
    {
        sword.gameObject.SetActive(visible && !bowEquipped);
        bow.gameObject.SetActive(visible && bowEquipped);
    }

    void BeginDuel()
    {
        // 포효부터 시작할 때는 충격파가 닿기 전의 근거리에서 출발한다.
        position = new Vector3(0, 0, giant && SceneCut.StartInPhaseTwo ? -2 : -14);
        if (giant) giant.ResetBoss(position, SceneCut.StartInPhaseTwo);
        rook?.ResetBoss(position, SceneCut.StartInPhaseTwo);
        smoke?.Clear();
        effects.ResetEffects();
        health = 100;
        yaw = dash = cooldown = invulnerable = step = hurt = elapsed = knockback = 0;
        pitch = omega != null ? -16 : -11;
        jumpRemaining = 0;
        bowEquipped = rook == null;
        ResetWeapon();
        if (SceneCut.StartInPhaseTwo)
        {
            omega?.StartSecondPhase(position);
            ShowPhase();
            return;
        }

        shots.Grade();
        if (!SceneCut.Retry)
        {
            Change(State.Intro);
            if (giant)
            {
                rig.Sample(TormentorRig.Motion.Walk, 37, true);
                shots.Opening(0);
            }
            else if (rook != null) shots.Rook(0, false, position, 0, bowEquipped);
            else shots.OmegaOpening(0, omega.CrownPoint);
            sound.Play("windup");
        }
        else EnterFight();
    }

    void ResetWeapon()
    {
        swing = -1;
        cutRecovery = 0;
        cutIndex = -1;
        idleTime = hit = impact = stop = 0;
        pull = release = aim = 0;
        drawing = queuedCut = false;
    }

    void EnterFight()
    {
        elapsed = 0;
        draw = 1;
        Change(State.Fighting);
        sound.Play("start");
        Present(0, Vector2.zero);
    }

    void ShowPhase(bool fromHit = false)
    {
        Change(State.Phase);
        shots.Grade();
        if (fromHit) shots.BeginPullback();
        if (omega != null)
        {
            position = omega.PhasePlayer;
            omega.AdvancePhase(0, false);
            shots.OmegaSplit(omega, position, bowEquipped);
        }
        else PoseRoar();
    }

    void PoseRoar()
    {
        if (rook != null) shots.Rook(rook.RoarProgress, true, rook.PhasePlayer, rook.Tremor, bowEquipped);
        else shots.Roar(giant, bowEquipped);
    }

    float PhaseProgress => omega != null ? omega.PhaseTime / OmegaChesstron.PhaseDuration
        : rook?.RoarProgress ?? giant.RoarProgress;

    /// <summary>등장과 페이즈 전환을 재생하며 건너뛰어도 같은 전투 상태로 복귀한다.</summary>
    void Cinematic(float dt, bool skip)
    {
        effects.Tick(dt);
        if (Current == State.Phase)
        {
            Vector3 focus;
            if (omega != null)
            {
                omega.AdvancePhase(dt, skip);
                if (omega.Transitioning)
                {
                    shots.OmegaSplit(omega, position, bowEquipped);
                    ui.Cinematic(PhaseProgress, true);
                    return;
                }
                focus = omega.PhaseFocus;
            }
            else
            {
                if (!skip) boss.Tick(dt, position, false);
                else if (rook != null) rook.FinishRoar();
                else giant.FinishRoar();
                position = rook?.PhasePlayer ?? giant.PhasePlayer;
                smoke?.Tick(dt, boss.Transitioning ? SmoothStep(0, 1, InverseLerp(.33f, .46f, PhaseProgress)) : 1);
                if (boss.Transitioning)
                {
                    PoseRoar();
                    ui.Cinematic(PhaseProgress, true);
                    return;
                }
                focus = rig.transform.position + Vector3.up * 5.7f;
            }
            var forward = focus - (position + Vector3.up * 1.72f);
            yaw = Atan2(forward.x, forward.z) * Rad2Deg;
            pitch = -Atan2(forward.y, new Vector2(forward.x, forward.z).magnitude) * Rad2Deg;
            cooldown = 0;
            shots.Grade();
        }
        else if (!giant)
        {
            elapsed += dt;
            float t = elapsed / IntroDuration;
            if (!skip && t < 1)
            {
                if (rook != null) shots.Rook(t, false, position, 0, bowEquipped);
                else
                {
                    omega.Intro(elapsed);
                    shots.OmegaOpening(t, omega.CrownPoint);
                }
                ui.Cinematic(t, false);
                return;
            }
            omega?.Intro(0);
        }
        else
        {
            float prev = elapsed / IntroDuration;
            elapsed += dt;
            float t = elapsed / IntroDuration;
            if (!skip && t < 1)
            {
                if (t < .19f)
                    rig.Sample(TormentorRig.Motion.Walk, Lerp(37, 60, t / .19f));
                else
                {
                    if (prev < .19f)
                    {
                        rig.Sample(TormentorRig.Motion.Walk, 60);
                        effects.Sparks(rig.Feet[0].TransformPoint(Vector3.up * 3.06f), true);
                        sound.Play("land");
                    }
                    float frame = (t - .19f) * IntroDuration * TormentorRig.Fps;
                    rig.Sample(TormentorRig.Motion.Idle, frame % rig.Frames(TormentorRig.Motion.Idle));
                }
                shots.Opening(t);
                ui.Cinematic(t, false);
                return;
            }
            rig.Sample(TormentorRig.Motion.Idle, 0, true);
        }
        if (skip) sound.Stop();
        effects.ResetEffects();
        EnterFight();
    }

    /// <summary>마지막 타격과 파편을 1인칭으로 보여 주는 동안 후속 공격과 피격을 막는다.</summary>
    void PhaseHit()
    {
        echo?.Clear();
        effects.ClearWarnings();
        effects.StopArrow();
        elapsed = 0;
        hit = 1;
        impact = 1.25f;
        sound.Play("slam", .38f);
        Present(0, Vector2.zero);
        Change(State.PhaseHit);
        SceneCut.UnlockPhaseTwo();
    }

    void FinishHit(float dt, bool skip)
    {
        elapsed += dt;
        if (!skip && elapsed < PhaseHitDuration)
        {
            // 판정을 다시 실행하지 않고 검의 후속 동작과 파편만 천천히 진행한다.
            float t = InverseLerp(.065f, PhaseHitDuration, elapsed);
            float slow = dt * Lerp(.06f, .75f, t);
            hit = 1 - SmoothStep(0, 1, t);
            draw = SmoothStep(0, 1, t);
            aim = MoveTowards(aim, 0, dt * 5);
            dash = Max(0, dash - dt);
            if (swing >= 0) swing = Min(1, swing + slow / SwingDuration[cutIndex]);
            release = MoveTowards(release, 0, slow / NockTime);
            effects.Tick(slow);
            PosePlayer(0, Vector2.zero);
            return;
        }

        ResetWeapon();
        jumpRemaining = position.y = dash = invulnerable = knockback = hurt = 0;
        if (giant) giant.BeginRoar(position);
        omega?.BeginPhase();
        ShowPhase(!skip);
        if (skip) Cinematic(0, true);
    }

    void Update()
    {
        float dt = Min(Time.unscaledDeltaTime, .06f);
        cut.Tick(dt);
        ui.Animate(dt, cut.Leaving);
        if (cut.Leaving) return;
#if UNITY_WEBGL && !UNITY_EDITOR
        // 잠금을 얻은 프레임에는 브라우저가 커서를 중앙으로 옮긴 거리도 델타에 섞인다.
        bool wasLocked = pointerLocked;
        pointerLocked = Checkmate_HasPointerLock();
#endif
        var mouse = Mouse.current;
        var keys = Keyboard.current;
        if (Current == State.Ending)
        {
            elapsed += dt;
            boss.Finish(elapsed);
            omega?.TickBlast(dt);
            effects.Tick(dt);
            FrameResult(dt);
            if (elapsed >= (health > 0 ? 2 : 1.2f))
                cut.To(SceneCut.Result);
            return;
        }

        if (Current == State.Paused)
        {
            int choice = keys != null && keys.escapeKey.wasPressedThisFrame ? 0 : ui.PauseChoice();
            if (choice == 0)
            {
                Change(pausedFrom);
                if (Current == State.Intro) ui.Cinematic(elapsed / IntroDuration, false);
                if (Current == State.Phase) ui.Cinematic(PhaseProgress, true);
            }
            else if (choice == 1) cut.To(SceneCut.Game, true);
            else if (choice == 2) cut.To(SceneCut.Main);
            return;
        }
        if (keys != null && keys.escapeKey.wasPressedThisFrame)
        {
            Change(State.Paused);
            return;
        }
        if (Current is State.Intro or State.PhaseHit or State.Phase)
        {
            bool skip = keys != null && keys.fKey.wasPressedThisFrame;
            if (Current == State.PhaseHit) FinishHit(dt, skip);
            else Cinematic(dt, skip);
            return;
        }
        if (keys == null || mouse == null) return;
#if UNITY_EDITOR
        // 실제 폰 파괴 경로로 정면, 측면, 대각선 그로기를 각각 재생한다.
        if (giant)
        {
            if (keys.f2Key.wasPressedThisFrame) giant.PreviewWake(position, 0, 1);
            else if (keys.f3Key.wasPressedThisFrame) giant.PreviewWake(position, 1, 3);
            else if (keys.f4Key.wasPressedThisFrame) giant.PreviewWake(position, 1, 2);
        }
#endif
        fightTime += dt;
        // 휠을 한 번 길게 굴려도 첫 입력에만 전환하고, 마지막 입력부터 간격을 잰다.
        bool scrolled = mouse.scroll.ReadValue().y != 0;
        bool switchByWheel = scrolled && Time.unscaledTime >= wheelReadyAt;
        if (scrolled) wheelReadyAt = Time.unscaledTime + WheelQuietTime;

        bool equip = bowEquipped;
        if (keys.digit1Key.wasPressedThisFrame || keys.numpad1Key.wasPressedThisFrame) equip = true;
        else if (keys.digit2Key.wasPressedThisFrame || keys.numpad2Key.wasPressedThisFrame) equip = false;
        else if (switchByWheel) equip = !bowEquipped;
        if (bowEquipped != equip)
        {
            // 무기를 바꿔도 이미 휘두른 검의 남은 시간은 유지한다.
            if (swing >= 0) cutRecovery = (1 - swing) * SwingDuration[cutIndex];
            bowEquipped = equip;
            drawing = queuedCut = false;
            pull = aim = idleTime = 0;
            swing = -1;
            cutIndex = -1;
            draw = .74f;
        }
        if (mouse.leftButton.wasPressedThisFrame)
        {
            if (bowEquipped) drawing = true;
            else queuedCut = true;
        }

        // 시위를 놓는 순간에도 같은 조준 방향으로 쏘고, 발사 후에는 부드럽게 시야를 넓힌다.
        aim = MoveTowards(aim, drawing ? 1 : 0, dt / (drawing ? .28f : .16f));
        Vector2 look = mouse.delta.ReadValue() * Lerp(1, .45f, AimWeight);
#if UNITY_WEBGL && !UNITY_EDITOR
        if (!wasLocked || !pointerLocked) look = Vector2.zero;
#endif
        yaw += look.x * .115f;
        pitch = Clamp(pitch - look.y * .115f, -83, 77);

        // 타격 순간에도 시점과 회피 입력은 받는다.
        if (stop > 0)
        {
            float frozen = Min(dt, stop);
            stop -= frozen;
            dt -= frozen * .92f;
        }
        Vector3 input = new((keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0), 0,
            (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0));
        Move(dt, input, keys.leftShiftKey.wasPressedThisFrame, keys.spaceKey.wasPressedThisFrame);
        int damage = boss.Tick(dt, position, invulnerable > 0);
        effects.Tick(dt);
        if (boss.Transitioning)
        {
            PhaseHit();
            return;
        }

        echo?.Tick(dt, giant);
        if (boss.Enraged) smoke?.Tick(dt, 1);
        ResolveAttack(dt, damage);
        release = MoveTowards(release, 0, dt / NockTime);
        cutRecovery = Max(0, cutRecovery - dt);
        if (health > 0)
        {
            if (!bowEquipped)
            {
                Slash(dt);
                if (boss.Transitioning)
                {
                    PhaseHit();
                    return;
                }
            }
            else if (drawing && release <= 0 && mouse.leftButton.isPressed)
                pull = MoveTowards(pull, 1, dt / DrawTime);
        }
        Present(jumpRemaining > 0 ? 0 : Clamp01(input.magnitude), look);
        if (drawing && mouse.leftButton.wasReleasedThisFrame)
        {
            drawing = false;
            if (health > 0 && release <= 0)
            {
                boss.Shoot(view.transform.position, view.transform.forward, bow.ArrowTip, pull);
                release = 1;
                bow.Pose(0, release, 0, step, 0, Vector2.zero);
            }
            pull = 0;
        }
        if (health > 0 && boss.Health > 0) return;

        elapsed = 0;
        SceneCut.Last = (health > 0, fightTime, health, CeilToInt(boss.Health * 100));
        Change(State.Ending);
        echo?.Clear();
        smoke?.Clear();
        shots.Grade();
        effects.ResetEffects();
        sound.Play(health > 0 ? "victory" : "defeat");
    }

    /// <summary>화살 명중 효과와 무적 시간을 반영한 피격 처리를 담당한다.</summary>
    void ResolveAttack(float dt, int damage)
    {
        hurt = MoveTowards(hurt, 0, dt * 2.6f);
        hit = MoveTowards(hit, 0, dt * 7);
        if (boss.BowImpact > 0)
        {
            impact = boss.BowImpact;
            hit = 1;
            if (impact > .8f) stop = omega != null && omega.CounterFlash == 1 ? .065f : .03f;
        }
        draw = MoveTowards(draw, 0, dt * 3.8f);

        if (damage > 0 && invulnerable <= 0)
        {
            health = Max(0, health - damage);
            hurt = 1;
            invulnerable = .25f;
            knockback = 24;
            sweepDirection = boss.SweepDirection;
            if (sweepDirection != Vector3.zero)
            {
                // 팔을 따라 옆으로 밀되 거신병 안쪽으로 끌려가지 않게 바깥 방향을 섞는다.
                Vector3 away = position - rig.transform.position;
                away.y = 0;
                sweepDirection = (Vector3.ProjectOnPlane(sweepDirection, away) + away.normalized * .65f).normalized;
                knockback = 30;
            }
            sound.Play("hurt");
        }
    }

    void FrameResult(float dt)
    {
        bool won = health > 0;
        Vector3 origin = omega != null ? omega.Center : won ? rook?.LandingCenter ?? rig.LandingCenter : rig.transform.position;
        Vector3 focus = origin + rig.transform.rotation * (won ? new Vector3(0, .8f, 1.8f) : new Vector3(0, 6, 0));
        Vector3 end = origin + rig.transform.rotation * (won ? new Vector3(-6, 8.8f, 14) : new Vector3(0, 2, 18));
        float blend = 1 - Exp(-4.5f * dt);
        view.transform.position = Vector3.Lerp(view.transform.position, end, blend);
        var angle = Quaternion.Euler(0, omega != null ? 0 : -18, 0) * Quaternion.LookRotation(focus - end);
        view.transform.rotation = Quaternion.Slerp(view.transform.rotation, angle, blend);
        view.fieldOfView = Lerp(view.fieldOfView, 55, blend);
    }

    void Move(float dt, Vector3 input, bool requestDash, bool requestJump)
    {
        Quaternion facing = Quaternion.Euler(0, yaw, 0);
        Vector3 dir = facing * input.normalized;
        cooldown = Max(0, cooldown - dt);
        invulnerable -= dt;
        if (requestDash && cooldown <= 0)
        {
            dashDirection = input == Vector3.zero ? facing * Vector3.forward : dir;
            dash = DashDuration;
            cooldown = DashDelay;
            invulnerable = Max(invulnerable, .22f);
            sound.Play("dash");
        }

        float burst = Min(dt, dash);
        float stride = Lerp(1, .5f, AimWeight);
        position += dashDirection * (burst * 33) + dir * ((dt - burst) * MoveSpeed * stride);
        dash -= burst;

        // 공중에서도 거신병과의 간격과 밀려나는 거리는 체스판 위에서 계산한다.
        position.y = 0;
        Vector3 push = sweepDirection != Vector3.zero ? sweepDirection : (position - rig.transform.position).normalized;
        position += push * (knockback * dt);
        position = boss.KeepClear(position);
        knockback = MoveTowards(knockback, 0, dt * 78);
        position = Court.ClampPlayer(position);

        if (requestJump && jumpRemaining <= 0) jumpRemaining = JumpDuration;
        jumpRemaining = Max(0, jumpRemaining - dt);
        float t = jumpRemaining / JumpDuration;
        position.y = 4 * JumpHeight * t * (1 - t);
        if (jumpRemaining <= 0) step += dir.magnitude * dt * stride;
    }

    void Slash(float dt)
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
            Vector3 forward = Quaternion.Euler(pitch, yaw, 0) * Vector3.forward;
            bool down = rook != null && rook.Fallen;
            if (boss.Strike(position + Vector3.up * 1.72f, forward, cutIndex == sword.CutCount - 1, out bool heavy))
            {
                swing = contact;
                hit = 1;
                impact = down ? (heavy ? 1.15f : .83f) : (heavy ? 1 : .46f);
                float pause = down ? (heavy ? .068f : .04f) : (heavy ? .048f : .014f);
                stop = Max(stop, pause);
            }
        }
        if (swing >= 1) swing = -1;
    }

    void PosePlayer(float moving, Vector2 look)
    {
        if (giant) rig.LightCrown(bowEquipped && giant.CrownOpen);
        float rush = Sin(PI * dash / DashDuration);
        float kick = hit * impact;
        float shake = omega != null ? Lerp(1, .28f, AimWeight) : 1;
        float shock = (boss.Tremor + hurt * .65f + kick * .64f) * shake;
        var direction = cutIndex < 0 ? Vector2.zero : CutDirection[cutIndex];
        float slash = swing < 0 ? 0 : Sin(PI * InverseLerp(.18f, .75f, swing));
        float follow = slash * .85f - kick * 1.45f;
        float height = 1.72f + Sin(step * 18) * moving * .032f + Sin(Time.time * 61) * shock * .052f;
        view.fieldOfView = (bowEquipped ? Lerp(79, omega != null ? 71 : 65, AimWeight) : 74) + 7 * rush - kick * 2.2f;
        view.transform.SetPositionAndRotation(position + Vector3.up * height,
            Quaternion.Euler(pitch - hurt * 3 * shake + direction.y * follow + Cos(Time.time * 48) * shock,
                yaw + direction.x * follow, Sin(Time.time * 39) * shock - direction.x * follow));
        var localDash = Quaternion.Euler(0, -yaw, 0) * dashDirection;
        shots.Combat(kick, hurt, rush, new Vector2(localDash.x, localDash.z));
        ShowWeapon(true);
        if (bow.gameObject.activeSelf)
            bow.Pose(pull, release, draw * draw, step, moving, look);
        else sword.Pose(swing, cutIndex, step, moving, look, rush, draw * draw);
    }

    void Present(float moving, Vector2 look)
    {
        PosePlayer(moving, look);
        float dashReady = 1 - cooldown / DashDelay;
        if (rook != null) ui.UpdateRook(health, rook, dashReady, hurt, hit, bowEquipped, view);
        else ui.UpdateCombat(health, crownBoss, dashReady, hurt, hit, bowEquipped, view);
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused && cut != null && !cut.Leaving && Current is State.Fighting or State.Intro or State.PhaseHit or State.Phase) Change(State.Paused);
    }
}
