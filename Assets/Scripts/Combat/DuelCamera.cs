using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

/// <summary>컷신 카메라의 이동과 전투 중 시점 효과를 적용한다.</summary>
public sealed class DuelCamera
{
    internal const float FallDuration = .55f;
    internal const float Landing = .42f;
    internal const float DefeatDuration = 1.8f;
    readonly Camera view;
    readonly Transform root;
    readonly Bloom bloom;
    readonly Vignette vignette;
    readonly ColorAdjustments color;
    readonly ChromaticAberration fringe;
    readonly DuelImpulse ink;
    Vector2 momentum; // 카메라 기준 좌우·전후 대시의 여운
    Pose lastHit;
    float hitFov, pullback, orbit;
    Vector3 defeatSlide;
    float defeatYaw, defeatPitch, defeatFov;

    public DuelCamera(Camera view, Transform root, Volume volume, DuelImpulse ink = null)
    {
        this.view = view;
        this.root = root;
        this.ink = ink;
        volume.isGlobal = true;
        var profile = volume.profile;
        bloom = profile.Add<Bloom>();
        bloom.threshold.Override(.96f);
        bloom.scatter.Override(.54f);
        vignette = profile.Add<Vignette>();
        vignette.smoothness.Override(.46f);
        color = profile.Add<ColorAdjustments>();
        fringe = profile.Add<ChromaticAberration>();
        Grade();
    }

    void ClearImpulse()
    {
        momentum = Vector2.zero;
        if (ink) ink.enabled = false;
    }

    public void Grade()
    {
        pullback = 0;
        ClearImpulse();
        ApplyGrade(0, 0, 0);
    }

    public void BeginPullback()
    {
        lastHit = new Pose(view.transform.position, view.transform.rotation);
        hitFov = view.fieldOfView;
        orbit = 0;
        pullback = 1;
    }

    internal void FirstPerson(PlayerMotor player, PlayerWeapons weapons, BossEncounter encounter, float moving)
    {
        if (encounter is TrainingRange { Lives: 0 } range)
        {
            Fall(player, range.FallTime, false);
            return;
        }

        float kick = weapons.Kick;
        float rush = player.Rush;
        var aim = encounter.Aim;
        float strength = GameSettings.Shake;
        float shake = Lerp(1, aim.shake, weapons.AimWeight) * strength;
        float shock = (encounter.Boss.Tremor + player.Hurt * .65f + kick * .64f) * shake;
        var offset = weapons.SwingOffset * strength;
        float height = PlayerMotor.EyeHeight + Sin(player.Step * 18) * moving * .032f * strength + Sin(Time.time * 61) * shock * .052f;
        // 기본 화각을 바꿔도 보스별로 조준할 때 좁아지는 비율은 유지한다.
        float baseFov = GameSettings.Fov;
        if (weapons.BowEquipped) baseFov = Lerp(baseFov, aim.fov * baseFov / 79f, weapons.AimWeight);
        view.fieldOfView = baseFov + 7 * rush * strength - kick * 2.2f * strength;
        view.transform.SetPositionAndRotation(player.Position + Vector3.up * height,
            Quaternion.Euler(player.Pitch - player.Hurt * 3 * shake + offset.y + Cos(Time.time * 48) * shock,
                player.Yaw + offset.x, Sin(Time.time * 39) * shock - offset.x));
        var localDash = player.LocalDash;
        Combat(kick, player.Hurt, rush, new Vector2(localDash.x, localDash.z));
    }

    /// <summary>마지막 타격의 시점과 착지 후 올려다볼 상체를 고정한다.</summary>
    internal void BeginDefeat(PlayerMotor player, Vector3 focus)
    {
        ClearImpulse();
        lastHit = new Pose(view.transform.position, view.transform.rotation);
        hitFov = view.fieldOfView;
        // 돌진에 깔린 경우에도 다리 너머로 상체가 보이도록 판 안에서만 밀려난다.
        Vector3 start = Court.ClampPlayer(player.Position);
        Vector3 toward = Vector3.ProjectOnPlane(focus - start, Vector3.up);
        float distance = toward.magnitude;
        Vector3 direction = distance < .5f ? Quaternion.Euler(0, player.Yaw, 0) * Vector3.forward : toward.normalized;
        Vector3 end = Court.ClampPlayer(start - direction * Max(.28f * GameSettings.Shake, 5 - distance));
        defeatSlide = end - start;

        Vector3 delta = focus - (end + Vector3.up * .52f);
        distance = new Vector2(delta.x, delta.z).magnitude;
        defeatYaw = distance < .5f ? player.Yaw : Atan2(delta.x, delta.z) * Rad2Deg;
        defeatPitch = -Clamp(Atan2(delta.y, distance) * Rad2Deg, 7, 68);
        defeatFov = Lerp(Max(84, GameSettings.Fov), 62, InverseLerp(5, 24, distance));
    }

    /// <summary>쓰러져 바닥에 닿을 때 한 번 반동을 주고, 보스전에서는 고개를 들어 상대를 본다.</summary>
    internal void Fall(PlayerMotor player, float time, bool defeat)
    {
        ClearImpulse();
        float fall = InverseLerp(defeat ? .15f : .06f, Landing, time);
        float settle = InverseLerp(Landing, FallDuration, time);
        float bounce = Sin(PI * settle);
        float recoil = Sin(PI * Clamp01(time / .26f));
        float shake = GameSettings.Shake;
        float lean = SmoothStep(0, 1, fall);

        // 점프 중이라도 같은 높이에 내려앉고 실제 플레이어 위치와 판정은 유지한다.
        Vector3 eye = defeat ? lastHit.position : player.Position + Vector3.up * PlayerMotor.EyeHeight;
        eye.y = Lerp(eye.y, .52f, fall * fall) + .075f * bounce * shake;
        if (defeat) eye += defeatSlide * SmoothStep(0, 1, time / Landing);
        else eye -= Quaternion.Euler(0, player.Yaw, 0) * Vector3.forward * (.28f * SmoothStep(0, 1, time / .22f) * shake);
        float pitch = Lerp(player.Pitch, Min(78, player.Pitch + 13), lean) - (5 * recoil + 2 * bounce) * shake;
        float roll = (-12 * lean + 2 * bounce) * shake;
        if (!defeat)
        {
            view.transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch, player.Yaw, roll));
            view.fieldOfView = GameSettings.Fov - 3 * recoil * shake;
            ApplyGrade(0, player.Hurt, 0);
            return;
        }

        float turn = SmoothStep(0, 1, InverseLerp(.15f, 1.05f, time));
        float lift = SmoothStep(0, 1, InverseLerp(Landing, 1.12f, time));
        float yaw = LerpAngle(player.Yaw, defeatYaw, turn);
        var angle = Quaternion.Euler(Lerp(pitch, defeatPitch, lift), yaw, roll * (1 - .52f * lift));
        view.transform.SetPositionAndRotation(eye, Quaternion.Slerp(lastHit.rotation, angle, time / .12f));
        view.fieldOfView = Lerp(hitFov, defeatFov, turn) - 3 * recoil * shake;
        float fade = SmoothStep(0, 1, InverseLerp(1.5f, DefeatDuration, time));
        SetGrade(.32f, .32f + .58f * fade, 9, -12 - 34 * lift - 48 * fade, .12f * recoil);
    }

    /// <summary>조준 방향을 유지하며 이동 방향으로 카메라를 기울이고 대시가 끝날 때 짧게 반동을 준다.</summary>
    void Combat(float kick, float hurt, float rush, Vector2 localDash)
    {
        float dt = Min(Time.unscaledDeltaTime, .06f);
        momentum = Vector2.Lerp(momentum, localDash * rush, 1 - Exp(-23 * dt));
        float speed = momentum.magnitude;
        float roll = -3.8f * momentum.x + 1.6f * hurt * hurt;
        view.transform.rotation *= Quaternion.AngleAxis(roll * GameSettings.Shake, Vector3.forward);
        view.fieldOfView += (2.4f * (rush - speed) + .8f * momentum.y - 2 * hurt * hurt - kick * kick) * GameSettings.Shake;

        ApplyGrade(kick, hurt, Max(speed, rush));
        ink?.Show(kick, hurt, rush, localDash);
    }

    void ApplyGrade(float hit, float hurt, float rush)
    {
        SetGrade(.32f + hit * .18f,
            .15f + hurt * .18f + rush * .13f + hit * .06f,
            5 + hit * 17 + hurt * 10 + rush * 7,
            -3 - hurt * 21 - hit * 17 - rush * 7,
            .13f * hurt + .1f * rush);
    }

    void SetGrade(float glow, float shade, float contrast, float saturation, float aberration = 0)
    {
        float strength = GameSettings.ScreenEffects;
        bool low = GameSettings.Quality == 0;
        bloom.intensity.Override(low ? 0 : glow * strength);
        vignette.intensity.Override(shade * strength);
        color.contrast.Override(contrast * strength);
        color.saturation.Override(saturation * strength);
        fringe.intensity.Override(low ? 0 : aberration * strength);
    }

    internal void Shot(Vector3 eye, Vector3 focus, float fov, float shake, float roll = 0)
    {
        ClearImpulse();
        float blend = SmoothStep(0, 1, 1 - pullback);
        if (pullback > 0)
        {
            // 몸을 관통하지 않도록 보스 둘레를 돌며 첫 컷의 거리와 높이에 맞춘다.
            Vector3 center = root.position;
            Vector3 from = Vector3.ProjectOnPlane(lastHit.position - center, Vector3.up);
            Vector3 to = Vector3.ProjectOnPlane(eye - center, Vector3.up);
            // 보스가 몸을 돌려 목표 각도가 ±180도를 지나도 같은 방향으로 이어 간다.
            orbit += DeltaAngle(orbit, Vector3.SignedAngle(from, to, Vector3.up));
            float radius = Lerp(from.magnitude, to.magnitude, blend);
            center.y = Lerp(lastHit.position.y, eye.y, blend);
            eye = center + Quaternion.AngleAxis(orbit * blend, Vector3.up) * from.normalized * radius;
            fov = Lerp(hitFov, fov, blend);
            pullback = MoveTowards(pullback, 0, Min(Time.unscaledDeltaTime, .06f) / .52f);
        }
        var angle = Quaternion.LookRotation(focus - eye);
        float pulse = Time.unscaledTime;
        // 구도를 잡는 기울기와 카메라 동선은 유지하고 진동만 조절한다.
        float tremor = shake * GameSettings.Shake;
        angle *= Quaternion.Euler(Cos(pulse * 54) * tremor, 0, roll + Sin(pulse * 39) * tremor);
        if (blend < 1) angle = Quaternion.Slerp(lastHit.rotation, angle, blend);
        view.transform.SetPositionAndRotation(eye + Vector3.up * (.07f * tremor * blend * Sin(pulse * 61)), angle);
        view.fieldOfView = fov;

        SetGrade(.38f + shake * .26f, .26f, 11, -7);
    }

    /// <summary>발과 팔의 결합을 차례로 따라가고 킹이 붙기 직전부터 착지까지 전신을 담는다.</summary>
    public void Assemble(float time, float fall)
    {
        const float Arms = .81f, Wide = 1.53f;
        const float Height = Summoning.AssemblyHeight;
        if (time < Arms)
        {
            float t = time / Arms;
            var from = root.TransformPoint(5.1f - 7.7f * t, Height + 2.5f - t, 18 - t * 3);
            float shock = time < Summoning.FeetLock ? 0 : .61f * Exp(-18 * (time - Summoning.FeetLock));
            Shot(from, root.TransformPoint(0, Height + 3.2f, 0), 47, shock, -3 + 4 * t);
            // 오프닝 대기 화면에서 첫 피격·대시에 쓰는 URP 색수차 조합도 한 번 그린다.
            if (time == 0 && Application.platform == RuntimePlatform.WebGLPlayer &&
                GameSettings.Quality > 0 && GameSettings.ScreenEffects > 0)
                fringe.intensity.Override(.001f);
            return;
        }
        if (time < Wide)
        {
            float t = InverseLerp(Arms, Wide, time);
            float follow = SmoothStep(0, 1, InverseLerp(.28f, .93f, t));
            var from = root.TransformPoint(-5 + t * 2, Height + 2.7f + follow * .5f, 13.5f);
            var focus = root.TransformPoint(Lerp(-.9f, .66f, follow), Height + Lerp(5.05f, 6.62f, follow), 0);
            float shock = time < Summoning.ChestLock ? 0 : .47f * Exp(-18 * (time - Summoning.ChestLock));
            Shot(from, focus, Lerp(47, 44, t), shock, 6 - t * 4);
            return;
        }

        float orbit = InverseLerp(Wide, Summoning.Impact, time);
        float settle = SmoothStep(0, 1, InverseLerp(Wide, Summoning.Crown, time));

        // 발이 닿을 때 포스터를 촬영한 구도와 화각에 도달한다.
        float drop = fall * fall;
        var eye = new Vector3(Lerp(3.5f, Summoning.Eye.x, orbit * (2 - orbit)), 4.4f, 17.6f);
        var wideFocus = Vector3.up * Lerp(10.8f, 9.4f, settle);
        Shot(root.TransformPoint(Vector3.Lerp(eye, Summoning.Eye, drop)),
            root.TransformPoint(Vector3.Lerp(wideFocus, Summoning.Focus, drop)),
            Lerp(61, Summoning.Fov, drop), 0, Lerp(-5, Summoning.Roll, orbit));
    }
}
