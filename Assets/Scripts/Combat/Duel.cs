using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>한 판의 진행 상태와 플레이어, 보스, 연출의 갱신 순서를 관리한다.</summary>
public sealed class Duel : MonoBehaviour
{
    public enum State { Intro, Fighting, PhaseHit, Phase, Paused, Ending }
    public State Current { get; private set; }

    [SerializeField] Camera view;
    [SerializeField] Blade sword;
    [SerializeField] Transform bossRoot;
    [SerializeField] Court court;
    [SerializeField] Shader sky;

    const float PhaseHitDuration = .30f;
    PlayerMotor player;
    PlayerWeapons weapons;
    BossEncounter encounter;
    IDuelBoss boss;
    CombatEffects effects;
    CombatAudio sound;
    DuelUI ui;
    DuelCamera shots;
    GameObject boundary;
    State pausedFrom;
    SceneCut cut;
    float fightTime, elapsed;

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern bool Checkmate_HasPointerLock();
    bool pointerLocked;
#endif

    void Awake()
    {
        court.Build(sky);
        boundary = court.BuildBoundary();
        shots = new DuelCamera(view, bossRoot, gameObject.AddComponent<Volume>(), DuelImpulse.Create());

        effects = gameObject.AddComponent<CombatEffects>();
        effects.Build();

        var definition = BossCatalog.Get(SceneCut.Boss);
        sound = gameObject.AddComponent<CombatAudio>();
        sound.Build(definition);

        encounter = definition.Create(new BossContext(bossRoot, shots, effects, sound));
        boss = encounter.Boss;
        player = new PlayerMotor(boss, bossRoot, sound);
        weapons = new PlayerWeapons(sword, view.transform, sound, encounter);
        ui = gameObject.AddComponent<DuelUI>();
        cut = ui.Build(sound, boss);
        if (Application.platform == RuntimePlatform.WebGLPlayer) WarmCombatShaders(definition);
        BeginDuel();
    }

    /// <summary>첫 공격 중 브라우저가 셰이더 링크를 기다리지 않도록 전환 화면 뒤에서 준비한다.</summary>
    void WarmCombatShaders(BossDefinition definition)
    {
        var shaders = new ShaderVariantCollection();
        void Add(string name) => shaders.Add(new ShaderVariantCollection.ShaderVariant(
            Resources.Load<Shader>("Shaders/" + name), PassType.Normal));

        Add("CombatWarning");
        Add("CourtBoundary");
        Add("BladeSteel");
        foreach (var shader in definition.Shaders) Add(shader);

        shaders.WarmUp();
        Destroy(shaders);
    }

    void OnDestroy()
    {
        encounter?.Dispose();
        cut?.Dispose();
    }

    void Change(State state)
    {
        if (state == State.Paused)
        {
            pausedFrom = Current;
            weapons.CancelInput();
        }
        Current = state;
        encounter.OnStateChanged(state);
        bool playing = state is not (State.Paused or State.Ending);
        bool firstPerson = (state == State.Paused ? pausedFrom : state) is State.Fighting or State.PhaseHit;
        boundary.SetActive(firstPerson);
        weapons.Show(firstPerson);
        ui.Show(state);
        Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !playing;
    }

    void BeginDuel()
    {
        var start = encounter.Start(SceneCut.StartInPhaseTwo);
        effects.ResetEffects();
        player.Reset(start.position, start.pitch);
        weapons.Equip(start.bow);
        elapsed = 0;
        if (SceneCut.StartInPhaseTwo)
        {
            ShowPhase();
            return;
        }

        shots.Grade();
        if (!SceneCut.Retry)
        {
            Change(State.Intro);
            encounter.Intro(0, 0, player.Position, weapons.BowEquipped);
            sound.Play("windup");
        }
        else EnterFight();
    }

    void EnterFight()
    {
        elapsed = 0;
        weapons.EnterFight();
        Change(State.Fighting);
        sound.Play("start");
        Present(0, Vector2.zero);
    }

    void ShowPhase(bool fromHit = false, bool skip = false)
    {
        Change(State.Phase);
        shots.Grade();
        if (fromHit && !skip) shots.BeginPullback();
        player.Position = encounter.BeginPhase(player.Position, weapons.BowEquipped, fromHit);
        if (skip) Cinematic(0, true);
    }

    /// <summary>등장과 페이즈 전환을 재생하며 건너뛰어도 같은 전투 상태로 복귀한다.</summary>
    void Cinematic(float dt, bool skip)
    {
        effects.Tick(dt);
        if (Current == State.Phase)
        {
            player.Position = encounter.AdvancePhase(dt, player.Position, weapons.BowEquipped, skip);
            if (boss.Transitioning)
            {
                ui.Cinematic(encounter.PhaseProgress, true);
                return;
            }

            player.FaceAfterPhase(encounter.PhaseFocus);
            shots.Grade();
        }
        else
        {
            float previous = elapsed;
            elapsed += dt;
            if (!skip && elapsed < BossEncounter.IntroDuration)
            {
                encounter.Intro(previous, elapsed, player.Position, weapons.BowEquipped);
                ui.Cinematic(elapsed / BossEncounter.IntroDuration, false);
                return;
            }
            encounter.EndIntro();
        }

        if (skip) sound.Stop();
        effects.ResetEffects();
        EnterFight();
    }

    /// <summary>마지막 타격과 파편을 1인칭으로 보여 주는 동안 후속 공격과 피격을 막는다.</summary>
    void PhaseHit()
    {
        effects.ClearWarnings();
        effects.StopArrow();
        elapsed = 0;
        weapons.BeginPhaseHit();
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
            weapons.AdvancePhaseHit(dt, slow, t);
            player.FadeDash(dt);
            effects.Tick(slow);
            PosePlayer(0, Vector2.zero);
            return;
        }

        weapons.ResetAttack();
        player.PreparePhase();
        ShowPhase(fromHit: true, skip: skip);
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
            encounter.Finish(elapsed, dt);
            effects.Tick(dt);
            FrameResult(dt);
            if (elapsed >= (player.Health > 0 ? 2 : 1.2f))
                cut.To(SceneCut.Result);
            return;
        }

        if (Current == State.Paused)
        {
            int choice = keys != null && keys.escapeKey.wasPressedThisFrame ? 0 : ui.PauseChoice();
            if (choice == 0)
            {
                Change(pausedFrom);
                if (Current == State.Intro) ui.Cinematic(elapsed / BossEncounter.IntroDuration, false);
                if (Current == State.Phase) ui.Cinematic(encounter.PhaseProgress, true);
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
        encounter.Preview(keys, player.Position);
#endif
        fightTime += dt;
        weapons.ReadInput(dt, keys, mouse);
        Vector2 look = mouse.delta.ReadValue() * Lerp(1, .45f, weapons.AimWeight);
#if UNITY_WEBGL && !UNITY_EDITOR
        if (!wasLocked || !pointerLocked) look = Vector2.zero;
#endif
        player.Turn(look);
        Fight(weapons.ApplyHitStop(dt), keys, mouse, look);
    }

    /// <summary>화살이나 검으로 페이즈 전환이 시작되면 같은 프레임의 후속 판정을 중단한다.</summary>
    void Fight(float dt, Keyboard keys, Mouse mouse, Vector2 look)
    {
        Vector3 input = new((keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0), 0,
            (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0));
        float moving = player.Move(dt, input, keys.leftShiftKey.wasPressedThisFrame,
            keys.spaceKey.wasPressedThisFrame, weapons.AimWeight);
        int damage = boss.Tick(dt, player.Position, player.Evading);
        effects.Tick(dt);
        if (boss.Transitioning)
        {
            PhaseHit();
            return;
        }

        encounter.TickEffects(dt);
        player.ResolveDamage(dt, damage);
        weapons.Tick(dt, player, mouse.leftButton.isPressed);
        if (boss.Transitioning)
        {
            PhaseHit();
            return;
        }

        Present(moving, look);
        if (mouse.leftButton.wasReleasedThisFrame) weapons.ReleaseArrow(player);
        if (player.Health > 0 && boss.Health > 0) return;

        elapsed = 0;
        SceneCut.Last = (player.Health > 0, fightTime, player.Health, CeilToInt(boss.Health * 100));
        Change(State.Ending);
        shots.Grade();
        effects.ResetEffects();
        sound.Play(player.Health > 0 ? "victory" : "defeat");
    }

    void FrameResult(float dt)
    {
        bool won = player.Health > 0;
        Vector3 origin = encounter.ResultOrigin(won);
        Vector3 focus = origin + bossRoot.rotation * (won ? new Vector3(0, .8f, 1.8f) : new Vector3(0, 6, 0));
        Vector3 end = origin + bossRoot.rotation * (won ? new Vector3(-6, 8.8f, 14) : new Vector3(0, 2, 18));
        float blend = 1 - Exp(-4.5f * dt);
        view.transform.position = Vector3.Lerp(view.transform.position, end, blend);
        var angle = Quaternion.Euler(0, encounter.ResultYaw, 0) * Quaternion.LookRotation(focus - end);
        view.transform.rotation = Quaternion.Slerp(view.transform.rotation, angle, blend);
        view.fieldOfView = Lerp(view.fieldOfView, 55, blend);
    }

    void PosePlayer(float moving, Vector2 look)
    {
        encounter.ShowAim(weapons.BowEquipped);
        shots.FirstPerson(player, weapons, encounter, moving);
        weapons.Pose(player.Step, moving, look, player.Rush);
    }

    void Present(float moving, Vector2 look)
    {
        PosePlayer(moving, look);
        ui.UpdateCombat(player.Health, boss, player.DashReady, player.Hurt, weapons.Hit, weapons.BowEquipped, view);
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused && cut != null && !cut.Leaving && Current is State.Fighting or State.Intro or State.PhaseHit or State.Phase) Change(State.Paused);
    }
}
