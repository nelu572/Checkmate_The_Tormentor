using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>한 판의 진행 상태와 플레이어, 보스, 연출의 갱신 순서를 관리한다.</summary>
public sealed class Duel : MonoBehaviour
{
    public enum State { Intro, Fighting, PhaseHit, Phase, Paused, Ending, DodgeResult }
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
        court.Build(sky, SceneCut.Training);
        boundary = court.BuildBoundary();
        shots = new DuelCamera(view, bossRoot, gameObject.AddComponent<Volume>(), DuelImpulse.Create());

        effects = gameObject.AddComponent<CombatEffects>();
        effects.Build();

        var definition = SceneCut.Training ? null : BossCatalog.Get(SceneCut.Boss);
        sound = gameObject.AddComponent<CombatAudio>();
        sound.Build(definition);

        var context = new BossContext(bossRoot, shots, effects, sound);
        encounter = definition == null ? new TrainingRange(context) : definition.Create(context);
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
        if (definition != null)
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
            sound.SetPaused(true);
        }
        else if (Current == State.Paused) sound.SetPaused(false);

        Current = state;
        encounter.OnStateChanged(state);
        bool playing = state is not (State.Paused or State.Ending or State.DodgeResult);
        bool firstPerson = (state == State.Paused ? pausedFrom : state) is State.Fighting or State.PhaseHit;
        boundary.SetActive(firstPerson);
        weapons.Show(firstPerson || (state == State.Ending && player.Health == 0));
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
        if (!SceneCut.Retry && !SceneCut.Training)
        {
            Change(State.Intro);
            encounter.Intro(0, 0, player.Position);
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
        player.Position = encounter.BeginPhase(player.Position, fromHit);
        if (skip) Cinematic(0, true);
    }

    /// <summary>등장과 페이즈 전환을 재생하며 건너뛰어도 같은 전투 상태로 복귀한다.</summary>
    void Cinematic(float dt, bool skip)
    {
        effects.Tick(dt);
        if (Current == State.Phase)
        {
            player.Position = encounter.AdvancePhase(dt, player.Position, skip);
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
                encounter.Intro(previous, elapsed, player.Position);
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
            FinishDuel(dt);
            return;
        }

        if (Current == State.DodgeResult)
        {
            var choice = ui.DodgeChoice(dt);
            if (choice == DuelUI.DodgeAction.None) return;

            var range = (TrainingRange)boss;
            range.SetMode(player, choice == DuelUI.DodgeAction.Retry);
            weapons.SetUnarmed(range.Dodging);
            Change(State.Fighting);
            Present(0, Vector2.zero);
            return;
        }

        if (Current == State.Paused)
        {
            var choice = ui.PauseChoice(keys?.escapeKey.wasPressedThisFrame == true);
            if (choice == DuelUI.PauseAction.Resume)
            {
                Change(pausedFrom);
                if (Current == State.Intro) ui.Cinematic(elapsed / BossEncounter.IntroDuration, false);
                if (Current == State.Phase) ui.Cinematic(encounter.PhaseProgress, true);
            }
            else if (choice == DuelUI.PauseAction.Retry) cut.To(SceneCut.Game, true);
            else if (choice == DuelUI.PauseAction.Main) cut.To(SceneCut.Main);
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
        Vector2 look = mouse.delta.ReadValue() * Lerp(1, GameSettings.AimSensitivity / 100f, weapons.AimWeight);
        if (GameSettings.InvertY) look.y = -look.y;
#if UNITY_WEBGL && !UNITY_EDITOR
        if (!wasLocked || !pointerLocked) look = Vector2.zero;
#endif
        Fight(weapons.ApplyHitStop(dt), keys, mouse, look);
    }

    /// <summary>화살이나 검으로 페이즈 전환이 시작되면 같은 프레임의 후속 판정을 중단한다.</summary>
    void Fight(float dt, Keyboard keys, Mouse mouse, Vector2 look)
    {
        var range = boss as TrainingRange;
        float moving = 0;
        if (range == null || !range.Waiting)
        {
            player.Turn(look);
            Vector3 input = new((keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0), 0,
                (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0));
            moving = player.Move(dt, input, keys.leftShiftKey.wasPressedThisFrame,
                keys.spaceKey.wasPressedThisFrame, weapons.AimWeight);
        }
        if (range != null && range.UpdateClock(dt, player, keys.eKey.wasPressedThisFrame))
        {
            weapons.SetUnarmed(range.Dodging);
            moving = 0;
        }
        int damage = boss.Tick(dt, player.Position, player.Evading);
        effects.Tick(dt);
        if (boss.Transitioning)
        {
            PhaseHit();
            return;
        }

        encounter.TickEffects(dt);
        player.ResolveDamage(dt, damage, boss is TrainingRange);
        weapons.Tick(dt, player, mouse.leftButton.isPressed);
        if (boss.Transitioning)
        {
            PhaseHit();
            return;
        }

        Present(moving, look);
        if (range != null && range.FallTime >= DuelCamera.FallDuration)
        {
            Change(State.DodgeResult);
            ui.OpenDodgeResult(range);
            return;
        }
        if (mouse.leftButton.wasReleasedThisFrame) weapons.ReleaseArrow(player);
        if (player.Health > 0 && boss.Health > 0) return;

        elapsed = 0;
        SceneCut.Last = (player.Health > 0, fightTime, player.Health, CeilToInt(boss.Health * 100));
        Change(State.Ending);
        if (player.Health == 0)
        {
            effects.ClearWarnings();
            effects.StopArrow();
            shots.BeginDefeat(player, encounter.DefeatFocus);
            sound.PlayDefeat();
            return;
        }

        shots.Grade();
        effects.ResetEffects();
        sound.Play("victory");
    }

    /// <summary>패배 직후에는 판정 없이 손동작과 파편만 느리게 재생하고 실제 시간에 맞춰 시점을 낮춘다.</summary>
    void FinishDuel(float dt)
    {
        float previous = elapsed;
        elapsed += dt;
        bool lost = player.Health == 0;
        float step = lost ? dt * SmoothStep(.1f, 1, InverseLerp(.12f, .3f, elapsed)) : dt;
        encounter.Finish(elapsed, step);
        effects.Tick(step);
        if (lost)
        {
            shots.Fall(player, elapsed, true);
            if (previous < DuelCamera.Landing)
            {
                weapons.LowerOnDefeat(step, elapsed / DuelCamera.Landing);
                if (elapsed >= DuelCamera.Landing) sound.Play("step", .8f);
            }
        }
        else FrameVictory(dt);
        if (elapsed >= (lost ? DuelCamera.DefeatDuration : 2)) cut.To(SceneCut.Result);
    }

    void FrameVictory(float dt)
    {
        Vector3 origin = encounter.VictoryOrigin;
        Vector3 focus = origin + bossRoot.rotation * new Vector3(0, .8f, 1.8f);
        Vector3 end = origin + bossRoot.rotation * new Vector3(-6, 8.8f, 14);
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
