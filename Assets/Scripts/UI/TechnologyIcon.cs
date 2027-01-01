using UnityEngine;
using UnityEngine.UIElements;

/// <summary>技術とAPI監視を表す自作の図記号。外部画像やフォントに依存しない。</summary>
public sealed class TechnologyIcon : VisualElement
{
    private readonly TechnologyId? _technology;

    /// <summary>技術IDに対応する図記号。未登録のIDには菱形を描く。</summary>
    public TechnologyIcon(TechnologyId technology) : this((TechnologyId?)technology) { }

    /// <summary>習熟の対象ではないAPI監視用の波形。</summary>
    public static TechnologyIcon Monitoring() => new TechnologyIcon(null);

    private TechnologyIcon(TechnologyId? technology)
    {
        _technology = technology;
        pickingMode = PickingMode.Ignore;
        AddToClassList("tech-icon");
        generateVisualContent += Paint;
    }

    private void Paint(MeshGenerationContext context)
    {
        float scale = Mathf.Min(contentRect.width, contentRect.height) / 24f;
        if (scale <= 0) return;
        var pen = context.painter2D;
        Vector2 Point(float x, float y) => new Vector2(x, y) * scale;
        void Fill(int rgb, params float[] points)
        {
            pen.fillColor = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            pen.BeginPath();
            pen.MoveTo(Point(points[0], points[1]));
            for (int i = 2; i < points.Length; i += 2) pen.LineTo(Point(points[i], points[i + 1]));
            pen.ClosePath();
            pen.Fill();
        }

        const int paper = 0xfffdf3;
        switch (_technology)
        {
            case TechnologyId.React: // 画面とサイドバー
                Fill(0x176582, 1,3, 23,3, 23,21, 1,21);
                Fill(paper, 3,8, 21,8, 21,19, 3,19);
                Fill(0x52bbcb, 5,10, 9,10, 9,17, 5,17);
                Fill(0x176582, 11,10, 19,10, 19,13, 11,13);
                break;
            case TechnologyId.NodeJs: // APIへの往復
                Fill(0x287451, 1,5, 14,5, 14,1, 23,7, 14,13, 14,9, 1,9);
                Fill(0x287451, 23,15, 10,15, 10,11, 1,17, 10,23, 10,19, 23,19);
                break;
            case TechnologyId.MySql: // 2段のテーブル
                Fill(0x006e79, 2,3, 22,3, 22,21, 2,21);
                Fill(paper, 5,9, 19,9, 19,12, 5,12);
                Fill(paper, 5,15, 19,15, 19,18, 5,18);
                break;
            case TechnologyId.PostgreSql: // DBのディスク
                Fill(0x4c5197, 2,5, 12,1, 22,5, 22,19, 12,23, 2,19);
                for (int y = 6; y <= 12; y += 6)
                    Fill(paper, 2,y, 12,y+4, 22,y, 22,y+2, 12,y+6, 2,y+2);
                break;
            case TechnologyId.Firebase: // 2つの役割を持つ雲
                Fill(0xb64c16, 1,12, 6,10, 9,4, 16,4, 19,10, 23,12, 23,18, 20,20, 4,20, 1,17);
                Fill(0xffda69, 9,9, 15,9, 12,13, 16,13, 9,20, 11,15, 7,15);
                break;
            case null:
                Fill(0xa23359, 1,11, 6,11, 10,1, 15,16, 17,11, 23,11, 23,14, 19,14,
                    15,23, 10,9, 8,14, 1,14);
                break;
            default:
                Fill(0x56675e, 1,12, 12,1, 23,12, 12,23);
                Fill(paper, 7,12, 12,7, 17,12, 12,17);
                break;
        }
    }
}
