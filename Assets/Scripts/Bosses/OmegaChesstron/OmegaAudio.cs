/// <summary>오메가 체스트론의 폭탄과 포, 기물 결합에 쓰는 효과음을 합성한다.</summary>
internal static class OmegaAudio
{
    public static void Build(CombatAudio.Synth synth)
    {
        // 시한폭탄의 외피가 찢어지는 순간에 저음이 터지고, 잔향 사이로 금속과 나무 조각이 떨어진다.
        synth.Begin(1.48f);
        synth.Noise(0, 2.25f, .041f, 570, 9800);
        synth.Tone(.003f, 1.65f, .22f, 42, 213);
        synth.Tone(.014f, .85f, .16f, 89, 105);
        synth.Noise(.009f, 3.5f, .26f, 38, 880);
        synth.Noise(.036f, 1.28f, .14f, 250, 4200, .019f);
        synth.Noise(.115f, 1.88f, .38f, 53, 540, .083f);
        synth.Noise(.226f, .63f, .29f, 170, 1740, .066f);
        for (int i = 0; i < 15; i++)
        {
            float time = .12f + .004f * i * i + .043f * synth.NextValue();
            float gain = 1 / (1 + .17f * i);
            synth.Noise(time, .94f * gain, .019f, 890, 8500);
            if (i % 3 == 0) synth.Tone(time, .18f * gain, .084f, 1730 + 119 * i, 34);
            else synth.Tone(time, .35f * gain, .024f, 316 + 77 * (i % 4), 92);
        }
        synth.Save("detonate");

        // 두 허리포의 걸쇠가 차례로 걸리고 포신이 제자리로 미끄러지는 소리다.
        synth.Begin(.61f);
        for (int i = 0; i < 2; i++)
        {
            float t = i * .12f;
            synth.Tone(t, .78f, .054f, 157 - 30 * i, 215);
            synth.Tone(t, .32f, .034f, 870 - 124 * i, 202);
            synth.Noise(t, .86f, .027f, 890, 5700);
        }
        synth.Noise(.16f, .86f, .15f, 165, 2680, .085f);
        synth.Tone(.33f, .72f, .085f, 75, 146);
        synth.Noise(.33f, .83f, .043f, 310, 3700);
        synth.Save("rammer");

        // 작은 걸쇠는 두 번 짧게, 무거운 기물은 낮은 목재 충돌 뒤에 핀이 걸리는 소리로 구별한다.
        synth.Begin(.17f);
        synth.Noise(0, 2.8f, .008f, 1150, 9800);
        synth.Noise(.006f, 1.52f, .021f, 210, 2700);
        synth.Tone(.002f, .30f, .011f, 514);
        synth.Tone(.004f, .12f, .026f, 1981);
        synth.Noise(.042f, 2.38f, .009f, 760, 7150);
        synth.Noise(.047f, 1.64f, .025f, 105, 1170);
        synth.Tone(.042f, .50f, .023f, 129, 23);
        synth.Noise(.069f, .76f, .006f, 1820, 9700);
        synth.Save("latch");

        synth.Begin(.29f);
        synth.Noise(0, 2.14f, .014f, 340, 6600);
        synth.Noise(.004f, 3.81f, .067f, 56, 790);
        synth.Tone(0, .90f, .064f, 62, 33);
        synth.Tone(.001f, .40f, .021f, 172, 13);
        synth.Tone(.002f, .27f, .015f, 409);
        synth.Noise(.039f, .88f, .014f, 580, 4400);
        synth.Noise(.065f, 2.62f, .008f, 1210, 8200);
        synth.Tone(.066f, .23f, .013f, 776);
        synth.Noise(.079f, 1.11f, .017f, 240, 3700);
        synth.Save("clunk");
    }
}
