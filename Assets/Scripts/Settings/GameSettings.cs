using UnityEngine;

/// <summary>메인과 전투에서 공유하는 설정값과 각 항목의 조절 범위이다.</summary>
internal static class GameSettings
{
    internal sealed class Option
    {
        readonly string key;
        readonly int initial;
        public readonly string Name;
        public readonly int Min, Max, Step;
        public readonly string[] Choices;
        public int Value { get; private set; }
        public bool Enabled => Max > Min;
        public bool Slider => Choices.Length == 0;

        public Option(string key, string name, int initial, int min = 0, int max = 100, int step = 5, params string[] choices)
        {
            this.key = "Settings." + key;
            Name = name;
            Value = this.initial = initial;
            Min = min;
            Max = max;
            Step = step;
            Choices = choices;
        }

        public void Load() => Value = Mathf.Clamp(PlayerPrefs.GetInt(key, initial), Min, Max);
        public void Save() => PlayerPrefs.SetInt(key, Value);
        public void Reset() => Set(initial);

        public void Set(int value)
        {
            value = Mathf.Clamp(value, Min, Max);
            if (Value == value) return;
            Value = value;
            if (this == master) AudioListener.volume = Value / 100f;
            if (this == graphics) GraphicsPreset.Apply(Value);
        }
    }

    static readonly Option master = new("Volume", "전체 음량", 100);
    static readonly Option sfx = new("EffectsVolume", "효과음", 100);
    static readonly Option sensitivity = new("Sensitivity", "마우스 감도", 100, 10, 300);
    static readonly Option aim = new("AimSensitivity", "활 조준 감도", 45, 10, 100);
    static readonly Option invert = new("InvertY", "Y축 반전", 0, 0, 1, 1, "꺼짐", "켜짐");
    static readonly Option graphics = new("Quality", "그래픽 품질", 2, 0, 2, 1, "낮음", "보통", "높음");
    internal static readonly Option FieldOfView = new("Fov", "시야각", 79, 65, 100, 1);
    static readonly Option shake = new("Shake", "카메라 흔들림", 100);
    static readonly Option screenEffects = new("ScreenEffects", "화면 효과 강도", 100);

    // 음원이 없는 배경음악은 화면에만 표시하고 탐색과 저장에서 제외한다.
    public static readonly Option[][] Pages =
    {
        new[] { master, new Option("Music", "배경음악", 0, 0, 0, 0, "음원 없음"), sfx },
        new[] { sensitivity, aim, invert },
        new[] { graphics, FieldOfView, shake, screenEffects }
    };

    public static float SfxVolume => sfx.Value / 100f;
    public static int Sensitivity => sensitivity.Value;
    public static int AimSensitivity => aim.Value;
    public static bool InvertY => invert.Value != 0;
    public static int Quality => graphics.Value;
    public static int Fov => FieldOfView.Value;
    public static float Shake => shake.Value / 100f;
    public static float ScreenEffects => screenEffects.Value / 100f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Load()
    {
        foreach (var page in Pages)
            foreach (var option in page)
                if (option.Enabled) option.Load();
        AudioListener.volume = master.Value / 100f;
        GraphicsPreset.Apply(Quality);
    }

    public static void Save()
    {
        foreach (var page in Pages)
            foreach (var option in page)
                if (option.Enabled) option.Save();
        PlayerPrefs.Save();
    }
}
