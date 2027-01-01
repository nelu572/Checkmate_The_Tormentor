using System.Collections.Generic;
using UnityEngine;

/// <summary>충돌음과 바람 소리를 합성해 두고 전투 동작에 맞춰 겹쳐 재생한다.</summary>
public sealed class CombatAudio : MonoBehaviour
{
    readonly Dictionary<string, AudioClip> clips = new();
    AudioSource source, pauseSource;
    bool paused;

    public void Build(bool menuOnly) => BuildCommon(menuOnly);

    public void Build(BossDefinition boss)
    {
        var synth = BuildCommon(false);
        pauseSource = CreateSource();
        if (boss == null) synth.AimLock();
        else boss.BuildAudio?.Invoke(synth);
    }

    AudioSource CreateSource()
    {
        var audio = gameObject.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.volume = GameSettings.SfxVolume;
        return audio;
    }

    /// <summary>공통 음향 다음에 보스 전용음도 같은 난수열을 이어 쓰도록 합성기를 반환한다.</summary>
    Synth BuildCommon(bool menuOnly)
    {
        source = CreateSource();
        var synth = new Synth(clips);

        // 메뉴가 옮겨갈 때의 짧은 체스 말 소리와 선택을 확정하는 두꺼운 타격음이다.
        synth.Begin(.12f);
        synth.Noise(0, .48f, .012f, 800, 7100);
        synth.Tone(.002f, .25f, .022f, 696, 148);
        synth.Tone(.005f, .17f, .025f, 1163, -17);
        synth.Save("select");

        synth.Begin(.38f);
        synth.Noise(0, .86f, .07f, 310, 4100, .014f);
        synth.Tone(0, .55f, .072f, 93, 135);
        synth.Tone(.021f, .23f, .1f, 521, 46);
        synth.Tone(.038f, .16f, .09f, 1033, 10);
        synth.Save("confirm");
        if (menuOnly) return synth;

        synth.Begin(.85f);
        synth.Noise(0, .72f, .13f, 1300, 6800, .058f);
        synth.Tone(.081f, .21f, .18f, 1863, -230);
        synth.Tone(.086f, .10f, .13f, 3218, -170);
        synth.Save("start");

        synth.Begin(.52f);
        synth.Tone(0, .56f, .091f, 68, 104);
        synth.Noise(.004f, 1.0f, .082f, 58, 460);
        synth.Noise(.047f, .28f, .035f, 1700, 5900);
        synth.Tone(.008f, .56f, .052f, 184, 70);
        synth.Tone(.034f, .32f, .036f, 468);
        synth.Save("step");

        synth.Begin(.67f);
        synth.Noise(0, .95f, .32f, 130, 1400, .29f);
        synth.Tone(.031f, .21f, .18f, 127, -64);
        synth.Tone(.125f, .075f, .15f, 375, -123);
        synth.Noise(.23f, .22f, .095f, 950, 5400, .045f);
        synth.Save("windup");

        synth.Begin(1.28f);
        synth.Tone(0, 1.26f, .2f, 49, 174);
        synth.Tone(.025f, .48f, .14f, 88, 65);
        synth.Noise(0, 1.4f, .052f, 360, 8700);
        synth.Noise(.016f, 2.1f, .25f, 36, 640);
        for (int i = 0; i < 12; i++)
            synth.Noise(.10f + .004f * i * i, .44f / (1 + .24f * i), .023f, 810, 5700);
        synth.Save("slam");

        synth.Begin(.74f);
        synth.Noise(0, 2.2f, .16f, 74, 720, .081f);
        synth.Noise(.035f, .75f, .13f, 550, 4500, .078f);
        synth.Tone(.066f, .41f, .12f, 51, 138);
        synth.Save("sweep");

        synth.Begin(.33f);
        synth.Noise(0, 1.38f, .081f, 370, 3050, .045f);
        synth.Noise(.038f, .53f, .049f, 2400, 8400, .024f);
        synth.Tone(.047f, .17f, .04f, 186, 386);
        synth.Save("swing");

        synth.Begin(.61f);
        synth.Noise(0, 1.24f, .025f, 620, 8700);
        synth.Tone(0, .85f, .059f, 91, 210);
        synth.Tone(.004f, .83f, .055f, 363, 44);
        synth.Tone(.008f, .44f, .035f, 832);
        synth.Tone(.007f, .18f, .025f, 1547);
        synth.Tone(.012f, .07f, .045f, 4357);
        synth.Noise(.04f, .31f, .057f, 510, 3800);
        synth.Save("hit");

        synth.Begin(.56f);
        synth.Tone(0, 1.1f, .097f, 76, 244);
        synth.Tone(.008f, .46f, .084f, 187, 63);
        synth.Noise(0, 2.2f, .064f, 120, 2040);
        synth.Noise(.057f, .68f, .042f, 850, 5100);
        synth.Save("hurt");

        synth.Begin(.39f);
        synth.Noise(0, 1.48f, .079f, 100, 1210, .019f);
        synth.Noise(.02f, .59f, .053f, 1100, 6450, .021f);
        synth.Save("dash");

        synth.Begin(1.75f);
        for (int i = 0; i < 15; ++i)
        {
            float drop = .55f + i * .075f;
            synth.Tone(drop, .47f, .042f, 174 + i % 4 * 79, 46);
            synth.Noise(drop, .48f, .022f, 550, 4600);
        }
        synth.Noise(0, .78f, .17f, 180, 5900);
        synth.Tone(0, .73f, .26f, 70, 96);
        synth.Tone(.044f, .18f, .41f, 1189);
        synth.Tone(.048f, .094f, .3f, 2118);
        synth.Noise(.059f, .24f, .41f, 1900, 8800, .13f);
        synth.Save("victory");

        synth.Begin(1.55f);
        synth.Tone(0, .87f, .32f, 46, 112);
        synth.Tone(.009f, .24f, .28f, 83, 158);
        synth.Noise(0, 1.92f, .3f, 42, 730);
        synth.Noise(.22f, .33f, .1f, 180, 2480);
        synth.Save("defeat");

        // 몸통이 뒤틀리는 낮은 울림에 기물끼리 부딪치는 소리를 겹친다.
        synth.Begin(1.95f);
        synth.Tone(0, .73f, .37f, 56, 87);
        synth.Noise(0, 2.4f, .56f, 54, 720, .17f);
        synth.Noise(.19f, 1.04f, .42f, 460, 1910, .18f);
        for (int i = 0; i < 20; i++)
        {
            float strain = .14f + i * .041f + i * i * .0015f;
            synth.Tone(strain, .33f - .012f * i, .084f, 126 - 3 * i, 28);
            synth.Noise(strain, .42f, .036f, 370, 2400);
        }
        synth.Save("roar");

        // 파면이 닿는 순간의 저음 뒤로 밀려나는 동안 바람이 스친다.
        synth.Begin(.98f);
        synth.Tone(0, .91f, .16f, 42, 120);
        synth.Tone(.012f, .44f, .13f, 77, 53);
        synth.Noise(0, 1.38f, .19f, 52, 830);
        synth.Noise(.02f, .84f, .25f, 540, 4600, .058f);
        synth.Noise(.08f, .72f, .24f, 130, 1250, .17f);
        synth.Save("surge");

        synth.Begin(.84f);
        synth.Noise(0, 1.74f, .25f, 74, 1100, .07f);
        synth.Noise(.064f, .97f, .27f, 980, 5100, .13f);
        synth.Tone(.008f, .72f, .125f, 76, 182);
        for (int i = 0; i < 6; i++)
            synth.Noise(.012f + i * .081f - i * i * .005f, .59f, .026f, 270, 3100);
        synth.Save("charge");

        synth.Begin(1.12f);
        synth.Tone(0, .69f, .14f, 142, 135);
        synth.Tone(.01f, .29f, .19f, 491, 13);
        synth.Noise(0, 1.15f, .07f, 560, 6100);
        for (int i = 0; i < 5; i++)
        {
            float clack = .1f + i * .17f - i * i * .016f;
            synth.Tone(clack, .62f / (1 + .31f * i), .047f, 207 + 16 * i, 45);
            synth.Noise(clack, .63f, .034f, 350, 4600);
        }
        synth.Save("stagger");

        synth.Begin(.92f);
        synth.Tone(0, 1.08f, .16f, 52, 138);
        synth.Tone(.024f, .64f, .074f, 159, 85);
        synth.Noise(0, 1.12f, .037f, 390, 6100);
        synth.Noise(.014f, 2.35f, .15f, 42, 790);
        synth.Noise(.097f, .64f, .091f, 430, 2700);
        synth.Save("land");

        synth.Begin(.73f);
        synth.Noise(0, 1.35f, .023f, 490, 8100);
        synth.Tone(0, 1.05f, .113f, 66, 172);
        synth.Tone(.004f, .69f, .063f, 238, 63);
        synth.Tone(.005f, .38f, .043f, 697);
        synth.Tone(.009f, .17f, .076f, 1441);
        synth.Noise(.018f, 1.19f, .1f, 73, 930);
        synth.Noise(.047f, .51f, .039f, 970, 5300);
        synth.Noise(.083f, .27f, .027f, 1400, 6900);
        synth.Save("heavy");

        // 시위를 놓는 짧은 소리에 활대의 떨림과 화살깃이 공기를 가르는 소리를 겹친다.
        synth.Begin(.41f);
        synth.Noise(0, .84f, .011f, 2100, 8800);
        synth.Tone(.001f, .44f, .047f, 165, 186);
        synth.Tone(.003f, .29f, .056f, 390, 310);
        synth.Tone(.004f, .16f, .043f, 1120, 470);
        synth.Noise(.008f, 1.17f, .063f, 520, 3900, .028f);
        synth.Noise(.027f, .40f, .082f, 2200, 8300, .036f);
        synth.Save("arrow");

        synth.Begin(.36f);
        synth.Noise(0, 1.2f, .012f, 950, 8100);
        synth.Tone(.001f, .72f, .042f, 211, 94);
        synth.Tone(.003f, .49f, .032f, 597, 78);
        synth.Tone(.005f, .26f, .021f, 1493);
        synth.Noise(.015f, .83f, .035f, 400, 3100);
        synth.Noise(.042f, .33f, .012f, 1300, 6300);
        synth.Save("chip");

        // 폰이 쪼개진 뒤 작은 나무 조각들이 시간차를 두고 체스판에 떨어진다.
        synth.Begin(.88f);
        synth.Noise(0, 1.29f, .024f, 720, 9600);
        synth.Tone(0, .91f, .104f, 78, 147);
        synth.Tone(.004f, .66f, .072f, 266, 139);
        synth.Noise(.013f, 1.24f, .098f, 135, 1050);
        for (int i = 0; i < 12; i++)
        {
            float time = .017f + .005f * i * i;
            float gain = 1 / (1 + .21f * i);
            synth.Noise(time, .97f * gain, .016f, 660, 6900);
            synth.Tone(time + .003f, .42f * gain, .035f, 323 + 142 * (i % 5), 74);
        }
        synth.Save("break");
        return synth;
    }

    public void ApplyVolume()
    {
        source.volume = GameSettings.SfxVolume;
        if (pauseSource) pauseSource.volume = source.volume;
    }

    /// <summary>전투 효과음을 멈춘 동안 메뉴에서 발생한 소리만 별도 소스로 재생한다.</summary>
    public void SetPaused(bool value)
    {
        paused = value;
        if (paused) source.Pause();
        else source.UnPause();
    }

    public void Play(string cue, float gain = 1) => (paused ? pauseSource : source).PlayOneShot(clips[cue], .76f * gain);
    public void Stop() => source.Stop();

    /// <summary>패배한 전투 씬의 효과음만 낮고 먹먹하게 남긴다.</summary>
    public void PlayDefeat()
    {
        source.pitch = .79f;
        source.volume *= .78f;
#if !UNITY_WEBGL || UNITY_EDITOR
        gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 920;
#endif
        Play("defeat");
    }

    void OnDestroy()
    {
        foreach (var clip in clips.Values) Destroy(clip);
    }

    /// <summary>음정과 대역별 잡음을 겹쳐 한 번에 한 효과음을 만드는 합성기이다.</summary>
    internal sealed class Synth
    {
        const int Rate = 24000;
        readonly Dictionary<string, AudioClip> clips;
        readonly System.Random noise = new(127);
        float[] samples;

        public Synth(Dictionary<string, AudioClip> clips) => this.clips = clips;

        // 회피 훈련과 빅룩에서 조준이 고정되는 순간에 같은 걸쇠 소리를 쓴다.
        public void AimLock()
        {
            Begin(.24f);
            Noise(0, 1.2f, .022f, 900, 6600);
            Tone(0, .62f, .037f, 486, 153);
            Noise(.043f, 1.36f, .029f, 460, 4200);
            Tone(.043f, .92f, .043f, 182, 95);
            Tone(.043f, .46f, .064f, 1320);
            Save("lock");
        }

        public float NextValue() => (float)noise.NextDouble();

        public void Begin(float duration) => samples = new float[(int)(Rate * duration)];

        // 충돌 직후 음높이가 빠르게 떨어지면서 무게감 있는 울림이 남는다.
        public void Tone(float time, float gain, float decay, float hz, float drop = 0)
        {
            float phase = 0, falloff = Mathf.Exp(-1 / (Rate * decay));
            float glide = Mathf.Exp(-1 / (Rate * .031f));
            int start = (int)(time * Rate);
            for (int i = start; i < samples.Length && gain > .0005f; i++)
            {
                phase += (hz + drop) * (2 * Mathf.PI / Rate);
                samples[i] += Mathf.Sin(phase) * gain * Mathf.Min(1, (i - start) / 24f);
                drop *= glide;
                gain *= falloff;
            }
        }

        // 차단 주파수가 다른 두 필터의 차로 바람과 파편 소리의 대역을 정한다.
        public void Noise(float time, float gain, float decay, float low, float high, float rise = .001f)
        {
            float a = 1 - Mathf.Exp(-2 * Mathf.PI * low / Rate);
            float b = 1 - Mathf.Exp(-2 * Mathf.PI * high / Rate);
            float slow = 0, fast = 0, falloff = Mathf.Exp(-1 / (Rate * decay));
            int start = (int)(time * Rate);
            for (int i = start; i < samples.Length && gain > .0005f; i++)
            {
                float sample = (float)noise.NextDouble() * 2 - 1;
                slow += a * (sample - slow);
                fast += b * (sample - fast);
                samples[i] += (fast - slow) * gain * Mathf.Min(1, (i - start) / (Rate * rise));
                gain *= falloff;
            }
        }

        public void Save(string name)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                float s = samples[i];
                float fade = Mathf.Min(1, (samples.Length - i - 1) / 480f);
                samples[i] = fade * s / (1 + Mathf.Abs(s));
            }
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            clips.Add(name, clip);
        }
    }
}
