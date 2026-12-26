using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>거신병의 추격과 공격 예고, 실제 타격 범위를 관리한다.</summary>
public sealed class Tormentor : MonoBehaviour
{
    const float Impact = .55f;
    const float SlamRadius = 3.65f;
    const float Reach = 8.1f;
    const float WaveSpeed = 17;
    const float WaveDuration = 1.12f;
    const int MaxHealth = 260;
    const string Idle = "idle", Slam = "slam", Sweep = "sweep", Stomp = "stomp";
    readonly string[] cycle = { Slam, Sweep, Stomp, Slam, Stomp, Sweep };

    TormentorRig rig;
    CombatEffects effects;
    CombatAudio audioFx;
    string attack;
    int health, nextAttack;
    float progress, duration, recovery, stride, moving, hurt, wave;
    Vector3 center, retreat;
    bool connected;

    public float Health => (float)health / MaxHealth;
    public float Tremor { get; private set; }
    public float Danger { get; private set; }

    public void Setup(TormentorRig model, CombatEffects impacts, CombatAudio sound)
    {
        rig = model;
        effects = impacts;
        audioFx = sound;
        rig.Build();
    }

    public void ResetBoss()
    {
        transform.SetPositionAndRotation(new Vector3(0, 0, 6), Quaternion.Euler(0, 180, 0));
        health = MaxHealth;
        stride = moving = hurt = progress = Tremor = Danger = 0;
        retreat = Vector3.zero;
        attack = Idle;
        nextAttack = 0;
        recovery = .35f;
        wave = -1;
        rig.Pose(Idle, 0, 0, 0, 0);
    }

    public void Finish(float elapsed)
    {
        if (health == 0) rig.Pose("dead", Clamp01(elapsed / 2), stride, 0, 0);
        else rig.Pose(Idle, 0, stride, 0, 0);
    }

    /// <summary>검의 부채꼴 궤적 안에서 실제 손발 중 가장 가까운 곳에 한 번만 타격을 준다.</summary>
    public bool Strike(Vector3 eye, Vector3 forward)
    {
        Vector3 nearest = default;
        float reach = 5.15f;
        int damage = 0;
        void Test(Vector3 point, int value)
        {
            Vector3 delta = point - eye;
            float dist = delta.magnitude;
            if (dist > reach || Vector3.Dot(forward, delta) < dist * .44f) return;
            reach = dist;
            nearest = point;
            damage = value;
        }

        foreach (var foot in rig.Feet)
            Test(foot.position + Vector3.up * 1.61f, 10);
        Test(rig.LeftHand.position, 16);
        Test(rig.RightHand.position, 16);
        Test(rig.Head.position, 22);
        if (damage == 0) return false;

        health = Max(0, health - damage);
        hurt = 1;
        effects.Sparks(Vector3.MoveTowards(nearest, eye, Min(.94f, reach * .48f)), false);
        audioFx.Play("hit");
        return true;
    }

    public int Tick(float dt, Vector3 player)
    {
        Tremor = MoveTowards(Tremor, 0, dt * 3.8f);
        Danger = 0;
        hurt = MoveTowards(hurt, 0, dt * 6);
        int damage = 0;
        if (attack == Idle) Chase(dt, player);
        else damage = Attack(dt, player);

        if (wave >= 0)
        {
            wave += dt;
            if (wave > WaveDuration)
            {
                wave = -1;
                HideZone();
            }
            else
            {
                float radius = wave * WaveSpeed;
                effects.Warning("wave", center, transform.rotation, radius, wave / WaveDuration);
                if (!connected) Danger = InverseLerp(8, 0, Vector3.Distance(player, center) - radius);
                if (!connected && Vector3.Distance(player, center) <= radius + .6f)
                {
                    connected = true;
                    damage = 24;
                }
            }
        }

        rig.Pose(attack, progress, stride, moving, hurt);
        return damage;
    }

    void Chase(float dt, Vector3 player)
    {
        Vector3 delta = player - transform.position;
        float distance = delta.magnitude;
        Vector3 direction = delta.normalized;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 184 * dt);
        recovery -= dt;
        float travel = Min(Max(0, distance - 5.25f), dt * (distance > 13 ? 8.1f : 5.8f));
        if (recovery > 0) travel = 0;
        Vector3 motion = direction * travel;
        if (retreat.sqrMagnitude > .0001f)
        {
            motion = Vector3.ClampMagnitude(retreat, dt * 11);
            retreat -= motion;
        }
        moving = MoveTowards(moving, motion.sqrMagnitude > 0 ? 1 : 0, dt * 6);

        if (motion.sqrMagnitude > 0)
        {
            transform.position += motion;
            float previous = stride;
            stride += motion.magnitude * .83f * Sign(Vector3.Dot(motion, direction));
            if (FloorToInt((previous + PI * .5f) / PI) != FloorToInt((stride + PI * .5f) / PI))
            {
                audioFx.Play("step");
                Tremor = .25f;
            }
        }

        if (recovery > 0 || wave >= 0 || distance > 6.2f || Vector3.Dot(transform.forward, direction) < .95f) return;
        transform.forward = direction;
        attack = cycle[nextAttack++ % cycle.Length];
        duration = attack == Slam ? 2.3f : attack == Sweep ? 2.05f : 2.45f;
        center = transform.TransformPoint(attack == Slam ? Vector3.forward * 5 :
            attack == Stomp ? new Vector3(1.6f, 0, .19f) : Vector3.zero);
        progress = 0;
        connected = false;
        audioFx.Play("windup");
    }

    int Attack(float dt, Vector3 player)
    {
        float previous = progress;
        progress += dt / duration;
        moving = MoveTowards(moving, 0, dt * 7);
        int damage = 0;
        float radius = attack == Sweep ? Reach : attack == Slam ? SlamRadius : 2;
        float warningEnd = attack == Sweep ? .65f : Impact;
        if (progress < Impact && attack != Stomp) Danger = progress / Impact;
        if (progress < warningEnd)
            effects.Warning(attack, center, transform.rotation, radius, Clamp01(progress / Impact));
        else if (previous < warningEnd) HideZone();

        if (previous < Impact && progress >= Impact)
        {
            if (attack == Sweep) audioFx.Play("sweep");
            else
            {
                audioFx.Play("slam");
                Tremor = 1;
                effects.Sparks(center + Vector3.up * .14f, true);
                if (attack == Stomp) wave = 0;
                else if (Vector3.Distance(player, center) < SlamRadius) damage = 32;
            }
        }

        // 팔이 지나간 방향은 다시 맞지 않는다. 한 번 회피한 공격도 같은 판정을 소비한다.
        if (attack == Sweep && !connected && previous < .65f && progress >= .44f)
        {
            Vector3 local = transform.InverseTransformPoint(player);
            float angle = Atan2(local.x, local.z) * Rad2Deg;
            float Arm(float t) => SmoothStep(75, -75, InverseLerp(.44f, .65f, t));
            if (local.magnitude < Reach && Abs(angle) <= 82 && angle <= Arm(previous) + 12 && angle >= Arm(progress) - 12)
            {
                damage = 28;
                connected = true;
            }
        }

        if (progress >= 1)
        {
            progress = 0;
            attack = Idle;
            // 출발 위치에 따라 판 밖으로 나가지 않는 선에서 뒷걸음질해 거리를 벌린다.
            Vector3 target = transform.position - transform.forward * 8;
            target.x = Clamp(target.x, -21, 21);
            target.z = Clamp(target.z, -21, 21);
            retreat = target - transform.position;
            recovery = .83f;
        }
        return damage;
    }

    void HideZone() => effects.Warning("none", center, transform.rotation, 0, 0);
}
