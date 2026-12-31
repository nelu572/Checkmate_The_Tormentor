using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>오메가체스트론의 직사탄과 지면에 폭발하는 포탄을 관리한다.</summary>
internal sealed class OmegaShells
{
    const float ChestHeight = 1.25f;
    const float PelletDiameter = .64f;
    const int InitialShells = 14; // 양쪽 주포에서 동시에 일곱 발씩 쏜다.
    // 조준 거리에서의 가로·세로 편차(m)다. 중심과 안쪽 네 발, 바깥 여섯 발에 강한 사격은 상하 두 발을 더한다.
    static readonly Vector2[] cone =
    {
        Vector2.zero,
        new(2.1f, .49f), new(.42f, 1.69f), new(-2.16f, .42f), new(-.36f, -1.54f),
        new(3.77f, -.06f), new(2.31f, 2.45f), new(-1.83f, 2.25f),
        new(-3.76f, -.06f), new(-1.52f, -2.43f), new(2.35f, -2.32f),
        new(-.45f, 3.68f), new(.18f, -2.85f)
    };
    public static System.ReadOnlySpan<Vector2> Pellets(bool wide) => new(cone, 0, wide ? cone.Length : cone.Length - 2);

    sealed class Shell
    {
        public Transform body, orb, band, fuse, trail;
        public Vector3 muzzle, target, wing;
        public float elapsed, flight, radius, arc;
        public float ground; // 조준점 통과 시각을 1로 두었을 때 지면에 닿는 시각이다.
        public int damage;
        public int volley; // 0은 지면 폭발탄, 양수는 동시에 발사한 직사탄 묶음이다.
        public OmegaBlast impact;
        public bool pellet;
        public bool Flying { get; private set; }
        public bool Direct => volley != 0 || impact != null;
        public bool Heavy => volley != 0 || radius >= 2.4f;

        public void SetFlying(bool flying)
        {
            Flying = flying;
            body.gameObject.SetActive(flying);
        }
    }

    readonly Transform root;
    readonly CombatEffects effects;
    readonly CombatAudio sound;
    readonly List<Shell> shells = new(InitialShells);
    readonly Shell preview = new();
    Vector3 playerChest;
    int salvo;
    Vector3 previousChest;
    public bool InFlight => shells.Exists(shell => shell.Flying);
    public float Tremor { get; private set; }
    public float DangerSeconds { get; private set; }

    public OmegaShells(Transform parent, CombatEffects effects, CombatAudio sound)
    {
        root = Forge.Group(parent, "Shells", Vector3.zero);
        this.effects = effects;
        this.sound = sound;
        effects.ReserveWarnings(cone.Length);
        for (int i = 0; i < InitialShells; i++) AddShell();
    }

    // 포구 조준과 발사 후 탄도 모두 이번 프레임의 점프 높이를 반영한다.
    public void BeginFrame(Vector3 feet) => playerChest = feet + Vector3.up * ChestHeight;

    Shell Acquire()
    {
        foreach (var shell in shells)
            if (!shell.Flying) return shell;
        return AddShell();
    }

    Shell AddShell()
    {
        // 첫 포탄만 깎고 나머지는 금테와 꼬리까지 같은 메시를 공유한다.
        Transform body;
        if (shells.Count == 0)
        {
            body = Forge.Group(root, "Shell", Vector3.zero);
            var ember = Forge.Mat("FF791B", 0, .25f, 3);
            Forge.Orb(body, Vector3.zero, Vector3.one, Forge.Mat("48251C", .35f, .54f));
            Forge.Ring(body, Vector3.up * .23f, .08f, .49f, .44f, ember);
            Forge.Orb(body, Vector3.up * .43f, Vector3.one * .3f, Forge.Mat("FFDB8A", 0, .25f, 3.5f));
            Forge.Ring(body, Vector3.zero, 1, 0, .23f, ember, 7);
            foreach (var renderer in body.GetComponentsInChildren<MeshRenderer>())
                renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        else body = Object.Instantiate(shells[0].body, root, false);

        var created = new Shell
        {
            body = body, orb = body.GetChild(0), band = body.GetChild(1),
            fuse = body.GetChild(2), trail = body.GetChild(3)
        };
        created.SetFlying(false);
        shells.Add(created);
        return created;
    }

    // 직사탄은 검은 탄두 앞에 금테와 심지가 보이고 대구경일수록 테가 두껍다.
    Shell Prepare(int volley, float diameter, bool pellet = false, OmegaBlast impact = null)
    {
        var shell = Acquire();
        shell.pellet = pellet;
        shell.impact = impact;
        shell.wing = Vector3.zero;
        shell.volley = volley;
        shell.elapsed = 0;
        shell.body.localScale = Vector3.one * diameter;
        shell.arc = 0;
        bool direct = shell.Direct;
        bool large = diameter >= 3;
        // 내장 구의 반지름은 1이므로 직사탄은 지정한 지름에 맞춰 절반 크기로 준비한다.
        shell.orb.localScale = Vector3.one * (direct ? .5f : 1);
        shell.band.localPosition = Vector3.up * (large ? .28f : direct ? .25f : .23f);
        shell.band.localScale = direct ? new Vector3(1.02f, large ? 2 : 1, 1.02f) : Vector3.one;
        shell.fuse.gameObject.SetActive(!pellet);
        if (!pellet)
        {
            shell.fuse.localPosition = Vector3.up * (direct ? .475f : .43f);
            shell.fuse.localScale = Vector3.one * (direct ? .135f : .3f);
        }
        shell.SetFlying(true);
        return shell;
    }

    static void AimDirect(Shell shell, float flight, float radius, int damage)
    {
        shell.flight = flight;
        shell.radius = radius;
        shell.damage = damage;
        // 낮은 산탄은 조준 거리보다 먼저 지면에 닿는다. 예고와 피격 모두 이 교점에서 끝낸다.
        float slope = shell.muzzle.y - shell.target.y + 4 * shell.arc;
        shell.ground = 1 + 2 * shell.target.y / (slope + Sqrt(slope * slope + 16 * shell.arc * shell.target.y));
    }

    /// <summary>산탄의 예고와 발사에 같은 분산각, 탄속, 지면 교점을 사용한다.</summary>
    public float Scatter(Vector3 muzzle, Vector3 target, float flight, bool wide, bool locked, bool fire, float delay)
    {
        var pellets = Pellets(wide);
        Vector3 axis = target - muzzle;
        Vector3 side = Vector3.Cross(Vector3.up, axis);
        float lowest = 0;
        foreach (var pellet in pellets) lowest = Min(lowest, pellet.y);

        // 조준점에서 포구 쪽으로 5m 파고들면 맨 아래 탄도 머리 위를 통과한다.
        float remaining = 5 / Max(6, side.magnitude);
        float height = Lerp(target.y + lowest, muzzle.y, remaining);
        // 근거리에서 위쪽 탄이 수평보다 높게 출발해도 반드시 지면으로 떨어지게 한다.
        float arc = Max(.5f, (3.3f - height) / (4 * remaining * (1 - remaining)));
        Vector3 right = side.normalized;
        float speed = axis.magnitude / flight;
        if (fire) salvo++;
        float contact = 0;
        foreach (var pellet in pellets)
        {
            var shell = fire ? Prepare(salvo, PelletDiameter, true) : preview;
            shell.elapsed = -delay;
            shell.muzzle = muzzle;
            shell.target = target + right * pellet.x + Vector3.up * pellet.y;
            shell.arc = arc;
            AimDirect(shell, Vector3.Distance(muzzle, shell.target) / speed, PelletDiameter * .5f + .48f, 29);
            if (fire) Place(shell, 0);
            else
            {
                float time = Trace(shell, 0, locked);
                if (time > 0 && (contact == 0 || time < contact)) contact = time;
            }
        }
        if (!fire) return contact;
        effects.Clash(muzzle, 2.1f, 16);
        sound.Play("heavy", .58f);
        return 0;
    }

    public float PreviewBolt(Vector3 muzzle, Vector3 target, float diameter, float flight, bool locked)
    {
        preview.muzzle = muzzle;
        preview.target = target;
        preview.arc = preview.elapsed = 0;
        AimDirect(preview, flight, diameter * .5f + .48f, 0);
        return Trace(preview, 0, locked);
    }

    public void FireBolt(Vector3 muzzle, Vector3 target, float flight, float diameter, int damage, float delay)
    {
        var shell = Prepare(++salvo, diameter);
        // 발사 프레임 직전까지의 시간을 빼서 낮은 프레임률에서도 첫 이동 거리가 늘어나지 않게 한다.
        shell.elapsed = -delay;
        shell.muzzle = muzzle;
        shell.target = target;
        AimDirect(shell, flight, diameter * .5f + .48f, damage);
        Place(shell, 0);
        effects.Clash(muzzle, diameter * .75f, diameter >= 3 ? 16 : 8);
        sound.Play(diameter >= 3 ? "heavy" : "hit", .5f);
    }

    /// <summary>주포 한 문에서 일곱 갈래로 갈라지는 포탄이 같은 순간에 한 줄을 폭파한다.</summary>
    public void FireLine(Vector3 muzzle, Vector3 target, Vector3 wing, float flight, float radius, float arc, OmegaBlast blast, float delay)
    {
        for (int i = -3; i <= 3; i++)
        {
            var shell = Prepare(0, i == 0 ? 2.35f : 1.37f, impact: blast);
            shell.elapsed = -delay;
            shell.muzzle = muzzle;
            shell.target = target + wing * (i / 3f);
            shell.flight = flight;
            shell.arc = arc + Abs(i) * .42f;
            // 가운데 탄 하나만 전열 전체의 예고와 피격을 담당한다.
            shell.damage = i == 0 ? 30 : 0;
            shell.radius = radius;
            shell.wing = wing;
            Place(shell, 0);
        }
        effects.Clash(muzzle, 2.2f, 16);
        sound.Play("heavy", .8f);
    }

    public void Fire(Vector3 muzzle, Vector3 target, float flight, float radius, int damage, float arc,
        OmegaBlast impact = null, float delay = 0)
    {
        target.y = 0;
        var shell = Prepare(0, impact != null ? 2.8f : Clamp(radius * .32f, .38f, 1.12f), impact: impact);
        shell.elapsed = -delay;
        shell.muzzle = muzzle;
        shell.target = target;
        shell.flight = flight;
        shell.radius = radius;
        shell.damage = damage;
        shell.arc = arc;
        Place(shell, 0);
        effects.Clash(muzzle, shell.Heavy ? 2.1f : 1.2f, shell.Heavy ? 16 : 8);
        sound.Play(shell.Heavy ? "heavy" : "hit", shell.Heavy ? .58f : .4f);
    }

    static Vector3 Point(Shell shell, float t) =>
        Vector3.LerpUnclamped(shell.muzzle, shell.target, t) + Vector3.up * (4 * shell.arc * t * (1 - t));

    static void Place(Shell shell, float t)
    {
        // 탄도의 중점에서 arc만큼 높아지고 잔광은 진행 방향의 반대로 뻗는다.
        var lift = Vector3.up * (4 * shell.arc);
        var point = Point(shell, t);
        var tangent = shell.target - shell.muzzle + lift * (1 - 2 * t);
        shell.body.SetPositionAndRotation(point, Quaternion.FromToRotation(Vector3.up, tangent));
        float length = shell.pellet ? Min(3.6f, shell.elapsed * 84) : Min(shell.Direct ? 1.25f : 3.6f, shell.elapsed * 30);
        shell.trail.localPosition = Vector3.down * (.4f + length * .5f);
        shell.trail.localScale = new Vector3(1, length, 1);
    }

    // 가슴을 원점으로 본 상대 이동 선분이 피격 구 안에 처음 들어가는 지점을 구한다.
    static float Contact(Vector3 start, Vector3 end, float radius)
    {
        float c = start.sqrMagnitude - radius * radius;
        if (c <= 0) return 0;
        Vector3 delta = end - start;
        float approach = -Vector3.Dot(start, delta);
        if (approach <= 0) return -1;
        float square = approach * approach - delta.sqrMagnitude * c;
        if (square < 0) return -1;
        float fraction = c / (approach + Sqrt(square));
        return fraction <= 1 ? fraction : -1;
    }

    /// <summary>남은 탄도에서 첫 접촉 시각을 구하고 가슴 높이를 지나는 구간만 바닥에 표시한다.</summary>
    float Trace(Shell shell, float t, bool locked)
    {
        var chest = playerChest;
        Vector3 start = Point(shell, t);
        float contact = 0;
        const float step = 1f / 24;
        float begin = -1, last = 0;
        while (t < shell.ground)
        {
            float next = Min(t + step, shell.ground);
            Vector3 end = Point(shell, next);
            if (Min(start.y, end.y) <= chest.y + shell.radius && Max(start.y, end.y) >= chest.y - shell.radius)
            {
                if (begin < 0) begin = t;
                last = next;
            }
            if (contact == 0)
            {
                float fraction = Contact(start - chest, end - chest, shell.radius);
                if (fraction >= 0) contact = Max(.001f, Lerp(t, next, fraction) * shell.flight - shell.elapsed);
            }
            t = next;
            start = end;
        }
        if (begin >= 0)
        {
            // 잘라낸 구간에서도 원래 포물선과 분할 간격을 유지한다.
            float span = last - begin;
            Vector3 offset = Vector3.up * chest.y;
            effects.Trajectory(Point(shell, begin) - offset, Point(shell, last) - offset,
                shell.radius, 4 * shell.arc * span * span, Min(1, step / span), locked);
        }
        return contact;
    }

    int DirectHit(Shell shell, Vector3 chest, float dt, bool evading)
    {
        Vector3 from = shell.elapsed <= 0 ? chest : previousChest;
        Vector3 start = shell.body.position - from;
        shell.elapsed = Max(0, shell.elapsed + dt);
        float t = shell.elapsed / shell.flight;
        Place(shell, Min(t, shell.ground));
        if (t >= shell.ground)
        {
            shell.SetFlying(false);
            if (dt > 0) chest = Vector3.Lerp(chest, from, (shell.elapsed - shell.ground * shell.flight) / dt);
        }
        Vector3 end = shell.body.position - chest;
        if (shell.damage == 0 || evading || Contact(start, end, shell.radius) < 0) return 0;

        // 탄이 겹치는 곳에 맞아도 발사 한 묶음에서는 한 번만 피해를 준다.
        int damage = shell.damage;
        foreach (var other in shells)
            if (other.volley == shell.volley) other.damage = 0;
        shell.SetFlying(false);
        Tremor = Max(Tremor, .86f);
        sound.Play("slam", .55f);
        return damage;
    }

    // 주포의 예고와 실제 폭발 모두 양 끝에서 반원으로 닫히는 선분을 기준으로 잰다.
    public static float ImpactDistance(Vector3 offset, Vector3 wing)
    {
        if (wing != Vector3.zero)
            offset -= wing * Clamp(Vector3.Dot(offset, wing) / wing.sqrMagnitude, -1, 1);
        return offset.magnitude;
    }

    public int Tick(float dt, bool evading)
    {
        Tremor = MoveTowards(Tremor, 0, dt * 3.8f);
        DangerSeconds = 0;
        Vector3 player = playerChest;
        player.y = 0;
        int damage = 0;
        foreach (var shell in shells)
        {
            if (!shell.Flying) continue;
            if (shell.volley != 0)
            {
                damage = Max(damage, DirectHit(shell, playerChest, dt, evading));
                continue;
            }
            shell.elapsed += dt;
            var wing = shell.wing;
            float distance = ImpactDistance(player - shell.target, wing);
            if (shell.elapsed < shell.flight)
            {
                float t = shell.elapsed / shell.flight;
                Place(shell, t);
                if (shell.damage == 0) continue;
                if (wing != Vector3.zero)
                    effects.Lane(shell.target - wing, shell.target + wing, shell.radius, Lerp(.38f, 1, t));
                else effects.Circle(shell.target, shell.radius, Lerp(.38f, 1, t));
                float left = shell.flight - shell.elapsed;
                if ((DangerSeconds == 0 || left < DangerSeconds) && distance <= shell.radius)
                    DangerSeconds = left;
                continue;
            }

            shell.SetFlying(false);
            if (shell.damage == 0) continue;
            if (wing != Vector3.zero) shell.impact.BurstLine(shell.target, wing, shell.radius);
            else shell.impact?.Burst(shell.target, false);
            effects.Sparks(shell.target, shell.Heavy);
            float strength = 1 - InverseLerp(shell.radius, shell.radius + 12, distance);
            bool hit = !evading && distance <= shell.radius;
            Tremor = Max(Tremor, strength * (shell.Heavy ? .86f : .36f) * (hit ? 1 : .22f));
            sound.Play(shell.Heavy ? "slam" : "step", Lerp(.12f, .55f, strength));
            if (hit) damage = Max(damage, shell.damage);
        }
        previousChest = playerChest;
        foreach (var shell in shells)
        {
            if (!shell.Flying || shell.volley == 0 || shell.damage == 0) continue;
            float left = Trace(shell, shell.elapsed / shell.flight, true);
            if (left > 0 && (DangerSeconds == 0 || left < DangerSeconds)) DangerSeconds = left;
        }
        return damage;
    }

    public void Clear()
    {
        DangerSeconds = 0;
        Tremor = 0;
        foreach (var shell in shells)
        {
            if (!shell.Flying) continue;
            shell.elapsed = shell.flight;
            shell.SetFlying(false);
        }
    }
}
