using System;
using System.Collections.Generic;

public enum BossKind { Tormentor, BigRook, Omega }

/// <summary>하나의 보스를 선택 화면, 해금 기록, 전투에 연결하는 정보이다.</summary>
public sealed class BossDefinition
{
    public BossKind Kind { get; }
    public string DisplayName { get; }
    public string Poster { get; }
    public string PhaseTwoKey { get; }
    internal Func<BossContext, BossEncounter> Create { get; }
    internal IReadOnlyList<string> Shaders { get; }
    internal Action<CombatAudio.Synth> BuildAudio { get; }

    internal BossDefinition(BossKind kind, string displayName, string saveId,
        Func<BossContext, BossEncounter> create, string[] shaders, Action<CombatAudio.Synth> buildAudio = null)
    {
        Kind = kind;
        DisplayName = displayName;
        Poster = kind.ToString();
        PhaseTwoKey = saveId + ".ReachedPhaseTwo";
        Create = create;
        Shaders = shaders;
        BuildAudio = buildAudio;
    }
}

/// <summary>보스 선택 순서와 전투 생성 방법을 함께 관리하는 목록이다.</summary>
public static class BossCatalog
{
    // 메뉴 순서와 무관하게 기존 저장 키와 포스터 파일명을 유지한다.
    public static IReadOnlyList<BossDefinition> All { get; } = Array.AsReadOnly(new[]
    {
        new BossDefinition(BossKind.Tormentor, "거신병", "Tormentor",
            context => new TormentorEncounter(context), new[] { "AttackEcho", "RageSmoke", "AttackEchoStroke" }),
        new BossDefinition(BossKind.BigRook, "빅룩", "BigRook",
            context => new BigRookEncounter(context), new[] { "AttackEchoStroke" }, BigRookAudio.Build),
        new BossDefinition(BossKind.Omega, "오메가 체스트론", "OmegaChesstron",
            context => new OmegaEncounter(context), new[] { "OmegaBlast" }, OmegaAudio.Build)
    });

    public static BossDefinition Get(BossKind kind) => All[IndexOf(kind)];

    public static int IndexOf(BossKind kind)
    {
        for (int i = 0; i < All.Count; i++)
            if (All[i].Kind == kind) return i;
        throw new ArgumentOutOfRangeException(nameof(kind), kind, "등록되지 않은 보스입니다.");
    }
}
