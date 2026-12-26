using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

/// <summary>한 판의 진행 상태와 1인칭 플레이어 조작을 관리한다.</summary>
public sealed class Duel : MonoBehaviour
{
    public enum State { Title, Fighting, Paused, Ending, Victory, Defeat }
    public State Current { get; private set; }

    [SerializeField] Camera view;
    [SerializeField] Blade sword;
    [SerializeField] TormentorRig rig;
    [SerializeField] Court court;
    [SerializeField] Shader sky;

    const float DashDelay = .88f;
    const float DashDuration = .18f;
    const float SwingDuration = .43f;
    Tormentor boss;
    CombatEffects effects;
    CombatAudio sound;
    DuelUI ui;
    Vector3 position, dashDirection;
    float yaw, pitch, dash, cooldown, evade, swing, step, hurt, hit, stop, elapsed, knockback;
    int health, side;
    bool buffered;

    void Awake()
    {
        Application.targetFrameRate = 120;
        court.Build(sky);
        var volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        var bloom = volume.profile.Add<Bloom>();
        bloom.intensity.Override(.29f);
        bloom.threshold.Override(.96f);
        bloom.scatter.Override(.54f);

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
        elapsed = 0;
        FrameTitle();
        Change(State.Title);
    }

    void FrameTitle()
    {
        Vector3 eye = new(0, 2.12f + .08f * Sin(elapsed * .6f), -12.2f);
        view.fieldOfView = 54;
        view.transform.SetPositionAndRotation(eye, Quaternion.Euler(-12.2f, -17 + Sin(elapsed * .26f), 0));
        rig.Pose("idle", 0, 0, 0, 0);
    }

    void Change(State state)
    {
        Current = state;
        bool playing = state == State.Fighting;
        sword.gameObject.SetActive(playing || state == State.Paused);
        ui.Show(state);
        Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !playing;
    }

    void BeginDuel()
    {
        boss.ResetBoss();
        effects.ResetEffects();
        health = 100;
        side = -1;
        yaw = dash = cooldown = evade = step = hurt = hit = stop = elapsed = knockback = 0;
        pitch = -11;
        swing = -1;
        buffered = false;
        position = new Vector3(0, 0, -14);
        Change(State.Fighting);
        sound.Play("start");
        Present(0, Vector2.zero);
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
        if (Current != State.Fighting)
        {
            int hover = ui.Hover(mouse.position.ReadValue());
            bool click = mouse.leftButton.wasPressedThisFrame;
            if (keys.enterKey.wasPressedThisFrame || (click && hover == 1)
                || (Current == State.Paused && keys.escapeKey.wasPressedThisFrame)
                || (Current is State.Victory or State.Defeat && keys.rKey.wasPressedThisFrame))
            {
                if (Current == State.Paused) Change(State.Fighting);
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
        if (mouse.leftButton.wasPressedThisFrame) buffered = true;
        // 타격 순간에도 시점과 회피 입력은 받는다.
        if (stop > 0)
        {
            stop -= dt;
            dt *= .12f;
        }
        Vector3 input = new((keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0), 0,
            (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0));
        Move(dt, input, keys.leftShiftKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame);
        int damage = boss.Tick(dt, position);
        effects.Tick(dt);
        hurt = MoveTowards(hurt, 0, dt * 2.6f);
        hit = MoveTowards(hit, 0, dt * 7.5f);
        if (damage > 0 && evade <= 0)
        {
            health = Max(0, health - damage);
            hurt = 1;
            knockback = 24;
            sound.Play("hurt");
        }
        if (health > 0) Slash(dt, mouse.leftButton.isPressed);
        Present(Clamp01(input.magnitude), look);
        if (health > 0 && boss.Health > 0) return;

        elapsed = 0;
        Change(State.Ending);
        effects.ResetEffects();
        sound.Play(health > 0 ? "victory" : "defeat");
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

    void Move(float dt, Vector3 input, bool requestDash)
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
        step += dir.magnitude * dt;
        var offset = position - rig.transform.position;
        if (offset.magnitude < 3.65f)
            position = rig.transform.position + offset.normalized * 3.65f;
        position += offset.normalized * (knockback * dt);
        knockback = MoveTowards(knockback, 0, dt * 78);
        position.x = Clamp(position.x, -23.5f, 23.5f);
        position.z = Clamp(position.z, -23.5f, 23.5f);
    }

    void Slash(float dt, bool held)
    {
        if (swing < 0 && (held || buffered))
        {
            buffered = false;
            side = -side;
            swing = 0;
            sound.Play("swing");
        }
        if (swing < 0) return;
        float last = swing;
        swing += dt / SwingDuration;
        if (last < .37f && swing >= .37f)
        {
            Vector3 forward = Quaternion.Euler(pitch, yaw, 0) * Vector3.forward;
            if (boss.Strike(position + Vector3.up * 1.72f, forward))
            {
                hit = 1;
                stop = .043f;
            }
        }
        if (swing >= 1) swing = -1;
    }

    void Present(float moving, Vector2 look)
    {
        float rush = Sin(PI * dash / DashDuration);
        float shock = boss.Tremor + hurt * .65f + hit * .3f;
        float height = 1.72f + Sin(step * 18) * moving * .032f + Sin(Time.time * 61) * shock * .075f;
        view.fieldOfView = 74 + 7 * rush;
        view.transform.SetPositionAndRotation(position + Vector3.up * height,
            Quaternion.Euler(pitch - hurt * 3 + Cos(Time.time * 48) * shock, yaw, Sin(Time.time * 39) * shock));
        sword.Pose(swing, side, step, moving, look, rush);
        ui.UpdateCombat(health, boss.Health, 1 - cooldown / DashDelay, hurt, hit, boss.Danger);
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused && Current == State.Fighting) Change(State.Paused);
    }
}
