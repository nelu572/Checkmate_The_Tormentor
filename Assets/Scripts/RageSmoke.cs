using UnityEngine;
using UnityEngine.Rendering;

/// <summary>포효 후 거신병의 상체와 킹을 따라 피어오르는 연기이다.</summary>
public sealed class RageSmoke
{
    const int Count = 5;
    readonly TormentorRig rig;
    readonly Material material;
    readonly MeshRenderer renderer;
    readonly Vector4[] sources = new Vector4[Count];
    readonly Vector4[] trails = new Vector4[Count];
    float clock;

    public RageSmoke(TormentorRig rig)
    {
        this.rig = rig;
        material = new Material(Resources.Load<Shader>("RageSmoke"));
        var noise = new Texture2D(64, 64, TextureFormat.RGBA32, false, true);
        var pixels = new byte[64 * 64 * 4];
        new System.Random(914).NextBytes(pixels);
        noise.LoadRawTextureData(pixels);
        noise.Apply(false, true);
        material.SetTexture("_Noise", noise);

        // 한 메시에서 각 사각형의 z값으로 연기 발생 지점을 고른다.
        var vertices = new Vector3[Count * 4];
        var triangles = new int[Count * 6];
        for (int i = 0; i < Count; i++)
        {
            int v = i * 4, t = i * 6;
            vertices[v] = new Vector3(-1, 0, i);
            vertices[v + 1] = new Vector3(-1, 1, i);
            vertices[v + 2] = new Vector3(1, 1, i);
            vertices[v + 3] = new Vector3(1, 0, i);
            triangles[t] = triangles[t + 3] = v;
            triangles[t + 1] = v + 1;
            triangles[t + 2] = triangles[t + 4] = v + 2;
            triangles[t + 5] = v + 3;
        }
        var smoke = Forge.MeshPart(rig.transform, "Rage smoke", vertices, triangles, material);
        renderer = smoke.GetComponent<MeshRenderer>();
        renderer.localBounds = new Bounds(Vector3.up * 9, new Vector3(24, 26, 32));
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.enabled = false;
    }

    /// <summary>발생 지점은 본에 고정하고 연기 윗부분만 몸의 움직임보다 늦게 따라가게 한다.</summary>
    public void Tick(float dt, float intensity)
    {
        if (intensity <= 0)
        {
            Clear();
            return;
        }

        var chest = rig.Head.parent;
        var crown = rig.Head.TransformPoint(Vector3.up * 2.1f);
        sources[0] = chest.position;
        sources[1] = rig.RightHand.parent.TransformPoint(Vector3.up * 1.24f);
        var left = rig.LeftHand.parent;
        // 팔을 뽑아 휘두를 때 연기는 어깨 자리에 남긴다.
        float detached = Mathf.InverseLerp(2, 4, Vector3.Distance(left.position, chest.position));
        sources[2] = Vector3.Lerp(left.TransformPoint(Vector3.up * 1.24f),
            chest.position + Vector3.up - rig.transform.right * 1.8f, detached);
        sources[3] = crown - rig.transform.right * .86f;
        sources[4] = crown + rig.transform.right * .86f;

        float follow = renderer.enabled ? 1 - Mathf.Exp(-5 * dt) : 1;
        for (int i = 0; i < Count; i++)
            trails[i] = Vector4.Lerp(trails[i], sources[i], follow);

        clock += dt;
        material.SetVectorArray("_Sources", sources);
        material.SetVectorArray("_Trails", trails);
        material.SetVector("_Flow", new Vector4(clock, Mathf.Clamp01(intensity), 0, 0));
        renderer.enabled = true;
    }

    public void Clear()
    {
        renderer.enabled = false;
        clock = 0;
    }
}
