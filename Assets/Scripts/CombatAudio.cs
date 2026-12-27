using System.Collections.Generic;
using UnityEngine;

/// <summary>충돌음과 바람 소리를 합성해 두고 전투 동작에 맞춰 겹쳐 재생한다.</summary>
public sealed class CombatAudio : MonoBehaviour
{
    const int Rate = 24000;
    readonly Dictionary<string, AudioClip> clips = new();
    AudioSource source;

    public void Build()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        var noise = new System.Random(127);
        float[] samples = null;

        void Begin(float duration) => samples = new float[(int)(Rate * duration)];

        // 충돌 직후 음높이가 빠르게 떨어지면서 무게감 있는 울림이 남는다.
        void Tone(float time, float gain, float decay, float hz, float drop = 0)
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
        void Noise(float time, float gain, float decay, float low, float high, float rise = .001f)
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

        void Save(string name)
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

        Begin(.85f);
        Noise(0, .72f, .13f, 1300, 6800, .058f);
        Tone(.081f, .21f, .18f, 1863, -230);
        Tone(.086f, .10f, .13f, 3218, -170);
        Save("start");

        Begin(.52f);
        Tone(0, .56f, .091f, 68, 104);
        Noise(.004f, 1.0f, .082f, 58, 460);
        Noise(.047f, .28f, .035f, 1700, 5900);
        Tone(.008f, .56f, .052f, 184, 70);
        Tone(.034f, .32f, .036f, 468);
        Save("step");

        Begin(.67f);
        Noise(0, .95f, .32f, 130, 1400, .29f);
        Tone(.031f, .21f, .18f, 127, -64);
        Tone(.125f, .075f, .15f, 375, -123);
        Noise(.23f, .22f, .095f, 950, 5400, .045f);
        Save("windup");

        Begin(1.28f);
        Tone(0, 1.26f, .2f, 49, 174);
        Tone(.025f, .48f, .14f, 88, 65);
        Noise(0, 1.4f, .052f, 360, 8700);
        Noise(.016f, 2.1f, .25f, 36, 640);
        for (int i = 0; i < 12; i++)
            Noise(.10f + .004f * i * i, .44f / (1 + .24f * i), .023f, 810, 5700);
        Save("slam");

        Begin(.74f);
        Noise(0, 2.2f, .16f, 74, 720, .081f);
        Noise(.035f, .75f, .13f, 550, 4500, .078f);
        Tone(.066f, .41f, .12f, 51, 138);
        Save("sweep");

        Begin(.33f);
        Noise(0, 1.38f, .081f, 370, 3050, .045f);
        Noise(.038f, .53f, .049f, 2400, 8400, .024f);
        Tone(.047f, .17f, .04f, 186, 386);
        Save("swing");

        Begin(.61f);
        Noise(0, 1.24f, .025f, 620, 8700);
        Tone(0, .85f, .059f, 91, 210);
        Tone(.004f, .83f, .055f, 363, 44);
        Tone(.008f, .44f, .035f, 832);
        Tone(.007f, .18f, .025f, 1547);
        Tone(.012f, .07f, .045f, 4357);
        Noise(.04f, .31f, .057f, 510, 3800);
        Save("hit");

        Begin(.56f);
        Tone(0, 1.1f, .097f, 76, 244);
        Tone(.008f, .46f, .084f, 187, 63);
        Noise(0, 2.2f, .064f, 120, 2040);
        Noise(.057f, .68f, .042f, 850, 5100);
        Save("hurt");

        Begin(.39f);
        Noise(0, 1.48f, .079f, 100, 1210, .019f);
        Noise(.02f, .59f, .053f, 1100, 6450, .021f);
        Save("dash");

        Begin(1.75f);
        for (int i = 0; i < 15; ++i)
        {
            float drop = .55f + i * .075f;
            Tone(drop, .47f, .042f, 174 + i % 4 * 79, 46);
            Noise(drop, .48f, .022f, 550, 4600);
        }
        Noise(0, .78f, .17f, 180, 5900);
        Tone(0, .73f, .26f, 70, 96);
        Tone(.044f, .18f, .41f, 1189);
        Tone(.048f, .094f, .3f, 2118);
        Noise(.059f, .24f, .41f, 1900, 8800, .13f);
        Save("victory");

        Begin(1.55f);
        Tone(0, .87f, .32f, 46, 112);
        Tone(.009f, .24f, .28f, 83, 158);
        Noise(0, 1.92f, .3f, 42, 730);
        Noise(.22f, .33f, .1f, 180, 2480);
        Save("defeat");

        // 몸통이 뒤틀리는 낮은 울림에 기물끼리 부딪치는 소리를 겹친다.
        Begin(1.95f);
        Tone(0, .73f, .37f, 56, 87);
        Noise(0, 2.4f, .56f, 54, 720, .17f);
        Noise(.19f, 1.04f, .42f, 460, 1910, .18f);
        for (int i = 0; i < 20; i++)
        {
            float strain = .14f + i * .041f + i * i * .0015f;
            Tone(strain, .33f - .012f * i, .084f, 126 - 3 * i, 28);
            Noise(strain, .42f, .036f, 370, 2400);
        }
        Save("roar");

        Begin(.84f);
        Noise(0, 1.74f, .25f, 74, 1100, .07f);
        Noise(.064f, .97f, .27f, 980, 5100, .13f);
        Tone(.008f, .72f, .125f, 76, 182);
        for (int i = 0; i < 6; i++)
            Noise(.012f + i * .081f - i * i * .005f, .59f, .026f, 270, 3100);
        Save("charge");

        Begin(1.12f);
        Tone(0, .69f, .14f, 142, 135);
        Tone(.01f, .29f, .19f, 491, 13);
        Noise(0, 1.15f, .07f, 560, 6100);
        for (int i = 0; i < 5; i++)
        {
            float clack = .1f + i * .17f - i * i * .016f;
            Tone(clack, .62f / (1 + .31f * i), .047f, 207 + 16 * i, 45);
            Noise(clack, .63f, .034f, 350, 4600);
        }
        Save("stagger");

        Begin(.92f);
        Tone(0, 1.08f, .16f, 52, 138);
        Tone(.024f, .64f, .074f, 159, 85);
        Noise(0, 1.12f, .037f, 390, 6100);
        Noise(.014f, 2.35f, .15f, 42, 790);
        Noise(.097f, .64f, .091f, 430, 2700);
        Save("land");

        // 예고음은 패링 성공음과 겹치지 않도록 짧고 높게 울린다.
        Begin(.18f);
        Noise(0, .38f, .009f, 2800, 8400);
        Tone(0, .23f, .041f, 2137, -92);
        Tone(.002f, .1f, .028f, 3571);
        Tone(.003f, .06f, .022f, 5248);
        Save("ready");

        // 검이 나무를 쳐내는 순간의 짧은 충격 뒤로 금속의 잔향이 남는다.
        Begin(.58f);
        Noise(0, 1.14f, .016f, 970, 9100);
        Tone(0, .69f, .054f, 125, 174);
        Tone(.002f, .49f, .037f, 468, 28);
        Tone(.003f, .39f, .104f, 1239, 35);
        Tone(.004f, .2f, .078f, 2927, 63);
        Tone(.006f, .12f, .038f, 4671);
        Noise(.024f, .52f, .064f, 1200, 6300, .013f);
        Save("parry");

        Begin(.73f);
        Noise(0, 1.35f, .023f, 490, 8100);
        Tone(0, 1.05f, .113f, 66, 172);
        Tone(.004f, .69f, .063f, 238, 63);
        Tone(.005f, .38f, .043f, 697);
        Tone(.009f, .17f, .076f, 1441);
        Noise(.018f, 1.19f, .1f, 73, 930);
        Noise(.047f, .51f, .039f, 970, 5300);
        Noise(.083f, .27f, .027f, 1400, 6900);
        Save("heavy");
    }

    public void Play(string cue) => source.PlayOneShot(clips[cue], .76f);
    public void Stop() => source.Stop();
}
