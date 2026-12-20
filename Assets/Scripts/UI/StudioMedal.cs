using UnityEngine;
using UnityEngine.UIElements;

/// <summary>実績のリボンと刻印。アンロック前もシルエットで目標を区別する。</summary>
internal sealed class StudioMedal : VisualElement
{
    private readonly StudioMilestone award;

    public StudioMedal(StudioMilestone value)
    {
        award = value;
        pickingMode = PickingMode.Ignore;
        AddToClassList("medal");
        generateVisualContent += Paint;
    }

    private void Paint(MeshGenerationContext context)
    {
        var pen = context.painter2D;
        float scale = Mathf.Min(contentRect.width, contentRect.height) / 80f;
        if (scale <= 0) return;
        Vector2 Point(float x, float y) => new Vector2(x, y) * scale;
        Color32 Tint(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        void Shape(int color, params float[] points)
        {
            pen.fillColor = Tint(color);
            pen.BeginPath();
            pen.MoveTo(Point(points[0], points[1]));
            for (int i = 2; i < points.Length; i += 2) pen.LineTo(Point(points[i], points[i + 1]));
            pen.ClosePath();
            pen.Fill();
        }
        void Circle(int color, int x, int y, float r)
        {
            pen.fillColor = Tint(color);
            pen.BeginPath();
            pen.Arc(Point(x, y), scale * r, Angle.Degrees(0), Angle.Degrees(360));
            pen.ClosePath();
            pen.Fill();
        }

        int enamel = award.Id switch
        {
            "launch" => 0x206859, "growth" => 0x51804b, "incident" => 0xbf4a35,
            "recovery" => 0x347b94, "deadline" => 0x545b94, "debt" => 0x994a39,
            "welcome" => 0xad5a2e, "trio" => 0x236d8c, "nap" => 0x51458e, _ => 0x74568b
        };
        if (!award.Earned) enamel = 0xd4d4c7;
        int mark = award.Earned ? 0xfff3cc : 0x777e73;
        int gold = award.Earned ? 0xf7b947 : 0xc2c5b8;
        Shape(enamel, 23, 45, 41, 54, 29, 78, 23, 67, 10, 69);
        Shape(enamel, 39, 54, 57, 45, 70, 69, 57, 67, 51, 78);
        Circle(award.Earned ? 0xb87430 : 0xacb0a4, 40, 36, 32);
        Circle(gold, 40, 33, 32);
        Circle(award.Earned ? 0xffe39b : 0xe8e7dc, 40, 33, 28);
        Circle(enamel, 40, 33, 24);
        switch (award.Id)
        {
            case "launch":
                Shape(mark, 40,14, 45,27, 59,28, 48,37, 52,51, 40,43, 28,51, 32,37, 21,28, 35,27);
                break;
            case "growth":
                Shape(mark, 38,50, 38,39, 29,37, 22,24, 35,26, 40,34, 45,22, 57,18, 54,32, 43,38, 43,50);
                break;
            case "incident":
                Shape(mark, 35,16, 45,16, 43,38, 37,38);
                Circle(mark, 40, 46, 4);
                break;
            case "recovery":
                Shape(mark, 22,34, 27,29, 36,37, 53,20, 58,26, 36,48);
                break;
            case "deadline":
                Circle(mark, 40, 33, 17);
                Circle(enamel, 40, 33, 13);
                Shape(mark, 38,22, 42,22, 42,32, 49,36, 47,40, 38,35);
                break;
            case "debt":
                Shape(mark, 41,14, 54,31, 55,40, 49,49, 34,51, 25,43, 25,33, 31,25, 34,32);
                Shape(enamel, 41,32, 47,43, 41,49, 34,44);
                break;
            case "welcome":
                Circle(mark, 29, 25, 7);
                Circle(mark, 51, 25, 7);
                Circle(mark, 40, 36, 15);
                Circle(enamel, 34, 35, 2.5f);
                Circle(enamel, 46, 35, 2.5f);
                Shape(enamel, 37,40, 43,40, 40,43);
                break;
            case "trio":
                void Star(float x, float y) => Shape(mark, x,y-9, x+3,y-3, x+9,y-2, x+5,y+2,
                    x+6,y+8, x,y+5, x-6,y+8, x-5,y+2, x-9,y-2, x-3,y-3);
                Star(40, 21);
                Star(29, 39);
                Star(51, 39);
                break;
            case "nap":
                Circle(mark, 39, 34, 17);
                Circle(enamel, 46, 27, 15);
                Shape(mark, 50,18, 52,24, 58,26, 52,28, 50,34, 48,28, 42,26, 48,24);
                break;
            case "team":
                for (int i = 0; i < 4; i++) Circle(mark, 32 + 16 * (i % 2), 25 + 16 * (i / 2), 6.6f);
                break;
        }
    }
}
