using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>1인칭 시점의 검과 건틀릿을 만들고 공격 진행도에 맞춰 움직인다.</summary>
public sealed class Blade : MonoBehaviour
{
    const int Samples = 18;
    readonly Vector3[] ribbon = new Vector3[Samples * 4];
    Transform grip;
    Mesh trail;
    MeshRenderer trailRenderer;
    Vector2 sway;

    public void Build()
    {
        grip = Forge.Group(transform, "Sword", Vector3.zero);
        var steel = Resources.Load<Shader>("BladeSteel");
        var brass = new Material(steel) { name = "Gilt brass" };
        brass.SetColor("_Tint", new Color(.98f, .76f, .42f));
        var blade = new Material(steel) { name = "Honed steel" };
        blade.SetFloat("_Blade", 1);
        var ebony = ChessWood.Material("271B13", .58f);
        var leather = Forge.Mat("251F1C", .04f, .33f, .08f);

        BuildSteel(blade);
        BuildHilt(ebony, brass);
        BuildGlove(leather, brass);
        BuildTrail(Forge.Mat("FFDA98", .30f, .62f, .93f));
        foreach (var part in GetComponentsInChildren<MeshRenderer>())
            part.shadowCastingMode = ShadowCastingMode.Off;
        Pose(-1, 1, 0, 0, Vector2.zero, 0);
    }

    /// <summary>칼날의 길이를 따라 폭과 두께를 좁히며 중앙 홈과 양쪽 날을 깎는다.</summary>
    void BuildSteel(Material steel)
    {
        // 검신을 따라 잰 높이, 반폭, 반두께
        Vector3[] sections = {
            new(.120f, .029f, .008f), new(.180f, .029f, .008f), new(.192f, .026f, .007f),
            new(.320f, .025f, .0065f), new(.860f, .018f, .005f), new(1.03f, .015f, .004f),
            new(1.105f, .011f, .003f), new(1.18f, 0, 0)
        };
        Vector2[] profile = { new(0, .57f), new(.14f, .60f), new(.21f, .86f), new(.27f, 1),
            new(.71f, .68f), new(.75f, .60f), new(1, 0) };
        var points = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        foreach (int x in new[] { -1, 1 })
        foreach (int z in new[] { -1, 1 })
        for (int j = 0; j < profile.Length - 1; j++)
        {
            for (int i = 0; i < sections.Length; i++)
            {
                var s = sections[i];
                int v = points.Count;
                for (int k = 0; k < 2; k++)
                {
                    var p = profile[j + (x == z ? k : 1 - k)];
                    points.Add(new Vector3(x * s.y * p.x, s.x, z * s.z * p.y));
                    uv.Add(new Vector2(x * p.x, s.x));
                }
                if (i == 0) continue;
                triangles.Add(v - 2); triangles.Add(v - 1); triangles.Add(v);
                if (i == sections.Length - 1) continue;
                triangles.Add(v); triangles.Add(v - 1); triangles.Add(v + 1);
            }
        }
        var edge = Forge.MeshPart(grip, "Fullered blade", points.ToArray(), triangles.ToArray(), steel);
        edge.GetComponent<MeshFilter>().sharedMesh.SetUVs(0, uv);
    }

    /// <summary>가느다란 황동 테와 구부린 장갑 손가락을 중심선을 따라 둥글게 마감한다.</summary>
    static Transform Sweep(Transform parent, string name, Material material, Vector3 guide, params Vector4[] path)
    {
        const int sides = 32;
        var points = new Vector3[path.Length * sides];
        var triangles = new int[(path.Length - 1) * sides * 6];
        int index = 0;
        for (int i = 0; i < path.Length; i++)
        {
            Vector3 at = path[i];
            Vector3 tangent = ((Vector3)path[Mathf.Min(path.Length - 1, i + 1)]
                - (Vector3)path[Mathf.Max(0, i - 1)]).normalized;
            var across = Vector3.Cross(tangent, guide).normalized;
            var up = Vector3.Cross(tangent, across);
            for (int j = 0; j < sides; j++)
            {
                float angle = 2 * Mathf.PI * j / sides;
                int v = i * sides + j, next = i * sides + (j + 1) % sides;
                points[v] = at + path[i].w * (Mathf.Cos(angle) * across + Mathf.Sin(angle) * up);
                if (i == 0) continue;
                triangles[index++] = v - sides; triangles[index++] = next - sides; triangles[index++] = v;
                triangles[index++] = v; triangles[index++] = next - sides; triangles[index++] = next;
            }
        }
        return Forge.MeshPart(parent, name, points, triangles, material);
    }

    static void Band(Transform parent, Material mat, float y, float width, float radius)
    {
        Sweep(parent, "Beaded edge", mat, Vector3.forward,
            new(0, y - width, 0, radius * .91f), new(0, y - width * .61f, 0, radius * .993f),
            new(0, y, 0, radius), new(0, y + width * .61f, 0, radius * .993f),
            new(0, y + width, 0, radius * .91f));
    }

    void BuildHilt(Material wood, Material brass)
    {
        Forge.Ring(grip, new(0, -.022f, 0), .24f, .016f, .017f, wood, 48);
        Band(grip, brass, -.117f, .004f, .018f);
        Band(grip, brass, .067f, .003f, .018f);
        var pommel = ChessWood.Make(grip, "pawn", .079f, wood);
        pommel.SetLocalPositionAndRotation(Vector3.down * .126f, Quaternion.Euler(0, 0, 180));
        Band(pommel, brass, .045f, .018f, .316f);
        Band(pommel, brass, .60f, .014f, .211f);

        var guard = Forge.Group(grip, "Guard", Vector3.up * .108f);
        foreach (int sign in new[] { -1, 1 })
        {
            var arm = ChessWood.Make(guard, "pawn", .138f, wood);
            arm.localScale = Vector3.Scale(arm.localScale, new(.70f, 1, .70f));
            arm.SetLocalPositionAndRotation(new(.017f * sign, 0, 0), Quaternion.Euler(0, 0, -sign * 84));
            Band(arm, brass, .050f, .016f, .315f);
            Band(arm, brass, .230f, .016f, .228f);
            Band(arm, brass, .596f, .019f, .215f);
        }
        Forge.Ring(guard, Vector3.zero, .076f, .021f, .035f, brass, 48);
        Band(guard, brass, .039f, .003f, .036f);
        var badge = Forge.Group(guard, "King's seal", Vector3.zero);
        badge.localRotation = Quaternion.Euler(-90, 0, 0);
        Forge.Ring(badge, Vector3.zero, .069f, .038f, .038f, wood, 48);
        Band(badge, brass, .032f, .004f, .039f);
        Band(badge, brass, .034f, .002f, .033f);
        var relief = ChessWood.Make(guard, "king", .049f, brass);
        relief.localScale = Vector3.Scale(relief.localScale, new(1.15f, 1, .39f));
        relief.localPosition = new(0, -.024f, -.035f);
    }

    void BuildGlove(Material hide, Material brass)
    {
        // 손바닥 뒤에서 손가락을 감고 검지와 중지 위에 엄지를 얹는다.
        Forge.Orb(grip, new(.033f, -.006f, 0), new(.060f, .103f, .058f), hide);
        for (int i = 0; i < 4; i++)
        {
            var finger = Sweep(grip, "Finger", hide, Vector3.up,
                new(.043f, -.004f, .003f, .014f), new(.037f, -.001f, .021f, .015f),
                new(.026f, .001f, .030f, .014f), new(.007f, .002f, .033f, .013f),
                new(-.008f, .002f, .032f, .012f), new(-.017f, .002f, .029f, .0135f),
                new(-.025f, .001f, .020f, .014f), new(-.029f, 0, .008f, .013f),
                new(-.029f, 0, -.005f, .012f), new(-.028f, 0, -.009f, .0115f),
                new(-.027f, -.001f, -.013f, .0126f), new(-.022f, -.002f, -.021f, .012f),
                new(-.010f, -.003f, -.027f, .0115f), new(-.003f, -.003f, -.028f, .009f),
                new(.001f, -.003f, -.028f, 0));
            finger.localPosition = new(0, .038f - i * .024f, 0);
            finger.localEulerAngles = new(0, i * 4 - 6, i * 3 - 5);
            if (i == 3) finger.localScale = new(.95f, .88f, .93f);
        }
        Sweep(grip, "Thumb", hide, Vector3.forward,
            new(.043f, -.036f, -.016f, .020f), new(.041f, -.019f, -.026f, .023f),
            new(.037f, .000f, -.034f, .022f), new(.029f, .019f, -.041f, .017f),
            new(.024f, .025f, -.044f, .015f), new(.017f, .031f, -.046f, .016f),
            new(.009f, .034f, -.047f, .015f), new(-.005f, .034f, -.048f, .014f),
            new(-.013f, .030f, -.047f, .012f), new(-.018f, .027f, -.046f, .009f),
            new(-.021f, .025f, -.045f, 0));
        var cuff = Forge.Group(grip, "Cuff", new(.049f, -.032f, -.005f));
        cuff.localRotation = Quaternion.Euler(0, 0, 52);
        Sweep(cuff, "Sleeve", hide, Vector3.forward,
            new(0, -.34f, 0, .070f), new(0, -.12f, 0, .058f), new(0, -.087f, 0, .053f),
            new(0, -.063f, 0, .050f), new(0, -.044f, 0, .046f), new(0, -.029f, 0, .047f),
            new(0, -.010f, 0, .042f), new(0, .005f, 0, .033f), new(0, .017f, 0, 0));
        Band(cuff, brass, -.052f, .0025f, .050f);
        Band(cuff, brass, -.062f, .0015f, .051f);
    }

    void BuildTrail(Material crystal)
    {
        var indices = new int[(Samples - 1) * 12];
        for (int i = 0; i < indices.Length / 6; i++)
        {
            int v = i * 2, j = i * 6;
            indices[j] = v;
            indices[j + 1] = v + 1;
            indices[j + 2] = v + 4;
            indices[j + 3] = v + 4;
            indices[j + 4] = v + 1;
            indices[j + 5] = v + 5;
        }
        var arc = Forge.MeshPart(transform, "Slash", ribbon, indices, crystal);
        trail = arc.GetComponent<MeshFilter>().sharedMesh;
        trail.MarkDynamic();
        trailRenderer = arc.GetComponent<MeshRenderer>();
    }

    // 양 방향 모두 37% 지점에서 날이 화면 중앙을 가로지른다.
    static void Swing(float t, int side, out Vector3 position, out Quaternion rotation)
    {
        bool right = side > 0;
        Vector3 Curve(Vector3 rest, Vector3 start, Vector3 strike, Vector3 finish)
        {
            if (t < .18f) return Vector3.Lerp(rest, start, Mathf.SmoothStep(0, 1, t / .18f));
            if (t > .56f) return Vector3.Lerp(finish, rest, Mathf.SmoothStep(0, 1, (t - .56f) / .44f));
            float s = Mathf.SmoothStep(0, 1, (t - .18f) / .38f);
            return Vector3.Lerp(start, finish, s) + (strike - (start + finish) * .5f) * (4 * s * (1 - s));
        }
        position = Curve(new(.34f, -.259f, .46f),
            right ? new(.42f, -.15f, .40f) : new(-.105f, -.30f, .372f),
            right ? new(.20f, -.18f, .58f) : new(.03f, -.22f, .59f),
            right ? new(-.17f, -.31f, .39f) : new(.37f, -.13f, .445f));
        var angles = Curve(new(50, 7, 9),
            right ? new(46, 40, 24) : new(88, -64, -35),
            right ? new(74, -19, 4) : new(68, -3, -8),
            right ? new(95, -66, -36) : new(42, 51, 24));
        rotation = Quaternion.Euler(angles.x, angles.y, 0) * Quaternion.AngleAxis(angles.z, Vector3.up);
    }

    public void Pose(float swing, int side, float clock, float movement, Vector2 look, float dash)
    {
        sway = Vector2.Lerp(sway, Vector2.ClampMagnitude(look, 32), 1 - Mathf.Exp(-16 * Time.deltaTime));
        Vector3 offset = new(Mathf.Sin(clock * 9) * movement * .013f - sway.x * .0007f,
            Mathf.Sin(clock * 18) * movement * .008f + Mathf.Sin(clock * 2.1f) * .004f - sway.y * .0006f - dash * .043f,
            -dash * .025f);
        Swing(swing, side, out var pos, out var rot);
        grip.SetLocalPositionAndRotation(pos + offset, rot);
        trailRenderer.enabled = swing > .21f && swing < .68f;
        if (!trailRenderer.enabled) return;

        // 지나온 칼끝의 경로를 카메라 좌표에서 다시 그려 시점 회전과 프레임 속도에 영향을 받지 않는다.
        float last = Mathf.Min(.56f, swing);
        float fade = Mathf.Clamp01((.68f - swing) / .15f);
        for (int i = 0; i < Samples; i++)
        {
            float f = i / (Samples - 1f);
            float t = Mathf.Lerp(Mathf.Max(.18f, swing - .19f), last, f);
            Swing(t, side, out var p, out var q);
            Vector3 axis = q * Vector3.up;
            // 반대 방향으로 휘두를 때도 잔상의 앞면이 카메라를 향하게 한다.
            float w = Mathf.Sin(Mathf.PI * f) * .016f * fade * (side > 0 ? -1 : 1);
            int k = 4 * i;
            ribbon[k] = p + offset + axis * (1.12f - w);
            ribbon[k + 1] = p + offset + axis * (1.12f + w);
            ribbon[k + 2] = p + offset + axis * (.84f - w * .34f);
            ribbon[k + 3] = p + offset + axis * (.84f + w * .34f);
        }
        trail.vertices = ribbon;
        trail.RecalculateNormals();
        trail.RecalculateBounds();
    }
}
