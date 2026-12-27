using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>한 판의 진행 상태와 1인칭 플레이어 조작을 관리한다.</summary>
public sealed class Duel : MonoBehaviour
{
    public enum State { Title, Intro, Fighting, Phase, Paused, Ending, Victory, Defeat }
    public State Current { get; private set; }

    [SerializeField] Camera view;
    [SerializeField] Blade sword;
    [SerializeField] TormentorRig rig;
    [SerializeField] Court court;
    [SerializeField] Shader sky;
    [SerializeField, Range(.1f, .3f), Tooltip("우클릭 직후 공격을 받아치는 시간(초)")]
    float parryWindow = .20f;

    const float IntroDuration = 4.1f;
    const float DashDelay = .88f;
    const float DashDuration = .18f;
    const float JumpDuration = .55f;
    const float JumpHeight = 1.1f;
    static readonly float[] SwingDuration = { .32f, .30f, .36f, .31f, .42f };
    static readonly Vector2[] CutDirection = { new(-1, 1), new(1, -.45f), new(0, 1), new(-.55f, -1), new(1, 1) };
    Tormentor boss;
    CombatEffects effects;
    CombatAudio sound;
    DuelUI ui;
    DuelCamera shots;
    State pausedFrom;
    Vector3 position, dashDirection;
    float jumpRemaining;
    float yaw, pitch, dash, cooldown, evade, swing, step, hurt, hit, stop, elapsed, knockback;
    int health, cutIndex;
    float buffer, idleTime, guard, parryFlash, draw, impact;
    bool ready;

    void Awake()
    {
        Application.targetFrameRate = 120;
        court.Build(sky);
        shots = new DuelCamera(view, rig, gameObject.AddComponent<Volume>());

        effects = gameObject.AddComponent<CombatEffects>();
        effects.Build();
        sound = gameObject.AddComponent<CombatAudio>();
        sound.Build();
        boss = rig.gameObject.AddComponent<Tormentor>();
        boss.Setup(rig, effects, sound);
        sword.Build();
        ui = gameObject.AddComponent<DuelUI>();
        ui.Build();
        OpenTitle();
    }

    void OpenTitle()
    {
        boss.ResetBoss();
        rig.transform.rotation = Quaternion.Euler(0, 196, 0);
        effects.ResetEffects();
        shots.Grade();
        elapsed = 0;
        FrameTitle();
        Change(State.Title);
    }

    void FrameTitle()
    {
        Vector3 eye = new(0, 2.12f + .08f * Sin(elapsed * .6f), -12.2f);
        view.fieldOfView = 54;
        view.transform.SetPositionAndRotation(eye, Quaternion.Euler(-12.2f, -17 + Sin(elapsed * .26f), 0));
        rig.Sample(TormentorRig.Motion.Idle, elapsed * TormentorRig.Fps % rig.Frames(TormentorRig.Motion.Idle));
    }

    void Change(State state)
    {
        if (state == State.Paused) pausedFrom = Current;
        Current = state;
        bool playing = state is State.Fighting or State.Intro or State.Phase;
        sword.gameObject.SetActive(state == State.Fighting || state == State.Paused && pausedFrom == State.Fighting);
        ui.Show(state);
        Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !playing;
    }

    void BeginDuel()
    {
        boss.ResetBoss();
        effects.ResetEffects();
        health = 100;
        yaw = dash = cooldown = evade = step = hurt = elapsed = knockback = 0;
        pitch = -11;
        jumpRemaining = 0;
        ResetWeapon();
        position = new Vector3(0, 0, -14);
        shots.Grade();
        if (Current == State.Title)
        {
            Change(State.Intro);
            rig.Sample(TormentorRig.Motion.Walk, 37, true);
            shots.Opening(0);
            sound.Play("windup");
        }
        else EnterFight();
    }

    void ResetWeapon()
    {
        swing = guard = -1;
        cutIndex = -1;
        buffer = idleTime = parryFlash = hit = impact = stop = 0;
        ready = false;
    }

    void EnterFight()
    {
        elapsed = 0;
        draw = 1;
        Change(State.Fighting);
        sound.Play("start");
        Present(0, Vector2.zero);
    }

    /// <summary>등장과 포효를 원래 모션에 맞춰 재생하며 건너뛰어도 같은 전투 상태로 복귀한다.</summary>
    void Cinematic(float dt, bool skip)
    {
        if (skip) sound.Stop();
        effects.Tick(dt);
        if (Current == State.Phase)
        {
            if (skip) boss.FinishRoar();
            else boss.Tick(dt, position, false, parryWindow);
            if (boss.Transitioning)
            {
                shots.Roar(boss.RoarProgress, boss.Tremor);
                ui.Cinematic(boss.RoarProgress, true);
                return;
            }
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
        effects.ResetEffects();
        EnterFight();
    }

    void Update()
    {
        float dt = Min(Time.unscaledDeltaTime, .06f);
        var mouse = Mouse.current;
        var keys = Keyboard.current;
        if (Current == State.Ending)
        {
            elapsed += dt;
            boss.Finish(elapsed);
            effects.Tick(dt);
            FrameResult(dt);
            if (elapsed >= (health > 0 ? 2 : 1.2f))
                Change(health > 0 ? State.Victory : State.Defeat);
            return;
        }

        if (Current == State.Title)
        {
            elapsed += dt;
            FrameTitle();
        }
        if (keys == null || mouse == null) return;
        if (Current is State.Intro or State.Phase)
        {
            if (keys.escapeKey.wasPressedThisFrame) Change(State.Paused);
            else Cinematic(dt, keys.spaceKey.wasPressedThisFrame);
            return;
        }
        if (Current != State.Fighting)
        {
            int hover = ui.Hover(mouse.position.ReadValue());
            bool click = mouse.leftButton.wasPressedThisFrame;
            if (keys.enterKey.wasPressedThisFrame || (click && hover == 1)
                || (Current == State.Paused && keys.escapeKey.wasPressedThisFrame)
                || (Current is State.Victory or State.Defeat && keys.rKey.wasPressedThisFrame))
            {
                if (Current == State.Paused)
                {
                    Change(pausedFrom);
                    if (Current == State.Intro) ui.Cinematic(elapsed / IntroDuration, false);
                    if (Current == State.Phase) ui.Cinematic(boss.RoarProgress, true);
                }
                else BeginDuel();
            }
            else if (hover == 2 && click)
            {
                if (Current != State.Title) OpenTitle();
                else
                {
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                }
            }
            return;
        }
        if (keys.escapeKey.wasPressedThisFrame)
        {
            Change(State.Paused);
            return;
        }

        Vector2 look = mouse.delta.ReadValue();
        yaw += look.x * .115f;
        pitch = Clamp(pitch - look.y * .115f, -83, 77);
        if (mouse.leftButton.wasPressedThisFrame) buffer = .16f;
        if (mouse.rightButton.wasPressedThisFrame && guard < 0)
        {
            draw = buffer = 0;
            swing = -1;
            guard = 0;
        }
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
        int damage = boss.Tick(dt, position, evade > 0, parryWindow);
        effects.Tick(dt);
        if (boss.Transitioning)
        {
            ResetWeapon();
            jumpRemaining = position.y = dash = evade = knockback = hurt = 0;
            effects.ResetEffects();
            Change(State.Phase);
            shots.Grade();
            shots.Roar(boss.RoarProgress, 0);
            return;
        }

        ResolveAttack(dt, damage);
        if (health > 0 && guard < 0) Slash(dt, mouse.leftButton.isPressed);
        buffer = Max(0, buffer - dt);
        Present(jumpRemaining > 0 ? 0 : Clamp01(input.magnitude), look);
        if (health > 0 && boss.Health > 0) return;

        elapsed = 0;
        Change(State.Ending);
        shots.Grade();
        effects.ResetEffects();
        sound.Play(health > 0 ? "victory" : "defeat");
    }

    /// <summary>실제 접촉 순간에 회피와 패링을 판정하고 다음 공격의 예고음을 한 번만 울린다.</summary>
    void ResolveAttack(float dt, int damage)
    {
        hurt = MoveTowards(hurt, 0, dt * 2.6f);
        hit = MoveTowards(hit, 0, dt * 7);
        parryFlash = MoveTowards(parryFlash, 0, dt * 4.5f);
        draw = MoveTowards(draw, 0, dt * 3.8f);
        if (guard >= 0)
        {
            guard += dt;
            if (guard >= parryWindow + .17f) guard = -1;
        }
        // 한 프레임 안에서 접촉 이후에 흐른 시간은 패링 판정에서 제외한다.
        if (damage > 0 && evade <= 0 && boss.Parryable && guard >= 0 && guard + boss.ContactIn <= parryWindow)
        {
            boss.Deflect();
            guard = parryWindow;
            parryFlash = 1;
            stop = .084f;
            var contact = Quaternion.Euler(pitch, yaw, 0) * new Vector3(-.065f, .015f, .73f);
            effects.Clash(position + Vector3.up * 1.72f + contact, .5f);
        }
        else if (damage > 0 && evade <= 0)
        {
            health = Max(0, health - damage);
            hurt = 1;
            knockback = 24;
            sound.Play("hurt");
        }
        bool cue = boss.ContactIn > 0 && boss.ContactIn <= parryWindow;
        if (cue && !ready) sound.Play("ready");
        ready = cue;
    }

    void FrameResult(float dt)
    {
        bool won = health > 0;
        Vector3 origin = won ? rig.LandingCenter : rig.transform.position;
        Vector3 focus = origin + rig.transform.rotation * (won ? new Vector3(0, .8f, 1.8f) : new Vector3(0, 6, 0));
        Vector3 end = origin + rig.transform.rotation * (won ? new Vector3(-6, 8.8f, 14) : new Vector3(0, 2, 18));
        float blend = 1 - Exp(-4.5f * dt);
        view.transform.position = Vector3.Lerp(view.transform.position, end, blend);
        var angle = Quaternion.Euler(0, -18, 0) * Quaternion.LookRotation(focus - end);
        view.transform.rotation = Quaternion.Slerp(view.transform.rotation, angle, blend);
        view.fieldOfView = Lerp(view.fieldOfView, 55, blend);
    }

    void Move(float dt, Vector3 input, bool requestDash, bool requestJump)
    {
        Quaternion facing = Quaternion.Euler(0, yaw, 0);
        Vector3 dir = facing * input.normalized;
        cooldown = Max(0, cooldown - dt);
        evade -= dt;
        if (requestDash && cooldown <= 0)
        {
            dashDirection = input == Vector3.zero ? facing * Vector3.forward : dir;
            dash = DashDuration;
            cooldown = DashDelay;
            evade = .29f;
            sound.Play("dash");
        }

        float burst = Min(dt, dash);
        position += dashDirection * (burst * 33) + dir * ((dt - burst) * 9.3f);
        dash -= burst;

        // 공중에서도 거신병과의 간격과 밀려나는 거리는 체스판 위에서 계산한다.
        position.y = 0;
        var offset = position - rig.transform.position;
        if (!boss.Passing && offset.magnitude < 3.65f)
            position = rig.transform.position + (offset == Vector3.zero ? rig.transform.forward : offset.normalized) * 3.65f;
        position += offset.normalized * (knockback * dt);
        knockback = MoveTowards(knockback, 0, dt * 78);
        position.x = Clamp(position.x, -23.5f, 23.5f);
        position.z = Clamp(position.z, -23.5f, 23.5f);

        if (requestJump && jumpRemaining <= 0) jumpRemaining = JumpDuration;
        jumpRemaining = Max(0, jumpRemaining - dt);
        float t = jumpRemaining / JumpDuration;
        position.y = 4 * JumpHeight * t * (1 - t);
        if (jumpRemaining <= 0) step += dir.magnitude * dt;
    }

    void Slash(float dt, bool held)
    {
        if (swing < 0)
        {
            idleTime += dt;
            if (!held && buffer <= 0) return;
            if (idleTime > .48f) cutIndex = -1;
            idleTime = buffer = draw = 0;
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
            if (boss.Strike(position + Vector3.up * 1.72f, forward, cutIndex == sword.CutCount - 1, out bool heavy))
            {
                swing = contact;
                hit = 1;
                impact = heavy ? 1 : .46f;
                stop = heavy ? .066f : .027f;
            }
        }
        if (swing >= 1) swing = -1;
    }

    void Present(float moving, Vector2 look)
    {
        float rush = Sin(PI * dash / DashDuration);
        float kick = hit * impact;
        float shock = boss.Tremor + hurt * .65f + kick * .64f + parryFlash * .87f;
        var direction = cutIndex < 0 ? Vector2.zero : CutDirection[cutIndex];
        float slash = swing < 0 ? 0 : Sin(PI * InverseLerp(.18f, .75f, swing));
        float follow = slash * .85f - kick * 1.45f;
        float height = 1.72f + Sin(step * 18) * moving * .032f + Sin(Time.time * 61) * shock * .052f;
        view.fieldOfView = 74 + 7 * rush - kick * 2.2f + parryFlash * 3;
        view.transform.SetPositionAndRotation(position + Vector3.up * height,
            Quaternion.Euler(pitch - hurt * 3 - parryFlash * 1.7f + direction.y * follow + Cos(Time.time * 48) * shock,
                yaw + direction.x * follow, Sin(Time.time * 39) * shock - direction.x * follow));
        shots.Grade(kick, parryFlash, hurt, rush);
        // 우클릭 직후 검을 빠르게 세우고, 패링 판정이 끝나면 원래 자세로 돌아온다.
        float pose = guard < 0 ? -1 : guard < parryWindow
            ? Lerp(0, .28f, guard / .063f) : Lerp(.28f, 1, (guard - parryWindow) / .17f);
        sword.Pose(swing, cutIndex, step, moving, look, rush, pose, draw * draw);
        ui.UpdateCombat(health, boss.Health, 1 - cooldown / DashDelay, hurt, hit,
            boss.Enraged, boss.Counter, boss.Transitioning);
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused && Current is State.Fighting or State.Intro or State.Phase) Change(State.Paused);
    }
}
