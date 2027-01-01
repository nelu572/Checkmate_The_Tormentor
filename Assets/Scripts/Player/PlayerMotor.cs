using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>체스판 위의 플레이어 이동, 시점 방향, 체력과 피격 반응을 관리한다.</summary>
internal sealed class PlayerMotor
{
    public const float MoveSpeed = 9.3f;
    const float DashDelay = 1.08f;
    const float DashDuration = .18f;
    const float JumpDuration = .55f;
    const float JumpHeight = 1.1f;
    public const float EyeHeight = 1.72f;

    readonly IDuelBoss boss;
    readonly Transform bossRoot;
    readonly CombatAudio sound;
    Vector3 dashDirection, sweepDirection;
    float jumpRemaining, dash, cooldown, invulnerable, knockback;

    public Vector3 Position { get; set; } // 컷신에서는 보스 연출이 플레이어의 발 위치를 지정한다.
    public float Yaw { get; private set; }
    public float Pitch { get; private set; }
    public float Step { get; private set; }
    public int Health { get; private set; }
    public float Hurt { get; private set; }
    public bool Evading => invulnerable > 0;
    public float DashReady => 1 - cooldown / DashDelay;
    public float Rush => Sin(PI * dash / DashDuration);
    public Vector3 LocalDash => Quaternion.Euler(0, -Yaw, 0) * dashDirection;

    public PlayerMotor(IDuelBoss boss, Transform bossRoot, CombatAudio sound)
    {
        this.boss = boss;
        this.bossRoot = bossRoot;
        this.sound = sound;
    }

    public void Reset(Vector3 position, float pitch)
    {
        Position = position;
        Pitch = pitch;
        Health = 100;
        Yaw = dash = cooldown = invulnerable = Step = Hurt = knockback = 0;
        jumpRemaining = 0;
    }

    public void FaceAfterPhase(Vector3 focus)
    {
        var forward = focus - (Position + Vector3.up * EyeHeight);
        Yaw = Atan2(forward.x, forward.z) * Rad2Deg;
        Pitch = -Atan2(forward.y, new Vector2(forward.x, forward.z).magnitude) * Rad2Deg;
        cooldown = 0;
    }

    public void Turn(Vector2 look)
    {
        float sensitivity = .115f * (GameSettings.Sensitivity / 100f);
        Yaw += look.x * sensitivity;
        Pitch = Clamp(Pitch - look.y * sensitivity, -83, 77);
    }

    public void FadeDash(float dt) => dash = Max(0, dash - dt);

    public void PreparePhase()
    {
        Position = new Vector3(Position.x, 0, Position.z);
        jumpRemaining = dash = invulnerable = knockback = Hurt = 0;
    }

    /// <summary>대시, 밀려남과 점프를 반영하고 카메라와 무기 흔들림에 쓸 지상 이동량을 반환한다.</summary>
    public float Move(float dt, Vector3 input, bool requestDash, bool requestJump, float aimWeight)
    {
        var position = Position;
        Quaternion facing = Quaternion.Euler(0, Yaw, 0);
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
        float stride = Lerp(1, .5f, aimWeight);
        position += dashDirection * (burst * 33) + dir * ((dt - burst) * MoveSpeed * stride);
        dash -= burst;

        // 공중에서도 보스와의 간격과 밀려나는 거리는 체스판 위에서 계산한다.
        position.y = 0;
        Vector3 push = sweepDirection != Vector3.zero ? sweepDirection : (position - bossRoot.position).normalized;
        position += push * (knockback * dt);
        position = boss.KeepClear(position);
        knockback = MoveTowards(knockback, 0, dt * 78);
        position = Court.ClampPlayer(position);

        if (requestJump && jumpRemaining <= 0) jumpRemaining = JumpDuration;
        jumpRemaining = Max(0, jumpRemaining - dt);
        float t = jumpRemaining / JumpDuration;
        position.y = 4 * JumpHeight * t * (1 - t);
        if (jumpRemaining <= 0) Step += dir.magnitude * dt * stride;
        Position = position;
        return jumpRemaining > 0 ? 0 : Clamp01(input.magnitude);
    }

    public void ResolveDamage(float dt, int damage, bool practice)
    {
        Hurt = MoveTowards(Hurt, 0, dt * 2.6f);
        // 훈련에서는 공격마다 대시 허용 여부를 판정한 결과를 그대로 피격 효과에 반영한다.
        if (damage > 0 && (practice || invulnerable <= 0))
        {
            Hurt = 1;
            sound.Play("hurt");
            if (practice) return;

            Health = Max(0, Health - damage);
            invulnerable = .25f;
            knockback = 24;
            sweepDirection = boss.SweepDirection;
            if (sweepDirection != Vector3.zero)
            {
                // 팔을 따라 옆으로 밀되 보스 안쪽으로 끌려가지 않게 바깥 방향을 섞는다.
                Vector3 away = Position - bossRoot.position;
                away.y = 0;
                sweepDirection = (Vector3.ProjectOnPlane(sweepDirection, away) + away.normalized * .65f).normalized;
                knockback = 30;
            }
        }
    }
}
