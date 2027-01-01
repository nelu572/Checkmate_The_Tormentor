using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>훈련 모드에 따라 양쪽 누름쇠가 엇갈려 움직이는 탁상형 체스 시계이다.</summary>
internal sealed class PracticeClock : System.IDisposable
{
    const int Ebony = 0, Brass = 1, Ivory = 2, Red = 3;
    const float Spacing = .555f;
    static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    readonly MaterialPropertyBlock highlight = new();
    readonly MeshRenderer left, right;
    readonly Material wood;
    readonly Mesh body, button;
    float lever, emphasis;

    public Transform Root { get; }

    public PracticeClock(Transform parent)
    {
        Root = Forge.Group(parent, "Chess clock", Vector3.zero);
        wood = ChessWood.Material("281A17", .46f);
        var brass = Forge.Mat("ECB959", .65f, .52f, .12f);
        var ivory = Forge.Mat("FFF0C7", 0, .27f, .24f);
        var red = Forge.Mat("D82723", .1f, .47f, .12f);
        (body, button) = Build();
        Mount(Root, body).sharedMaterials = new[] { wood, brass, ivory, red };
        left = Mount(Forge.Group(Root, "Red plunger", Vector3.zero), button);
        right = Mount(Forge.Group(Root, "Gold plunger", Vector3.zero), button);
        left.sharedMaterial = red;
        right.sharedMaterial = brass;
        PositionButtons();
    }

    static MeshRenderer Mount(Transform root, Mesh mesh)
    {
        root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        return root.gameObject.AddComponent<MeshRenderer>();
    }

    public void Tick(float dt, bool dodging, bool near)
    {
        float next = MoveTowards(lever, dodging ? 1 : 0, dt * 6);
        float glow = MoveTowards(emphasis, near ? 1 : 0, dt * 5);
        if (next == lever && glow == emphasis) return;
        lever = next;
        emphasis = glow;
        PositionButtons();
    }

    // 눌린 쪽은 현재 모드이고, 가까이 다가가면 올라와 있는 반대쪽이 밝아진다.
    void PositionButtons()
    {
        float t = SmoothStep(0, 1, lever);
        Position(left, -Spacing, t);
        Position(right, Spacing, 1 - t);

        void Position(MeshRenderer part, float x, float lift)
        {
            part.transform.localPosition = new Vector3(x, 1.765f + .117f * lift, 0);
            var material = part.sharedMaterial;
            float strength = emphasis * lift;
            highlight.SetColor(Emission, material.GetColor(Emission) + material.color.linear * strength * .82f);
            part.SetPropertyBlock(strength > 0 ? highlight : null);
        }
    }

    /// <summary>받침, 시계함과 두 문자판은 한 메시로 고정하고 움직이는 두 버튼만 같은 메시를 공유한다.</summary>
    static (Mesh body, Mesh button) Build()
    {
        var vertices = new List<Vector3>();
        var faces = new List<int>[] { new(), new(), new(), new() };

        // 회전 단면의 네 사분면을 벌리면 같은 방식으로 모서리가 둥근 시계함을 만들 수 있다.
        void Turn(int slot, Matrix4x4 frame, Vector2 spread, params (float y, float r)[] profile)
        {
            const int sides = 40;
            var triangles = faces[slot];
            for (int row = 0; row < profile.Length; row++)
            for (int j = 0; j < sides; j++)
            {
                var (y, r) = profile[row];
                int quadrant = j / 10;
                float angle = spread == Vector2.zero ? j * (2 * PI / sides) : (quadrant + j % 10 / 9f) * PI * .5f;
                Vector3 p = new(r * Cos(angle), y, r * Sin(angle));
                if (r > 0)
                {
                    p.x += quadrant is 0 or 3 ? spread.x : -spread.x;
                    p.z += quadrant < 2 ? spread.y : -spread.y;
                }
                int v = vertices.Count;
                vertices.Add(frame.MultiplyPoint3x4(p));
                if (row == 0) continue;
                int next = j == sides - 1 ? v + 1 - sides : v + 1;
                if (r > 0)
                {
                    triangles.Add(v - sides); triangles.Add(v); triangles.Add(next);
                }
                if (profile[row - 1].r > 0)
                {
                    triangles.Add(v - sides); triangles.Add(next); triangles.Add(next - sides);
                }
            }
        }

        var up = Matrix4x4.identity;
        var round = Vector2.zero;
        Turn(Ebony, up, round, (0, 0), (0, .44f), (.035f, .49f), (.092f, .49f), (.12f, .46f),
            (.14f, .425f), (.16f, .44f), (.2f, .415f), (.27f, .3f), (.33f, .22f), (.39f, .21f),
            (.435f, .26f), (.45f, .32f), (.49f, .32f), (.52f, .28f), (.54f, .28f));
        Turn(Brass, up, round, (.069f, .493f), (.105f, .49f), (.123f, .458f));
        Turn(Brass, up, round, (.445f, .31f), (.46f, .33f), (.475f, .33f));
        var foot = new Vector2(1.115f, .274f);
        Turn(Ebony, up, foot, (.51f, 0), (.51f, .045f), (.545f, .085f), (.605f, .085f), (.63f, .06f), (.63f, 0));
        Turn(Brass, up, foot, (.56f, .088f), (.586f, .088f));

        var front = Quaternion.Euler(-90, 0, 0);
        var housing = Matrix4x4.TRS(Vector3.up * 1.15f, front, Vector3.one);
        var box = new Vector2(1.005f, .425f);
        Turn(Ebony, housing, box, (-.298f, 0), (-.298f, .115f), (-.28f, .14f), (-.24f, .15f),
            (.24f, .15f), (.28f, .142f), (.306f, .112f), (.306f, .076f), (.306f, 0));
        Turn(Brass, housing, box, (.286f, .14f), (.31f, .118f), (.31f, .092f), (.303f, .087f));

        for (int side = -1; side <= 1; side += 2)
        {
            float x = Spacing * side;
            var socket = Matrix4x4.Translate(new Vector3(x, 1.71f, 0));
            Turn(Brass, socket, round, (0, .17f), (.033f, .17f), (.052f, .139f), (.052f, .075f));
            var dial = Matrix4x4.TRS(new Vector3(x, 1.163f, 0), front, Vector3.one);
            Turn(Brass, dial, round, (.297f, .486f), (.33f, .495f), (.365f, .479f),
                (.374f, .457f), (.369f, .445f), (.34f, .433f));
            Turn(Ivory, dial, round, (.35f, .441f), (.35f, 0));
            Turn(Brass, dial, round, (.354f, .316f), (.354f, .31f));

            // 눈금과 바늘은 문자판 바로 위에 두어 서로 다른 각도에서 읽히게 한다.
            void Hand(int slot, float degrees, float start, float end, float width, float depth)
            {
                float a = degrees * Deg2Rad;
                Vector3 axis = new(Sin(a), 0, Cos(a));
                Vector3 edge = new Vector3(Cos(a), 0, -Sin(a)) * width;
                Vector3 center = Vector3.up * depth;
                int v = vertices.Count;
                vertices.Add(dial.MultiplyPoint3x4(center + axis * start - edge));
                vertices.Add(dial.MultiplyPoint3x4(center + axis * end - edge));
                vertices.Add(dial.MultiplyPoint3x4(center + axis * end + edge));
                vertices.Add(dial.MultiplyPoint3x4(center + axis * start + edge));
                var triangles = faces[slot];
                triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + 2);
                triangles.Add(v); triangles.Add(v + 2); triangles.Add(v + 3);
            }

            for (int i = 0; i < 60; i++)
            {
                bool hour = i % 5 == 0;
                Hand(Ebony, 6 * i, hour ? .328f : .387f, .418f, hour ? .015f : .004f, .357f);
            }
            Hand(Ebony, side < 0 ? -63 : 105, -.04f, .224f, .025f, .364f);
            Hand(Ebony, side < 0 ? 34 : -28, -.045f, .342f, .015f, .373f);
            Hand(Red, side < 0 ? 146 : -131, -.068f, .374f, .008f, .382f);
            Turn(Brass, dial, round, (.356f, .046f), (.39f, .046f), (.401f, .03f), (.4f, 0));
        }

        Mesh Finish(string name, int slots)
        {
            var mesh = new Mesh { name = name, subMeshCount = slots };
            mesh.SetVertices(vertices);
            for (int i = 0; i < slots; i++) mesh.SetTriangles(faces[i], i, false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        var clock = Finish("Tournament clock", faces.Length);
        vertices.Clear();
        faces[0].Clear();
        Turn(0, up, round, (-.15f, .08f), (0, .08f), (.008f, .163f), (.028f, .194f),
            (.077f, .194f), (.097f, .174f), (.102f, .134f), (.102f, 0));
        return (clock, Finish("Clock plunger", 1));
    }

    public void Dispose()
    {
        if (Root) Object.Destroy(Root.gameObject);
        Object.Destroy(body);
        Object.Destroy(button);
        Object.Destroy(wood);
    }
}
