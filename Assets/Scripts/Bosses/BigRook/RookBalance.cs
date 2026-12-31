using UnityEngine;

/// <summary>빅룩의 네 다리별 내구도와 파손 상태이다.</summary>
internal sealed class RookBalance
{
    readonly float[] damage = new float[4];
    Vector4 flash;
    public int First { get; private set; } = -1;
    public int Second { get; private set; } = -1;
    public bool Tipping => Second >= 0;
    public float Integrity(int i) => 1 - damage[i] / BigRook.LegHits;
    public Vector4 Flashes => flash;
    public bool Exposed(int i) => damage[i] < BigRook.LegHits;

    public void Reset()
    {
        First = Second = -1;
        System.Array.Clear(damage, 0, 4);
        flash = Vector4.zero;
    }

    public void Hit(int i, float strength)
    {
        damage[i] = Mathf.Min(BigRook.LegHits, damage[i] + strength);
        flash[i] = 1;
        if (Exposed(i)) return;
        if (First < 0) First = i;
        else if (i != First) Second = i;
    }

    public void Advance(float dt)
    {
        for (int i = 0; i < damage.Length; i++)
            flash[i] = Mathf.MoveTowards(flash[i], 0, dt * (Exposed(i) ? 5 : 1.45f));
    }
}
