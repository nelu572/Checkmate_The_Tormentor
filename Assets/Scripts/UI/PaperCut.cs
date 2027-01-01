using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mathf;

/// <summary>체스 기호와 인쇄물의 잘린 단면을 캔버스 위에 그리는 도형이다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class PaperCut : Graphic
{
    public enum Form { Band, Torn, Edge, Pointer, Flash, Check, Diamond, Crown, Shield, Pawn, Blade, Bow, Reticle, Gear, Heart }

    public Form shape;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect r = rectTransform.rect;
        int Point(float x, float y)
        {
            int i = mesh.currentVertCount;
            mesh.AddVert(new Vector3(r.x + r.width * x, r.y + r.height * y, 0), color, Vector2.zero);
            return i;
        }
        void Tri(float x, float y, float x1, float y1, float x2, float y2)
        {
            mesh.AddTriangle(Point(x, y), Point(x1, y1), Point(x2, y2));
        }
        void Quad(float x, float y, float x1, float y1, float x2, float y2, float x3, float y3)
        {
            int start = Point(x, y);
            Point(x1, y1);
            Point(x2, y2);
            Point(x3, y3);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
        void Box(float x, float y, float w, float h) => Quad(x, y, x, y+h, x+w, y+h, x+w, y);
        void Circle(float x, float y, float radius, float inner = 0)
        {
            for (int i = 0; i < 36; i++)
            {
                float a = i * PI / 18, b = (i + 1) * PI / 18;
                Quad(x + Cos(a)*inner, y + Sin(a)*inner, x + Cos(a)*radius, y + Sin(a)*radius,
                    x + Cos(b)*radius, y + Sin(b)*radius, x + Cos(b)*inner, y + Sin(b)*inner);
            }
        }

        switch (shape)
        {
            case Form.Band:
                Quad(0, 0, .06f, 1, 1, 1, .94f, 0);
                break;
            case Form.Torn:
                Quad(.03f, 0, .075f, .97f, .99f, .91f, .9f, .105f);
                Tri(0, .8f, .22f, .87f, .1f, .4f);
                Tri(.04f, .1f, .22f, 1, .66f, .92f);
                Tri(.39f, .15f, 1, .48f, .87f, .05f);
                break;
            case Form.Edge:
                Tri(0, 0, .14f, 1, 1, .65f);
                break;
            case Form.Pointer:
                Quad(.02f, .09f, .38f, .5f, 1, .6f, .48f, .12f);
                Quad(0, 1, .46f, .9f, 1, .6f, .39f, .5f);
                break;
            case Form.Flash:
                for (int i = 0; i < 8; ++i)
                {
                    float a = i * PI / 4;
                    float len = i % 2 == 0 ? .5f : .27f;
                    Tri(.5f + .115f * Cos(a - PI/2), .5f + .115f * Sin(a - PI/2),
                        .5f + len * Cos(a), .5f + len * Sin(a),
                        .5f + .115f * Cos(a + PI/2), .5f + .115f * Sin(a + PI/2));
                }
                break;
            case Form.Check:
                int n = Max(2, RoundToInt(r.width / r.height * 2));
                for (int i = 0; i < n; i++)
                    Box(i / (float)n, i % 2 * .5f, 1f/n, .5f);
                break;
            case Form.Diamond:
                Quad(0, .5f, .5f, 1, 1, .5f, .5f, 0);
                break;
            case Form.Crown:
                Quad(.13f, .24f, 0, .84f, .42f, .51f, .5f, .24f);
                Tri(.21f, .24f, .5f, 1, .79f, .24f);
                Quad(.5f, .24f, .58f, .51f, 1, .84f, .87f, .24f);
                Box(.14f, .025f, .72f, .13f);
                break;
            case Form.Shield:
                Quad(.055f, .92f, .5f, 1, .945f, .92f, .5f, .6f);
                Quad(.055f, .92f, .945f, .92f, .856f, .38f, .144f, .38f);
                Tri(.144f, .38f, .5f, .01f, .856f, .38f);
                break;
            case Form.Pawn:
                Circle(.5f, .77f, .223f);
                Box(.26f, .485f, .48f, .082f);
                Quad(.21f, .17f, .4f, .51f, .6f, .51f, .79f, .17f);
                Quad(.12f, 0, .18f, .13f, .82f, .13f, .88f, 0);
                break;
            case Form.Heart:
                Tri(0, .53f, 1, .53f, .5f, 0);
                Box(0, .53f, 1, .26f);
                Quad(0, .79f, .17f, .97f, .34f, .97f, .5f, .79f);
                Quad(.5f, .79f, .66f, .97f, .83f, .97f, 1, .79f);
                break;
            case Form.Blade:
                Quad(.415f, .33f, .405f, .84f, .595f, .84f, .585f, .33f);
                Tri(.405f, .84f, .5f, 1, .595f, .84f);
                Box(.215f, .237f, .57f, .074f);
                Box(.46f, 0, .08f, .25f);
                Circle(.5f, .04f, .065f);
                break;
            case Form.Bow:
                for (int i = 0; i < 18; i++)
                {
                    float a = i * PI / 18, b = (i + 1) * PI / 18;
                    Quad(.23f + Sin(a)*.41f, .5f + Cos(a)*.495f, .23f + Sin(a)*.49f, .5f + Cos(a)*.495f,
                         .23f + Sin(b)*.49f, .5f + Cos(b)*.495f, .23f + Sin(b)*.41f, .5f + Cos(b)*.495f);
                }
                Quad(.23f, .995f, .265f, .995f, .08f, .5f, .04f, .5f);
                Quad(.04f, .5f, .08f, .5f, .265f, .005f, .23f, .005f);
                Box(.05f, .47f, .82f, .06f);
                Tri(.77f, .61f, 1, .5f, .77f, .39f);
                break;
            case Form.Reticle:
                Circle(.5f, .5f, .49f, .39f);
                Circle(.5f, .5f, .115f);
                break;
            case Form.Gear:
                Circle(.5f, .5f, .39f, .18f);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * PI / 4;
                    float x = Cos(a), y = Sin(a);
                    Quad(.5f + .34f*x - .12f*y, .5f + .34f*y + .12f*x,
                         .5f + .49f*x - .08f*y, .5f + .49f*y + .08f*x,
                         .5f + .49f*x + .08f*y, .5f + .49f*y - .08f*x,
                         .5f + .34f*x + .12f*y, .5f + .34f*y - .12f*x);
                }
                break;
        }
    }
}
