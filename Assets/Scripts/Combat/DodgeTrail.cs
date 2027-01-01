using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>플레이어가 지나간 자리에 붉은 폰이 차례로 떨어지는 발자취 폭격이다.</summary>
internal sealed class DodgeTrail
{
    const int Count = 5;
    const float Radius = 3.4f;
    readonly Transform[] pawns = new Transform[Count];
    readonly Vector3[] marks = new Vector3[Count];
    readonly CombatEffects effects;
    readonly CombatAudio sound;
    float elapsed, lead, interval;
    int marked, landed;
    bool hit;

    public DodgeTrail(Transform parent, Material red, CombatEffects effects, CombatAudio sound)
    {
        this.effects = effects;
        this.sound = sound;
        for (int i = 0; i < Count; i++)
        {
            pawns[i] = ChessWood.Make(parent, "pawn", 3.35f, red, 32);
            pawns[i].gameObject.SetActive(false);
        }
    }

    public void Reset()
    {
        for (int i = landed; i < marked; i++) pawns[i].gameObject.SetActive(false);
        marked = landed = 0;
    }

    public float Begin(Vector3 player, float warning, float speed)
    {
        Reset();
        elapsed = 0;
        hit = false;
        lead = warning;
        interval = Lerp(.46f, .31f, InverseLerp(.58f, 1.08f, speed));
        Mark(player);
        return lead + (Count - 1) * interval;
    }

    void Mark(Vector3 player)
    {
        marks[marked] = Court.ClampPlayer(player);
        pawns[marked].position = marks[marked] + Vector3.up * 9;
        pawns[marked].gameObject.SetActive(true);
        marked++;
    }

    /// <summary>첫 피격만 즉시 알리고, 끝까지 피했을 때만 마지막 착탄에 성공을 알린다.</summary>
    public DodgeResult Tick(float dt, Vector3 player, bool evading)
    {
        if (marked == 0 || landed == Count) return DodgeResult.None;
        elapsed += dt;
        while (marked < Count && elapsed >= marked * interval) Mark(player);

        player.y = 0;
        var result = DodgeResult.None;
        for (int i = landed; i < marked; i++)
        {
            float start = i * interval;
            if (elapsed < start + lead)
            {
                float t = (elapsed - start) / lead;
                effects.DangerCircle(marks[i], Radius, t);
                pawns[i].position = marks[i] + Vector3.up * (9 * (1 - t * t));
                continue;
            }

            landed++;
            pawns[i].gameObject.SetActive(false);
            effects.BreakPawn(marks[i] + Vector3.up * .6f, 1.15f, 3);
            sound.Play("slam", .45f);
            if (!hit && !evading && (player - marks[i]).sqrMagnitude <= Radius * Radius)
            {
                hit = true;
                result = DodgeResult.Hit;
            }
        }
        return landed == Count && !hit ? DodgeResult.Clear : result;
    }
}
