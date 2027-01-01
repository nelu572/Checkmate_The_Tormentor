using UnityEngine;

/// <summary>전투 씬에서 보스와 연출에 공통으로 제공하는 오브젝트이다.</summary>
internal readonly struct BossContext
{
    public readonly Transform Root;
    public readonly DuelCamera Camera;
    public readonly CombatEffects Effects;
    public readonly CombatAudio Sound;

    public BossContext(Transform root, DuelCamera camera, CombatEffects effects, CombatAudio sound)
    {
        Root = root;
        Camera = camera;
        Effects = effects;
        Sound = sound;
    }
}

/// <summary>공통 전투 흐름에 보스별 시작 조건, 컷신, 타격 연출을 연결하는 한 판의 구성이다.</summary>
internal abstract class BossEncounter : System.IDisposable
{
    public const float IntroDuration = 4.1f;
    protected readonly Transform root;
    protected readonly DuelCamera shots;

    protected BossEncounter(BossContext context)
    {
        root = context.Root;
        shots = context.Camera;
    }

    public abstract IDuelBoss Boss { get; }
    public abstract (Vector3 position, float pitch, bool bow) Start(bool phaseTwo);
    public abstract void Intro(float previous, float elapsed, Vector3 player);
    public virtual void EndIntro() { }

    public abstract float PhaseProgress { get; }
    public virtual Vector3 PhaseFocus => root.position + Vector3.up * 5.7f;
    public abstract Vector3 BeginPhase(Vector3 player, bool fromHit);
    public abstract Vector3 AdvancePhase(float dt, Vector3 player, bool skip);

    public virtual (float fov, float shake) Aim => (65, 1);
    public virtual float ArrowHitStop => .03f;
    public virtual bool AmplifyStrike => false;
    public virtual void OnStateChanged(Duel.State state) { }
    public virtual void TickEffects(float dt) { }
    public virtual void ShowAim(bool bow) { }

    public virtual void Finish(float elapsed, float dt) => Boss.Finish(elapsed);
    public virtual Vector3 VictoryOrigin => root.position;
    public virtual Vector3 DefeatFocus => PhaseFocus;
    public virtual float ResultYaw => -18;
    public virtual void Dispose() { }

#if UNITY_EDITOR
    public virtual void Preview(UnityEngine.InputSystem.Keyboard keys, Vector3 player) { }
#endif
}
