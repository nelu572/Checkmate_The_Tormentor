using UnityEngine;

/// <summary>전투 진행과 HUD가 공유하는 보스의 피격 부위, 공격 예고와 전투 상태이다.</summary>
public interface IDuelBoss
{
    float Health { get; }
    float Tremor { get; }
    float BowImpact { get; }
    Vector3 SweepDirection { get; }
    bool Enraged { get; }
    bool Transitioning { get; }

    int Tick(float dt, Vector3 player, bool evading);
    Vector3 KeepClear(Vector3 player);
    void Shoot(Vector3 eye, Vector3 direction, Vector3 tip, float pull);
    bool Strike(Vector3 eye, Vector3 forward, bool finisher, out bool heavy);
    void Finish(float elapsed);
}
