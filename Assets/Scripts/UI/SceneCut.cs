using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public enum Difficulty { Easy, Normal, Hard }
public enum BossKind { Tormentor, BigRook, Omega }

/// <summary>한 판의 결과를 전달하고, 체스판이 화면을 덮은 순간에만 씬을 교체한다.</summary>
public sealed class SceneCut : System.IDisposable
{
    public const string Main = "Main", Game = "Checkmate", Result = "Result";
    public static (bool won, float time, int health, int enemy) Last { get; set; }
    public static bool Retry { get; private set; }
    public static bool Returning { get; private set; }
    public static BossKind Boss { get; private set; }
    public static bool Rook => Boss == BossKind.BigRook;
    public static bool Omega => Boss == BossKind.Omega;
    public static bool StartInPhaseTwo { get; private set; }
    public static Difficulty Level { get; private set; }
    static string PhaseTwoKey => Boss switch
    {
        BossKind.BigRook => "BigRook.ReachedPhaseTwo",
        BossKind.Omega => "OmegaChesstron.ReachedPhaseTwo",
        _ => "Tormentor.ReachedPhaseTwo"
    };
    public static bool CanStartSecondPhase => PlayerPrefs.GetInt(PhaseTwoKey) == 1;

    readonly RawImage mask;
    readonly Material print;
    string destination;
    float progress;
    bool loading;
    public bool Leaving => destination != null;
    public float Exit => Leaving ? progress : 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        // WebGL은 브라우저의 화면 갱신 주기에 맞춘다.
        Application.targetFrameRate = Application.platform == RuntimePlatform.WebGLPlayer ? -1 : 120;
        Retry = false;
        Returning = false;
        Boss = BossKind.Tormentor;
        StartInPhaseTwo = false;
        Level = Difficulty.Normal;
        Last = default;
    }

    public SceneCut(Transform canvas)
    {
        mask = Ink.Full(canvas, "Scene cut").gameObject.AddComponent<RawImage>();
        mask.raycastTarget = false;
        print = new Material(Resources.Load<Shader>("Shaders/SceneCut"));
        mask.material = print;
        print.SetFloat("_Slide", 1);
    }

    public static void SelectBoss(BossKind boss) => Boss = boss;

    public static void UnlockPhaseTwo()
    {
        if (CanStartSecondPhase) return;
        PlayerPrefs.SetInt(PhaseTwoKey, 1);
        PlayerPrefs.Save();
    }

    /// <summary>메인에서 고른 보스, 시작 페이즈와 난이도를 재도전에도 유지한다.</summary>
    public void StartGame(bool phaseTwo, Difficulty level)
    {
        StartInPhaseTwo = phaseTwo && CanStartSecondPhase;
        Level = level;
        To(Game);
    }

    public void To(string scene, bool retry = false)
    {
        destination = scene;
        Returning = scene == Main;
        Retry = retry;
        progress = 0;
        mask.enabled = true;
        print.SetFloat("_Slide", 0);
    }

    public void Tick(float dt)
    {
        if (loading || !mask.enabled) return;
        progress = Mathf.Min(1, progress + dt / (Leaving ? .42f : .39f));
        print.SetFloat("_Slide", (Leaving ? 0 : 1) + Mathf.SmoothStep(0, 1, progress));
        if (progress < 1) return;
        if (!Leaving)
        {
            mask.enabled = false;
            return;
        }
        loading = true;
        SceneManager.LoadSceneAsync(destination);
    }

    public void Dispose() => Object.Destroy(print);
}
