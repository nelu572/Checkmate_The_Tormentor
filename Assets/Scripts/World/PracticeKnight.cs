using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>높이 1, 정면 +X를 기준으로 깎은 훈련장 체스 나이트의 메시를 만든다.</summary>
internal static class PracticeKnight
{
    static readonly (float height, float radius)[] foot =
    {
        (0, 0), (0, .246f), (.008f, .251f), (.018f, .251f), (.018f, .259f),
        (.026f, .268f), (.036f, .27f), (.054f, .27f), (.065f, .265f), (.071f, .25f),
        (.078f, .243f), (.085f, .242f), (.09f, .251f), (.102f, .257f), (.116f, .257f),
        (.134f, .249f), (.149f, .236f), (.168f, .21f), (.19f, .18f), (.203f, .17f),
        (.211f, .17f), (.218f, .19f), (.23f, .196f), (.242f, .194f), (.248f, .184f),
        (.252f, .146f), (.252f, 0)
    };

    // 목에서 말코로 갈수록 단면이 앞으로 기운다. 양 끝은 옆모습의 두 윤곽선 위에 놓인다.
    static readonly (float x, float y, float backX, float backY, float width)[] neck =
    {
        (.146f, .235f, -.157f, .235f, .15f), (.159f, .263f, -.175f, .263f, .162f),
        (.162f, .298f, -.185f, .312f, .158f), (.142f, .35f, -.196f, .375f, .145f),
        (.089f, .408f, -.204f, .45f, .136f), (.042f, .462f, -.208f, .535f, .126f),
        (.006f, .51f, -.202f, .61f, .117f), (-.021f, .558f, -.184f, .694f, .107f),
        (-.05f, .606f, -.155f, .761f, .101f), (-.043f, .649f, -.118f, .822f, .089f),
        (-.016f, .643f, -.071f, .856f, .106f), (.019f, .626f, -.009f, .877f, .122f),
        (.055f, .624f, .045f, .885f, .129f), (.081f, .637f, .099f, .849f, .12f),
        (.109f, .651f, .14f, .816f, .107f), (.132f, .644f, .166f, .778f, .091f),
        (.152f, .624f, .178f, .753f, .08f), (.166f, .598f, .198f, .724f, .072f),
        (.174f, .573f, .223f, .699f, .073f), (.187f, .556f, .25f, .685f, .079f),
        (.206f, .546f, .274f, .67f, .081f), (.223f, .547f, .29f, .649f, .074f),
        (.238f, .56f, .293f, .621f, .058f), (.25f, .573f, .284f, .6f, .041f),
        (.268f, .582f, .268f, .582f, 0)
    };

    static readonly (float x, float y, float backX, float backY, float width)[] ear =
    {
        (.054f, .852f, -.041f, .842f, .036f), (.062f, .889f, -.03f, .882f, .036f),
        (.061f, .938f, -.018f, .916f, .028f), (.053f, .978f, .005f, .953f, .017f),
        (.045f, .996f, .029f, .99f, .007f), (.039f, 1, .039f, 1, 0)
    };

    static readonly (float width, float height, float depth)[] eye =
    {
        (.033f, .024f, .004f), (.027f, .018f, .015f), (.024f, .016f, .02f),
        (.021f, .014f, .022f), (.013f, .01f, .024f), (.011f, .009f, .017f),
        (.008f, .007f, .01f), (0, 0, .01f)
    };

    // 갈기 한 가닥마다 목덜미에서 뒤로 휘어 내려가는 베지에 곡선을 따라간다.
    static readonly (Vector2 a, Vector2 b, Vector2 c, Vector2 d)[] mane =
    {
        (new(.025f, .823f), new(-.053f, .893f), new(-.154f, .904f), new(-.169f, .821f)),
        (new(-.012f, .8f), new(-.105f, .861f), new(-.189f, .852f), new(-.205f, .759f)),
        (new(-.044f, .762f), new(-.141f, .804f), new(-.224f, .785f), new(-.236f, .677f)),
        (new(-.06f, .707f), new(-.164f, .733f), new(-.244f, .703f), new(-.248f, .595f)),
        (new(-.068f, .647f), new(-.174f, .659f), new(-.257f, .623f), new(-.256f, .514f)),
        (new(-.072f, .586f), new(-.176f, .585f), new(-.263f, .539f), new(-.25f, .432f)),
        (new(-.07f, .517f), new(-.177f, .512f), new(-.255f, .453f), new(-.231f, .354f)),
        (new(-.067f, .458f), new(-.162f, .437f), new(-.237f, .381f), new(-.197f, .301f)),
        (new(-.059f, .399f), new(-.16f, .374f), new(-.221f, .309f), new(-.173f, .252f))
    };

    public static Mesh Create()
    {
        var vertices = new List<Vector3>(9600);
        var indices = new List<int>(56000);

        // 나란한 두 단면을 잇되 끝이 한 점으로 모이는 곳은 삼각형 부채꼴로 닫는다.
        void Surface(int sides, int lastRow, System.Func<int, float, float, Vector3> point, bool closedBottom = false)
        {
            int previous = 0, previousCount = 0;
            for (int row = 0; row <= lastRow; row++)
            {
                int start = vertices.Count;
                int count = row == lastRow || (row == 0 && closedBottom) ? 1 : sides;
                for (int j = 0; j < count; j++)
                {
                    float angle = j * (2 * PI / sides);
                    vertices.Add(point(row, Cos(angle), Sin(angle)));
                }
                for (int j = 0; row > 0 && j < sides; j++)
                {
                    int a = previous + j % previousCount, b = previous + (j + 1) % previousCount;
                    int c = start + j % count, d = start + (j + 1) % count;
                    if (count > 1) { indices.Add(a); indices.Add(c); indices.Add(d); }
                    if (previousCount > 1) { indices.Add(a); indices.Add(d); indices.Add(b); }
                }
                previous = start;
                previousCount = count;
            }
        }

        Surface(40, foot.Length - 1, (i, cos, sin) =>
        {
            var (y, r) = foot[i];
            return new Vector3(r * cos, y, r * sin);
        }, closedBottom: true);
        Surface(48, (neck.Length - 1) * 5, (i, cos, sin) => CarveFace(Section(neck, i, 5, cos, sin)));

        for (int side = -1; side <= 1; side += 2)
        {
            Surface(24, (ear.Length - 1) * 3, (i, cos, sin) =>
            {
                Vector3 p = Section(ear, i, 3, cos, sin);
                float hollow = Bell((p.x - .027f - .2f * (p.y - .93f)) / .019f, (p.y - .932f) / .039f);
                p.z += side * (.061f - .021f * hollow * Clamp01(p.z * side * 70));
                // 양쪽 귀가 옆에서 겹치지 않도록 한쪽만 뒤로 젖힌다.
                if (side < 0) p -= new Vector3(.42f, .07f, 0) * (p.y - .85f);
                return p;
            });
            Surface(24, eye.Length - 1, (i, cos, sin) =>
            {
                var (w, h, depth) = eye[i];
                float x = w * cos;
                float y = -side * h * sin - .19f * x;
                return new Vector3(.108f + x, .793f + y, side * (.074f - .58f * x - .5f * y + depth));
            });
        }

        foreach (var (a, b, c, d) in mane)
        {
            Surface(16, 10, (i, cos, sin) =>
            {
                float t = i / 10f, u = 1 - t;
                Vector2 center = a * (u * u * u) + b * (3 * u * u * t) + c * (3 * u * t * t) + d * (t * t * t);
                Vector2 tangent = ((b - a) * (u * u) + (c - b) * (2 * u * t) + (d - c) * (t * t)).normalized;
                Vector2 p = center + new Vector2(tangent.y, -tangent.x) * (cos * u * (.022f + .154f * t));
                float ridge = 1 - .1f * Bell((cos - .14f) / .25f, 0);
                return new Vector3(p.x, p.y, sin * u * (.038f + .246f * t) * ridge);
            });
        }

        var mesh = new Mesh { name = "Knight" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateNormals();
        return mesh;
    }

    /// <summary>윤곽의 제어점 사이를 캣멀롬 곡선으로 보간해 목과 머리를 끊김 없이 잇는다.</summary>
    static Vector3 Section((float x, float y, float backX, float backY, float width)[] profile,
        int row, int steps, float cos, float sin)
    {
        Vector3 At(int index)
        {
            var (x, y, bx, by, width) = profile[Clamp(index, 0, profile.Length - 1)];
            float k = (cos + 1) * .5f;
            return new Vector3(Lerp(bx, x, k), Lerp(by, y, k), width * sin);
        }

        int i = row / steps;
        float t = row % steps / (float)steps;
        Vector3 a = At(i - 1), b = At(i), c = At(i + 1), d = At(i + 2);
        return b + .5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (-a + 3 * b - 3 * c + d)));
    }

    static float Bell(float x, float y) => Exp(-x * x - y * y);

    /// <summary>나무 한 재질에서도 빛과 그림자로 눈두덩과 콧구멍, 입선이 읽히도록 표면을 깎는다.</summary>
    static Vector3 CarveFace(Vector3 p)
    {
        if (p.y < .5f) return p;
        float Mark(float x, float y, float w, float h, float slope = 0) =>
            Bell((p.x - x) / w, (p.y - y - slope * (p.x - x)) / h);

        float cheek = .014f * Mark(.037f, .714f, .052f, .06f) - .008f * Mark(.087f, .726f, .018f, .061f, -.5f);
        float brow = .019f * Mark(.11f, .825f, .051f, .018f, -.22f) - .018f * Mark(.109f, .795f, .037f, .022f, -.1f);
        float nose = .013f * Mark(.239f, .643f, .043f, .03f, -.5f) - .029f * Mark(.249f, .64f, .016f, .011f, .53f);
        float lip = Bell((p.y + .62f * p.x - .747f) / .008f, 0) * Clamp01((p.x - .176f) * 14);
        p.z = p.z * (1 - .23f * lip) + Clamp(p.z * 20, -1, 1) * (cheek + brow + nose);
        p.x -= .018f * lip;
        p.y += .012f * lip;
        return p;
    }
}
