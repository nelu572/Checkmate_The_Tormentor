/// <summary>빅룩의 포와 굽, 허리 균열에 쓰는 효과음을 합성한다.</summary>
internal static class BigRookAudio
{
    public static void Build(CombatAudio.Synth synth)
    {
        // 빅룩의 포가 방향을 고정하는 순간에 걸쇠가 맞물리는 소리다.
        synth.Begin(.24f);
        synth.Noise(0, 1.2f, .022f, 900, 6600);
        synth.Tone(0, .62f, .037f, 486, 153);
        synth.Noise(.043f, 1.36f, .029f, 460, 4200);
        synth.Tone(.043f, .92f, .043f, 182, 95);
        synth.Tone(.043f, .46f, .064f, 1320);
        synth.Save("lock");

        // 나무 굽이 판을 긁다가 마찰로 멎는 짧은 소리다.
        synth.Begin(.34f);
        synth.Noise(.014f, 1.58f, .094f, 95, 1020, .023f);
        synth.Noise(.026f, .62f, .075f, 1050, 2800, .018f);
        for (int i = 0; i < 7; i++)
            synth.Noise(.032f + .009f * i + .0028f * i * i, .68f - .065f * i, .014f, 190, 1850);
        synth.Tone(.166f, .32f, .046f, 84, 65);
        synth.Save("skid");

        // 가는 나뭇결이 먼저 끊어지고 옆으로 짧게 금이 번진다.
        synth.Begin(.21f);
        synth.Noise(0, 1.24f, .006f, 1380, 9200, .0003f);
        synth.Noise(.003f, 1.12f, .018f, 380, 3950);
        synth.Tone(.001f, .42f, .023f, 510, 138);
        synth.Tone(.005f, .28f, .036f, 185, 85);
        synth.Noise(.026f, .61f, .009f, 720, 7800);
        synth.Noise(.062f, .34f, .009f, 970, 5100);
        synth.Save("rookCrack");

        // 허리가 완전히 부러질 때 낮게 울린 뒤 파편이 흩어진다.
        synth.Begin(.45f);
        synth.Noise(0, 1.52f, .009f, 1210, 8900, .0003f);
        synth.Noise(.004f, 1.42f, .037f, 260, 3420);
        synth.Tone(.002f, .64f, .046f, 318, 113);
        synth.Tone(.008f, .67f, .078f, 93, 128);
        for (int i = 0; i < 6; i++)
        {
            float time = .022f + .009f * i + .008f * i * i;
            float gain = .86f / (1 + .59f * i);
            synth.Noise(time, gain, .012f, 690, 7300);
            synth.Tone(time + .002f, .38f * gain, .019f, 425 + 273 * (i % 3), 68);
        }
        synth.Save("rookSnap");

        // 갈라진 양쪽이 한 번에 맞물리는 마른 목재 소리다.
        synth.Begin(.22f);
        synth.Noise(0, .97f, .009f, 1150, 8070);
        synth.Tone(.002f, .51f, .022f, 485, 127);
        synth.Tone(.004f, .24f, .015f, 1140, 46);
        synth.Tone(.006f, .46f, .044f, 117, 103);
        synth.Noise(.008f, .64f, .029f, 90, 950);
        synth.Save("rookLock");
    }
}
