using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>計画画面の撮影専用セット。状態の読み取りと演出のみを扱う。</summary>
internal sealed partial class StudioOffice : MonoBehaviour
{
    private const int Ink = 0x432f30, Cream = 0xffefcf, Wood = 0xd18a50;
    private readonly List<Mesh> meshes = new();
    private readonly List<Seat> seats = new();
    private int visible;
    private Material clay;
    private Camera lens;
    private GameSimulation boundGame;
    private int _day, _hour;
    public StudioCamera Viewpoint { get; private set; }
    public void Home() => Viewpoint.Home(visible);
    public void Focus(int index) => Viewpoint.Focus(seats[index].Root);
    private Transform _hourHand, _minuteHand;
    private int _shownMinute = -1;
    private static readonly int DaylightId = Shader.PropertyToID("_Daylight");
    private Transform warning;
    private readonly List<Transform> icons = new();
    public RenderTexture Image { get; private set; }
    public StudioMotion Motion { get; set; }
    public int ClockSpeed { get; set; }
    private bool Still => Motion == StudioMotion.Off;

    private sealed class Seat
    {
        public Transform Head, Eyes, Paws, Lamp, Alert, Rest, Monitor;
        public bool Working, Tired, Walking, Returning, Snap;
        public Transform Seed, Cheeks, Dream;
        public Vector3[] Route;
        public float Travel, PathLength, StartWait, Lead;
        public bool Absent, Lunch, Snack, Leaving;
        public bool CanChat => !Absent && !Lunch && !Working && !Tired && !Walking && Distance <= 0;
        public Transform Bay, Root, Body, Marker, BreakItem;
        public readonly Transform[] Feet = new Transform[2];
        public VisualElement DeskHit, PetHit;
        public Vector3 Home, Corner, Turn, End;
        public float First, Second, Last, Distance, Wait, Facing, Stride;
        public int Variant = -1;
        public readonly List<Transform> Coats = new();
    }

    private Transform Part(StudioMesh shape, string label, Transform parent = null)
    {
        var obj = new GameObject(label) { layer = 30 };
        obj.transform.SetParent(parent == null ? transform : parent, false);
        var mesh = shape.Bake(label);
        meshes.Add(mesh);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        obj.AddComponent<MeshRenderer>().sharedMaterial = clay;
        return obj.transform;
    }

    public void Build()
    {
        transform.position = new Vector3(0, 0, 5000);
        clay = new Material(Resources.Load<Shader>("StudioClay"));
        Image = new RenderTexture(1920, 800, 24) { name = "Hamware Office", antiAliasing = 4 };
        Image.Create();
        lens = new GameObject("Studio Lens").AddComponent<Camera>();
        lens.transform.SetParent(transform, false);
        lens.targetTexture = Image;
        lens.orthographic = true;
        lens.cullingMask = 1 << 30;
        lens.clearFlags = CameraClearFlags.SolidColor;
        lens.backgroundColor = new Color32(166, 208, 184, 255);
        lens.nearClipPlane = .1f;
        lens.farClipPlane = 50;
        Viewpoint = new StudioCamera(lens);
        Room();
    }

    public void ShowTime(WeekClock clock)
    {
        int minute = clock.Hour * 60 + clock.Minute;
        if (minute == _shownMinute) return;
        _shownMinute = minute;
        var light = new StudioDaylight(clock);
        _hourHand.localRotation = Quaternion.Euler(0, 0, -light.HourDegrees);
        _minuteHand.localRotation = Quaternion.Euler(0, 0, -light.MinuteDegrees);
        clay.SetVector(DaylightId, new Vector4(light.Day, light.Elevation, light.Sunset, light.Night));
        Color day = Color.Lerp(new Color32(175, 213, 192, 255), new Color32(143, 203, 199, 255), light.Day);
        var sky = Color.Lerp(day, new Color32(248, 165, 119, 255), light.Sunset);
        lens.backgroundColor = Color.Lerp(sky, new Color32(41, 53, 87, 255), light.Night);
    }

    private Transform ClockHand(string label, float length, float width, float z, int color)
    {
        var shape = new StudioMesh();
        shape.Box(0, length * .5f, 0, width, length, .04f, color);
        var hand = Part(shape, label);
        hand.localPosition = new Vector3(3.46f, 2.29f, z);
        return hand;
    }

    private void Room()
    {
        var room = new StudioMesh();
        // 切り取った床の縁、木口と巾木。
        room.Box(.18f, -.66f, -.08f, 14.49f, .08f, 8.52f, 0x7caf9b);
        room.Box(0, -.37f, 0, 14.3f, .46f, 8.45f, 0x945534, .13f);
        room.Box(0, -.20f, 0, 14.4f, .18f, 8.5f, 0xc07a43);
        int[] planks = { 0xeab272, 0xf1be86, 0xeab57c, 0xe5ac71, 0xf4c48b };
        for (int row = 0; row < 12; row++)
        {
            float x = -7.15f;
            for (int col = 0; x < 7.14f; col++)
            {
                float w = Mathf.Min(7.15f - x, col == 0 ? 1.65f + row % 3 : 3.9f);
                room.Box(x + w / 2, -.065f, -3.85f + .70f * row, w - .016f, .13f, .685f, planks[(row * 3 + col) % 5]);
                x += w;
            }
        }
        room.Box(0, 1.65f, 4.08f, 14.34f, 3.3f, .23f, 0xffe4b2);
        room.Box(-7.04f, 1.65f, 0, .23f, 3.3f, 8.4f, 0xb5edd1);
        room.Box(0, 3.34f, 4.08f, 14.4f, .16f, .32f, Wood);
        room.Box(-7.04f, 3.34f, 0, .32f, .16f, 8.49f, Wood);
        room.Box(-6.9f, .14f, 0, .12f, .28f, 8.4f, Wood);
        room.Box(0, .14f, 3.9f, 14, .28f, .12f, Wood);
        room.Box(-7.04f, 1.68f, -4.14f, .31f, 3.36f, .2f, Wood);
        room.Box(7.06f, 1.68f, 4.05f, .2f, 3.36f, .3f, Wood);
        // 大きな出窓と外の木々。
        room.Box(-3.7f, 2, 3.86f, 5.7f, 2.3f, .19f, Wood);
        room.Finish = StudioMesh.Surface.Sky;
        room.Box(-3.7f, 2, 3.74f, 5.43f, 2.08f, .09f, 0x9ce1f0);
        room.Finish = StudioMesh.Surface.Trees;
        for (int i = 0; i < 8; i++)
            room.Oval(-5.96f + i * .65f, 1.45f, 3.63f - .018f * i, .89f, .95f + i % 3 * .18f, .11f, i % 2 == 0 ? 0x88be6f : 0x56a580);
        room.Finish = StudioMesh.Surface.Clay;
        for (int i = -1; i <= 1; i += 2) room.Box(-3.7f + i * .91f, 2, 3.49f, .10f, 2.15f, .14f, Cream);
        room.Box(-3.7f, 2.48f, 3.48f, 5.47f, .105f, .13f, Cream);
        room.Box(-3.7f, .94f, 3.57f, 5.83f, .17f, .82f, 0xf9ca84);
        Plant(room, -1.48f, 1.03f, 3.55f, .49f);
        Plant(room, -5.95f, 1.03f, 3.55f, .57f);
        // スプリントボード、時計
        room.Box(1.05f, 2, 3.8f, 2.97f, 1.95f, .23f, 0xa2643e);
        room.Box(1.05f, 2, 3.65f, 2.74f, 1.74f, .12f, 0xcd894b);
        for (int i = 0; i < 6; i++)
        {
            float x = .22f + i % 3 * .82f, y = 1.68f + (i / 3) * .72f;
            room.Box(x, y, 3.55f, .62f, .52f, .05f, new[] { 0xffe98e, 0xff9981, 0xb4e7cb }[i % 3], .02f, 0, i % 2 == 0 ? -6 : 4);
            room.Oval(x, y + .19f, 3.5f, .10f, .10f, .08f, Ink);
            room.Box(x, y, 3.5f, .39f, .04f, .02f, 0xab754a);
        }
        room.Oval(3.46f, 2.29f, 3.77f, 1.38f, 1.38f, .28f, 0x37645b);
        room.Oval(3.46f, 2.29f, 3.59f, 1.14f, 1.14f, .12f, Cream);
        for (int i = 0; i < 12; i++)
        {
            float angle = i * Mathf.PI / 6;
            float dot = i % 3 == 0 ? .092f : .048f;
            room.Oval(3.46f + .48f * Mathf.Sin(angle), 2.29f + .48f * Mathf.Cos(angle), 3.52f, dot, dot, .034f, Ink);
        }
        _hourHand = ClockHand("Hour hand", .32f, .104f, 3.49f, Ink);
        _minuteHand = ClockHand("Minute hand", .46f, .066f, 3.44f, 0xb64b2f);
        room.Oval(3.46f, 2.29f, 3.395f, .13f, .13f, .065f, 0x37645b);
        // 本棚と休憩用のコーヒースタンド
        room.Box(5.6f, 1.05f, 3.46f, 2.58f, 2.10f, .78f, 0xa76439);
        int[] books = { 0x458c83, 0xfdb84e, 0xe97554, 0xffe9b9, 0x6ea6b7 };
        for (int j = 0; j < 2; j++)
        {
            room.Box(5.6f, .58f + j, 3.03f, 2.37f, .86f, .1f, 0x744831);
            for (int i = 0; i < 8; i++)
            {
                float h = .52f + ((i + 3 * j) % 4) * .09f;
                room.Box(4.61f + i * .28f, .16f + j + h / 2, 2.89f, .25f, h, .45f, books[(i + 2 * j) % 5]);
                room.Box(4.61f + i * .28f, .3f + j, 2.65f, .19f, .05f, .018f, Cream);
            }
            room.Box(5.6f, 1.09f + j, 3.25f, 2.65f, .14f, 1.29f, 0xf3bb78);
        }
        Plant(room, 6.17f, 2.17f, 3.2f, .67f);
        room.Box(-6.29f, .55f, .61f, 1.12f, 1.1f, 2.75f, 0x478a7b);
        room.Box(-6.29f, 1.14f, .61f, 1.28f, .14f, 2.87f, 0xffc879);
        room.Box(-6.29f, 1.67f, 1.1f, .75f, .93f, 1.06f, 0x39474b);
        room.Box(-5.92f, 1.99f, 1.1f, .36f, .33f, 1.08f, 0xd96a43);
        room.Box(-5.81f, 1.36f, 1.1f, .37f, .3f, .38f, Cream);
        Plant(room, -6.35f, 1.22f, -.24f, .61f);
        for (int i = 0; i < 2; i++)
        {
            float z = -2.97f + i * 1.31f;
            room.Box(-6.86f, 2.08f, z, .14f, 1.48f, 1.11f, Cream);
            room.Box(-6.77f, 2.08f, z, .06f, 1.27f, .91f, i == 0 ? 0xf3ae52 : 0x508b84);
            room.Oval(-6.71f, 2.21f, z, .08f, .55f, .55f, Cream);
        }
        Plant(room, -6.14f, 0, -3.27f, 1.26f);
        Plant(room, 6.19f, 0, -2.85f, 1.19f);
        Plant(room, 6.46f, 0, -.71f, .68f);
        // 大判のラグ。奥は散歩用の通路。
        room.Box(0, .023f, -1.03f, 9.5f, .046f, 4.67f, 0x34675e);
        room.Box(0, .055f, -1.03f, 9.35f, .035f, 4.52f, 0xffe5a2);
        room.Box(0, .078f, -1.03f, 9.15f, .025f, 4.32f, 0x589b89);
        for (int j = -1; j <= 1; j += 2)
            for (int i = 0; i < 26; i++) room.Box(-4.45f + .35f * i, .026f, -1.03f + j * 2.41f, .18f, .034f, .26f, Cream);
        // 机の間のサービス端末。公開済み機能の数に対応するランプ。
        room.Box(0, .24f, -2.17f, 1.42f, .32f, .74f, 0xae6e47, .13f);
        room.Box(0, 1.16f, -2.17f, 1.20f, 1.86f, .23f, 0x253f40, .11f);
        room.Box(0, 1.18f, -2.30f, 1.05f, 1.56f, .055f, Cream);
        room.Box(0, 1.85f, -2.35f, .35f, .07f, .05f, 0x253f40);
        room.Box(0, 1.49f, -2.36f, .73f, .27f, .05f, 0x398979);
        for (int i = -1; i <= 1; i++) room.Oval(.16f * i, 1.49f, -2.4f, .076f, .081f, .04f, Cream);
        room.Oval(0, .12f, -2.25f, 2.06f, .025f, 1.23f, 0x346d62);
        for (int i = 0; i < 4; i++)
        {
            float x = -.32f + i * .21f;
            room.Box(x, .67f, -2.35f, .15f, .1f, .05f, 0xccb58d);
            var icon = new StudioMesh();
            icon.Box(x, .65f + .07f * i, -2.41f, .15f, .24f + .14f * i, .05f, 0x48a17f);
            icons.Add(Part(icon, "Published"));
        }
        var alert = new StudioMesh { Finish = StudioMesh.Surface.Signal };
        alert.Oval(0, 1.16f, -2.5f, .91f, .91f, .12f, 0xe44c32);
        alert.Box(0, 1.27f, -2.58f, .12f, .39f, .06f, Cream);
        alert.Oval(0, .95f, -2.58f, .13f, .13f, .07f, Cream);
        warning = Part(alert, "Service down");
        Entrance(room);
        Part(room, "Studio");
    }

    private static void Plant(StudioMesh m, float x, float y, float z, float s)
    {
        m.Oval(x, y + .02f, z, s, .05f, .85f * s, 0xb8774c);
        m.Box(x, y + .36f * s, z, .81f * s, .72f * s, .81f * s, 0xe98955, .18f);
        m.Box(x, y + .68f * s, z, .94f * s, .18f * s, .94f * s, 0xffb270, .08f);
        for (int i = -2; i <= 2; i++)
            m.Oval(x + i * .25f * s, y + (1.27f - .12f * Mathf.Abs(i)) * s, z + .17f * (i % 2), .49f * s, 1.23f * s, .42f * s,
                i % 2 == 0 ? 0x4c9972 : 0x82b852, -i * 26);
    }

    private static Transform Group(string name, Transform parent)
    {
        var group = new GameObject(name).transform;
        group.SetParent(parent, false);
        return group;
    }

    // 手前の床を半分ずつ増やす。各区画は机・社員と同じ親の下に置く。
    private void AddAnnex(Transform bay, int side)
    {
        var floor = new StudioMesh();
        float x = -3.6f * side;
        const float z = -7f;
        floor.Box(x + .18f, -.66f, z - .12f, 7.2f, .08f, 5.6f, 0x7caf9b);
        floor.Box(x, -.37f, z, 7.15f, .46f, 5.6f, 0x945534, .13f);
        floor.Box(x, -.20f, z, 7.2f, .18f, 5.6f, 0xc07a43);
        int[] planks = { 0xeab272, 0xf1be86, 0xeab57c, 0xe5ac71, 0xf4c48b };
        for (int row = 0; row < 8; row++)
        {
            float line = -4.55f - row * .70f;
            float split = 2.15f + row % 3 * 1.21f;
            floor.Box(-side * split / 2, -.065f, line, split - .016f, .13f, .685f, planks[row % 5]);
            floor.Box(-side * (7.15f + split) / 2, -.065f, line, 7.15f - split - .016f, .13f, .685f, planks[(row + 2) % 5]);
        }

        // 来客用カウンターと本のワゴン。通路は机の奥と外側に確保する。
        if (side > 0)
        {
            floor.Box(-7.04f, 1.32f, z, .23f, 2.64f, 5.6f, 0xb5edd1);
            floor.Box(-7.04f, 2.7f, z, .32f, .16f, 5.6f, Wood);
            floor.Box(-6.9f, .14f, z, .12f, .28f, 5.6f, Wood);
            floor.Box(-7.04f, 1.39f, -9.72f, .31f, 2.78f, .2f, Wood);
            floor.Box(-6.86f, 1.77f, -6.23f, .17f, 1.28f, 2.78f, Wood);
            floor.Finish = StudioMesh.Surface.Sky;
            floor.Box(-6.75f, 1.77f, -6.23f, .09f, 1.08f, 2.6f, 0xaadeea);
            floor.Finish = StudioMesh.Surface.Clay;
            floor.Box(-6.68f, 1.77f, -6.23f, .14f, 1.08f, .11f, Cream);
            floor.Box(-6.74f, 1.19f, -6.23f, .48f, .12f, 2.84f, Cream);
            floor.Box(-6.27f, .52f, -6.36f, 1.14f, 1.04f, 2.12f, 0x44897d);
            floor.Box(-6.27f, 1.08f, -6.36f, 1.21f, .11f, 2.27f, 0xffcc85);
            for (int i = 0; i < 2; i++)
            {
                floor.Box(-6.1f, 1.32f, -6.2f + i * .52f, .36f, .37f, .36f, Cream, .08f);
                floor.Oval(-6.1f, 1.51f, -6.2f + i * .52f, .28f, .02f, .28f, 0x754936);
            }
            Plant(floor, -6.3f, 1.14f, -7.02f, .52f);
        }
        else
        {
            floor.Box(6.41f, .48f, -6.13f, 1.07f, .92f, 2.2f, 0x995733);
            floor.Box(6.41f, .98f, -6.13f, 1.22f, .14f, 2.35f, 0xf4bd7c);
            for (int i = 0; i < 3; i++)
                floor.Box(6.38f, 1.14f + i * .18f, -5.76f, .75f, .17f, 1.03f,
                    i == 1 ? 0xf5a360 : 0x427a85, .02f, i * 9);
            Plant(floor, 6.46f, 1.05f, -6.81f, .54f);
        }
        Plant(floor, -6.08f * side, 0, -8.85f, .99f);
        float center = -2.8f * side;
        floor.Box(center, .032f, -6.93f, 4.81f, .064f, 4.27f, 0xffe5a2);
        floor.Box(center, .076f, -6.93f, 4.59f, .026f, 4.07f, side > 0 ? 0xcd775a : 0x5a90ae);
        for (int i = 0; i < 13; i++)
            floor.Box(center - 2.1f + .35f * i, .026f, -9.17f, .18f, .034f, .26f, Cream);
        Part(floor, "Annex", bay);
    }

    private void Resize(int count)
    {
        if (count == visible) return;
        while (seats.Count < count) seats.Add(Desk(seats.Count));
        for (int i = 0; i < seats.Count; i++)
        {
            var seat = seats[i];
            seat.Bay.gameObject.SetActive(i < count);
            if (i >= count)
            {
                seat.DeskHit = seat.PetHit = null;
                if (seat.Variant >= 0) seat.Coats[seat.Variant].gameObject.SetActive(false);
                seat.Variant = -1;
            }
        }
        visible = count;
        Home();
    }

    private Seat Desk(int index)
    {
        int side = index % 2 == 0 ? 1 : -1;
        float x = -2.8f * side;
        bool front = index >= 2;
        float z = front ? -5.9f : 0;
        var seat = new Seat { Bay = Group("Bay " + index, transform) };
        if (index == 4) seat.Bay.localPosition = Vector3.back * 5.6f;
        if (front) AddAnnex(seat.Bay, side);
        var table = Group("Workstation", seat.Bay);
        table.localPosition = new Vector3(x, 0, z - .18f);
        table.localScale = Vector3.one * .82f;
        var desk = new StudioMesh();
        desk.Oval(0, .135f, -.99f, 4.16f, .03f, 2.57f, front ? (side > 0 ? 0xae5c49 : 0x426883) : 0x3c786b);
        for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
                desk.Box(1.46f * i, .61f, -1.04f + .54f * j, .21f, 1, .25f, 0x955537);
        desk.Box(0, 1.01f, -1.07f, 3.57f, .29f, 1.70f, 0xb16a3d, .13f);
        desk.Box(0, 1.16f, -1.09f, 3.7f, .21f, 1.74f, 0xffc183, .1f);
        desk.Box(0, 1.276f, -.96f, 1.77f, .035f, .9f, 0xc18d60);
        desk.Box(0, 1.33f, -.96f, 1.63f, .09f, .71f, 0x365352);
        for (int i = -4; i <= 4; i++)
            for (int j = 0; j < 3; j++)
                desk.Box(.17f * i, 1.41f, -1.19f + j * .194f, .155f, .088f, .155f, j == 0 ? 0x8eb9aa : Cream, .025f);
        seat.Home = new Vector3(x, .10f, z + .12f);
        float monitor = -1.37f * side;
        desk.Box(monitor, 1.35f, -1.51f, .77f, .13f, .69f, 0x354e51);
        desk.Box(monitor, 1.67f, -1.51f, .16f, .62f, .17f, 0x37595e);
        var screen = new StudioMesh();
        screen.Box(0, 0, 0, 1.41f, 1.06f, .16f, 0x345254, .075f);
        screen.Box(0, 0, -.096f, 1.28f, .9f, .04f, 0x243643);
        for (int i = 0; i < 5; i++)
        {
            float width = .5f + .21f * (i % 3);
            screen.Box(-.48f + width / 2, .29f - .138f * i, -.13f, width, .055f, .02f, i % 2 == 0 ? 0x8fe2b1 : 0xffc779);
        }
        // 背面には小さな肉球マーク。画面とコードはローカル -Z 側にのみ描く。
        screen.Oval(0, -.055f, .085f, .24f, .16f, .025f, 0x94bbb0);
        for (int i = -1; i <= 1; i++)
            screen.Oval(.11f * i, .12f - .045f * Mathf.Abs(i), .085f, .082f, .09f, .025f, 0x94bbb0);
        seat.Monitor = Part(screen, "Console", table);
        seat.Monitor.localPosition = new Vector3(monitor, 2.04f, -1.51f);
        Vector3 toSeat = seat.Home - (table.localPosition + seat.Monitor.localPosition * table.localScale.x);
        seat.Monitor.localRotation = Quaternion.LookRotation(-Vector3.ProjectOnPlane(toSeat, Vector3.up));
        var alert = new StudioMesh { Finish = StudioMesh.Surface.Signal };
        alert.Box(0, 0, -.17f, 1.28f, .9f, .05f, 0xda493b);
        alert.Box(0, .13f, -.22f, .12f, .38f, .05f, Cream);
        alert.Oval(0, -.22f, -.22f, .13f, .13f, .08f, Cream);
        // 復旧中は画面が見えない角度でも上端の赤いランプで判別できる。
        alert.Box(0, .56f, 0, .52f, .10f, .17f, 0xff4837);
        alert.Oval(0, .66f, 0, .17f, .20f, .17f, 0xffad49);
        seat.Alert = Part(alert, "Recovery", seat.Monitor);
        // カップの奥に机ごとの読書灯を置く。選択ランプと警告灯は終日同じ色。
        float stand = 1.48f * side;
        desk.Oval(stand, 1.32f, -1.73f, .39f, .11f, .38f, 0x24615b);
        desk.Box(stand, 1.71f, -1.73f, .074f, .79f, .074f, 0xbd8142);
        desk.Oval(stand, 2.15f, -1.73f, .56f, .35f, .49f, 0x28746c);
        desk.Finish = StudioMesh.Surface.Light;
        desk.Oval(stand, 2.06f, -1.73f, .61f, .22f, .53f, 0xf3d59e);
        desk.Finish = StudioMesh.Surface.Clay;
        float mug = 1.25f * side;
        desk.Oval(mug, 1.28f, -1.12f, .67f, .03f, .58f, 0xd9945c);
        desk.Box(mug, 1.49f, -1.12f, .43f, .44f, .43f, Cream, .115f);
        desk.Oval(mug, 1.71f, -1.12f, .31f, .02f, .31f, 0x69392a);
        desk.Oval(mug + .22f * side, 1.52f, -1.12f, .22f, .23f, .13f, Cream);
        desk.Box(0, 1.07f, -1.97f, .83f, .24f, .09f, 0x935533);
        var lamp = new StudioMesh { Finish = StudioMesh.Surface.Signal };
        lamp.Box(0, 1.08f, -2.035f, .68f, .13f, .05f, 0xa4ffbc);
        seat.Lamp = Part(lamp, "Selected", table);
        Part(desk, "Desk", table);

        seat.Corner = new Vector3(x, .10f, front ? -4.66f : 1.86f);
        float stopX = front ? -side * 4.95f : (side > 0 ? -4.88f : 5.25f);
        seat.Turn = new Vector3(stopX, .10f, seat.Corner.z);
        seat.End = seat.Turn + Vector3.back * (side > 0 && !front ? 1.27f : .73f);
        seat.First = Vector3.Distance(seat.Home, seat.Corner);
        seat.Second = Vector3.Distance(seat.Corner, seat.Turn);
        seat.Last = Vector3.Distance(seat.Turn, seat.End);
        seat.Root = Group("Hamster", seat.Bay);
        seat.Body = Group("Stride", seat.Root);
        seat.Body.localScale = Vector3.one * .56f;
        var shadow = new StudioMesh();
        shadow.Oval(.06f, .018f, -.025f, 1.30f, .024f, .97f, 0x956e4d);
        Part(shadow, "Shadow", seat.Root);
        var marker = new StudioMesh();
        marker.Oval(0, 0, 0, .42f, .56f, .42f, 0xffb329);
        marker.Oval(-.05f, .06f, -.10f, .20f, .24f, .20f, 0xffec79);
        seat.Marker = Part(marker, "Selected hamster", seat.Root);
        for (int i = 0; i < 2; i++)
        {
            var foot = new StudioMesh();
            foot.Oval(0, 0, 0, .58f, .36f, .65f, Cream);
            seat.Feet[i] = Part(foot, "Foot", seat.Body);
        }
        var torso = new StudioMesh();
        torso.Oval(0, 1.12f, .02f, 1.83f, 1.82f, 1.57f, front ? (side > 0 ? 0x78477e : 0x3267a3) : (side > 0 ? 0x28877e : 0xe19c3b));
        torso.Oval(0, 1.53f, 0, 2.03f, .65f, 1.7f, front ? (side > 0 ? 0xb97ac4 : 0x5494ce) : (side > 0 ? 0x37a499 : 0xffbf45));
        torso.Oval(0, .79f, .82f, .55f, .55f, .51f, Cream);
        Part(torso, "Hood", seat.Body);
        var item = new StudioMesh();
        if (side > 0)
        {
            item.Box(0, 0, 0, .66f, .56f, .56f, 0xffe4b0, .11f);
            item.Oval(0, .29f, 0, .45f, .04f, .40f, 0x64382b);
            item.Oval(.34f, 0, 0, .26f, .31f, .13f, Cream);
        }
        else
        {
            for (int i = -1; i <= 1; i += 2)
            {
                item.Box(i * .34f, 0, 0, .7f, .68f, .13f, 0x307d86, .02f, i * -20);
                item.Box(i * .34f, .05f, .07f, .64f, .64f, .1f, Cream, .02f, i * -20);
            }
        }
        seat.BreakItem = Part(item, "Coffee or book", seat.Body);
        seat.BreakItem.localPosition = new Vector3(0, 1.04f, -1.06f);
        seat.BreakItem.gameObject.SetActive(false);
        var face = new StudioMesh();
        for (int i = -1; i <= 1; i += 2)
        {
            face.Oval(i * .79f, .79f, .012f, .45f, .47f, .28f, 0xf49b84);
            face.Oval(i * .48f, -.25f, -.71f, .98f, .85f, .53f, Cream);
            face.Oval(i * .76f, -.20f, -.94f, .31f, .145f, .063f, 0xff9784);
            face.Oval(i * .135f, -.24f, -.977f, .34f, .32f, .14f, Ink);
            face.Oval(i * .135f, -.19f, -.993f, .33f, .32f, .145f, Cream);
        }
        face.Oval(0, -.48f, -.75f, 1.33f, .64f, .42f, Cream);
        face.Oval(0, -.106f, -1.065f, .22f, .15f, .127f, 0x814234);
        for (int i = -1; i <= 1; i += 2)
        {
            face.Oval(i * .73f, -.08f, -.944f, .08f, .05f, .034f, 0xba694e);
            face.Oval(i * .63f, -.13f, -.962f, .05f, .04f, .026f, 0xba694e);
        }
        seat.Head = Part(face, "Face", seat.Body);
        foreach (int color in new[] { 0xf4ad56, 0xa8b0be, 0xc67845, 0xffd990, 0x888e99 })
        {
            var coat = new StudioMesh();
            coat.Oval(0, 0, 0, 2.32f, 2.04f, 1.79f, color);
            coat.Oval(-.09f, .978f, -.19f, .23f, .39f, .32f, color, 40);
            coat.Oval(.13f, .952f, -.21f, .24f, .40f, .30f, color, -48);
            for (int i = -1; i <= 1; i += 2)
            {
                coat.Oval(i * .8f, .78f, .12f, .68f, .72f, .45f, color);
                coat.Oval(i * .52f, -.35f, -.24f, 1.39f, 1.16f, 1.11f, color);
            }
            var fur = Part(coat, "Coat", seat.Head);
            fur.gameObject.SetActive(false);
            seat.Coats.Add(fur);
        }
        var eyes = new StudioMesh();
        for (int i = -1; i <= 1; i += 2)
        {
            eyes.Oval(i * .49f, 0, -.923f, .23f, .305f, .18f, 0x392224);
            eyes.Oval(i * .49f - .04f, .063f, -1.01f, .068f, .079f, .037f, 0xffffff);
        }
        seat.Eyes = Part(eyes, "Eyes", seat.Head);
        seat.Eyes.localPosition = Vector3.up * .10f;
        var paws = new StudioMesh();
        for (int i = -1; i <= 1; i += 2) paws.Oval(i * .49f, 0, 0, .39f, .31f, .57f, Cream);
        seat.Paws = Part(paws, "Paws", seat.Body);
        var rest = new StudioMesh();
        for (int i = 0; i < 3; i++) rest.Oval(.87f * side + .13f * side * i, 2.98f + i * .25f, -.05f, .11f + i * .044f, .11f + i * .044f, .12f, 0xe2ffff);
        seat.Rest = Part(rest, "Sleeping", seat.Body);
        LunchProps(seat);
        seat.StartWait = 2.2f + index * 1.65f;
        seat.Route = Route(seat, index);
        for (int k = 1; k < seat.Route.Length; k++)
            seat.PathLength += Vector3.Distance(seat.Route[k - 1], seat.Route[k]);
        seat.Lead = index == 0 ? 1.6f : index == 1 ? 0 : index * 1.6f;
        return seat;
    }

    public void Bind(GameSimulation game, int selected, StudioActivity[] activities)
    {
        warning.gameObject.SetActive(game.Incidents.Active);
        for (int i = 0; i < icons.Count; i++) icons[i].gameObject.SetActive(i < game.Releases.Count);
        Resize(game.Employees.Count);
        int day = game.CurrentWeek * 5 + game.Clock.Day;
        bool reset = boundGame != game;
        bool morning = (reset || day != _day) && game.Clock.Hour == 9;
        bool overnight = !reset && morning && day == _day + 1 && _hour >= 17;
        bool hourChanged = day != _day || game.Clock.Hour != _hour;
        _day = day;
        _hour = game.Clock.Hour;
        if (reset)
        {
            boundGame = game;
            Home();
        }
        Viewpoint.FollowSelection(seats[selected].Root);
        for (int i = 0; i < visible; i++)
        {
            var seat = seats[i];
            var employee = game.Employees[i];
            int candidate = game.Candidates.ToList().FindIndex(c => c.EmployeeId == employee.Id);
            int variant = candidate < 0 ? i : candidate + 2;
            bool joining = seat.Variant != variant;
            if (joining)
            {
                if (seat.Variant >= 0) seat.Coats[seat.Variant].gameObject.SetActive(false);
                seat.Coats[variant].gameObject.SetActive(true);
                seat.Variant = variant;
            }
            seat.Working = activities[i].Working;
            BindDay(seat, activities[i], reset || joining, morning, overnight, hourChanged);
            seat.Tired = activities[i].Tired && !seat.Lunch && !seat.Absent;
            seat.Rest.gameObject.SetActive(seat.Tired || (seat.Lunch && !seat.Snack));
            seat.Marker.gameObject.SetActive(i == selected);
            seat.Lamp.gameObject.SetActive(i == selected);
            seat.Alert.gameObject.SetActive(activities[i].Repairing);
        }
        Pose(0);
    }

    private void LateUpdate()
    {
        Pose(Mathf.Min(Time.deltaTime, .1f));
        if (view == null || view.panel == null) return;
        float scale = Viewpoint.Apply(view.contentRect.size);
        if (scale <= 0) return;
        Place(scale, phoneHit, new Vector3(0, 1.1f, -2.35f), 1.8f);
        for (int i = 0; i < visible; i++)
        {
            var seat = seats[i];
            Place(scale, seat.DeskHit, seat.Bay.localPosition + seat.Home + new Vector3(0, 1.02f, -1.65f), 2.16f);
            if (seat.Root.gameObject.activeSelf)
                Place(scale, seat.PetHit, seat.Bay.localPosition + seat.Root.localPosition + Vector3.up * 1.14f, 1.65f);
            else seat.PetHit.style.display = DisplayStyle.None;
        }
    }

    private void Place(float scale, VisualElement hit, Vector3 local, float diameter)
    {
        Vector2 size = view.contentRect.size;
        Vector3 uv = lens.WorldToViewportPoint(transform.TransformPoint(local));
        float pixels = Mathf.Max(46, diameter * Image.height * scale / (lens.orthographicSize * 2));
        float x = size.x / 2 + (uv.x - .5f) * Image.width * scale;
        float y = size.y / 2 + (.5f - uv.y) * Image.height * scale;
        bool shown = x >= 0 && y >= 0 && x < size.x && y < size.y;
        hit.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        if (!shown) return;
        hit.style.width = pixels;
        hit.style.height = pixels;
        hit.style.left = Mathf.Round(x - pixels / 2);
        hit.style.top = Mathf.Round(y - pixels / 2);
    }

    private VisualElement view, phoneHit;

    public void Track(VisualElement image, VisualElement phone)
    {
        view = image;
        phoneHit = phone;
    }

    public void TrackSeat(int i, VisualElement desk, VisualElement pet)
    {
        seats[i].DeskHit = desk;
        seats[i].PetHit = pet;
        if (!seats[i].Root.gameObject.activeSelf) pet.style.display = DisplayStyle.None;
    }

    // 各席の奥の通路を通って休憩し、同じ経路で戻る。ゲーム内の週や乱数からは独立。
    private static void Walk(Seat s, float dt)
    {
        if (s.Working || s.Tired)
        {
            s.Returning = true;
            s.Wait = 0;
        }
        s.Walking = false;
        if (s.Wait > 0) { s.Wait -= dt; return; }
        if (s.Returning && s.Distance <= 0)
        {
            if (!s.Working && !s.Tired) s.Returning = false;
            return;
        }
        float path = s.First + s.Second + s.Last;
        float previous = s.Distance;
        s.Distance = Mathf.Clamp(previous + (s.Returning ? -1 : 1) * dt * (s.Working ? 3.7f : 1.72f), 0, path);
        Vector3 target = s.Distance < s.First ? Vector3.Lerp(s.Home, s.Corner, s.Distance / s.First) :
            s.Distance < s.First + s.Second ? Vector3.Lerp(s.Corner, s.Turn, (s.Distance - s.First) / s.Second) :
            Vector3.Lerp(s.Turn, s.End, (s.Distance - s.First - s.Second) / s.Last);
        Vector3 travel = target - s.Root.localPosition;
        s.Walking = travel.sqrMagnitude > .000001f;
        if (s.Walking) s.Facing = Mathf.Atan2(-travel.x, -travel.z) * Mathf.Rad2Deg;
        s.Root.localPosition = target;
        s.Stride += Mathf.Abs(previous - s.Distance) * 7;
        if (s.Distance >= path)
        {
            s.Returning = true;
            s.Wait = 2.6f;
        }
        else if (s.Distance <= 0 && !s.Working && !s.Tired)
        {
            s.Wait = 2.2f;
            s.Returning = false;
        }
    }

    private void Pose(float dt)
    {
        for (int i = 0; i < visible; i++) Move(seats[i], dt);

        // 全員の移動後に判定し、離席した相手を片方だけが見続けないようにする。
        for (int i = 0; i < visible; i++)
        {
            var s = seats[i];
            if (!s.Root.gameObject.activeSelf) continue;
            int neighbor = i % 2 == 0 ? i + 1 : i - 1;
            bool chat = s.CanChat && neighbor < visible && seats[neighbor].CanChat;
            float t = Still ? 0 : Time.time + i * 1.57f;
            float step = s.Walking ? Mathf.Sin(s.Stride) : 0;
            bool typing = s.Working && !s.Walking && !s.Tired && s.Distance <= 0;
            bool onBreak = !s.Working && !s.Tired && s.Returning && s.Wait > 0;
            if (s.BreakItem.gameObject.activeSelf != onBreak) s.BreakItem.gameObject.SetActive(onBreak);
            // 顔の正面はローカル -Z。雑談中は相手へ体ごと向き、作業中は手をキーボードに置く。
            var rotation = chat ? Quaternion.LookRotation(-s.Root.InverseTransformPoint(seats[neighbor].Root.position))
                : Quaternion.Euler(0, s.Walking || onBreak ? s.Facing : s.Snack ? (i % 2 == 0 ? -38 : 38) : 0, 0);
            bool snap = Still || s.Snap;
            s.Snap = false;
            s.Body.localRotation = snap ? rotation : Quaternion.RotateTowards(s.Body.localRotation, rotation, 420 * dt);
            s.Body.localPosition = Vector3.up * (.075f * Mathf.Abs(step));
            s.Feet[0].localPosition = new Vector3(-.46f, .17f + .22f * Mathf.Max(0, step), -.23f - step * .26f);
            s.Feet[1].localPosition = new Vector3(.46f, .17f + .22f * Mathf.Max(0, -step), -.23f + step * .26f);
            bool asleep = (s.Tired || (s.Lunch && !s.Snack)) && !s.Walking;
            s.Head.localPosition = new Vector3(0, (asleep ? 1.98f : 2.35f) + .04f * Mathf.Sin(3 * t), asleep ? -.56f : -.05f);
            Quaternion gaze;
            if (asleep) gaze = s.Lunch ? Quaternion.Euler(-29, 14, 16) : Quaternion.Euler(-16, 0, 12);
            else if (s.Snack && !s.Walking) gaze = Quaternion.Euler(-12 + 2 * Mathf.Sin(t * 13), 0, 0);
            else if (onBreak) gaze = Quaternion.Euler(-32, 0, 0);
            else if (s.Walking || chat) gaze = Quaternion.identity;
            else
            {
                // 着席時の体の正面を基準にして、振り向く途中に首を逆方向にひねらない。
                var eyes = Vector3.Scale(s.Head.localPosition + s.Eyes.localPosition, s.Body.localScale);
                gaze = Quaternion.LookRotation(eyes - s.Root.InverseTransformPoint(s.Monitor.position));
            }
            if (!asleep) gaze *= Quaternion.Euler(0, 0, 4 * step + 2 * Mathf.Sin(t * 2));
            s.Head.localRotation = snap ? gaze : Quaternion.RotateTowards(s.Head.localRotation, gaze, 320 * dt);
            s.Eyes.localScale = new Vector3(1, asleep || (!Still && t % 3.9f < .11f) ? .15f : 1, asleep ? .36f : 1);
            s.Paws.localPosition = new Vector3(0, typing || asleep ? 2.05f : 1.02f, typing || asleep ? -1.69f : onBreak ? -1.12f : -.82f);
            s.Paws.localRotation = Quaternion.Euler(0, 0, typing ? Mathf.Sin(t * 16) * 10 : step * 12);
            LunchPose(s, t);
            s.Marker.localPosition = Vector3.up * ((s.Lunch ? 2.56f : 2.37f) + .06f * Mathf.Sin(t * 3));
        }
    }

    private void OnDestroy()
    {
        if (lens != null) lens.targetTexture = null;
        if (Image != null) { Image.Release(); Destroy(Image); }
        foreach (var mesh in meshes) Destroy(mesh);
        if (clay != null) Destroy(clay);
    }
}
