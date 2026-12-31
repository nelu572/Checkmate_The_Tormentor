using UnityEngine;

/// <summary>폰의 내구도와 왕관 노출을 화면에 표시하는 보스의 규약이다.</summary>
public interface ICrownBoss : IDuelBoss
{
    (Vector3 point, float progress) ArmCue { get; }

    int PawnGoal { get; }
    int PawnDurability { get; }
    int Broken { get; }
    float Integrity(int index);
    float PawnFlash(int index);
    Vector3 PawnPoint(int index);
    bool CrownOpen { get; }
    Vector3 CrownPoint { get; }
    Vector3 KingPoint { get; }
    bool Fallen { get; }
    bool Counter { get; }
    float Opening { get; }
    float WakeWarning { get; }
}
