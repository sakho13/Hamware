using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>計画画面の撮影専用セット。状態の読み取りと演出のみを扱う。</summary>
internal sealed class StudioOffice : MonoBehaviour
{
    private const int Ink = 0x432f30, Cream = 0xffefcf, Wood = 0xd18a50;
    private readonly List<Mesh> meshes = new();
    private readonly Seat[] seats = new Seat[2];
    private Material clay;
    private Camera lens;
    private Transform warning;
    private readonly List<Transform> icons = new();
    public RenderTexture Image { get; private set; }
    public bool Still { get; set; }

    private sealed class Seat
    {
        public Transform Head, Eyes, Paws, Lamp, Alert, Rest, Scarf, Monitor;
        public bool Working, Tired;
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
        Image = new RenderTexture(1280, 800, 24) { name = "Hamware Office", antiAliasing = 2 };
        Image.Create();
        lens = new GameObject("Studio Lens").AddComponent<Camera>();
        lens.transform.SetParent(transform, false);
        lens.transform.localRotation = Quaternion.Euler(23, 0, 0);
        lens.transform.localPosition = new Vector3(0, 1.54f, 0) - lens.transform.forward * 16;
        lens.targetTexture = Image;
        lens.orthographic = true;
        lens.orthographicSize = 3.25f;
        lens.cullingMask = 1 << 30;
        lens.clearFlags = CameraClearFlags.SolidColor;
        lens.backgroundColor = new Color32(255, 223, 177, 255);
        lens.nearClipPlane = .1f;
        lens.farClipPlane = 50;
        Room();
        for (int i = 0; i < 2; i++) seats[i] = Desk(i == 0 ? -2.14f : 2.14f, i == 0 ? 1 : -1);
    }

    private void Room()
    {
        var room = new StudioMesh();
        room.Box(0, 2, 3.6f, 14, 7, .2f, 0xffdbaa);
        room.Box(0, .17f, 3.42f, 14, .34f, .18f, Wood);
        for (int i = 0; i < 13; i++)
        {
            int tint = i % 3 == 0 ? 0xe9ac70 : i % 3 == 1 ? 0xf2bc7c : 0xf5c88b;
            room.Box(0, -.09f, 3.23f - i * .72f, 14, .18f, .718f, tint, .018f);
            room.Box((i % 4 - 2) * 2, .001f, 3.23f - i * .72f, .018f, .003f, .7f, 0xc88152);
        }
        room.Oval(0, .018f, -.75f, 9.8f, .04f, 5.75f, 0x9a7659);
        room.Oval(0, .044f, -.75f, 9.7f, .04f, 5.63f, 0xffedae);
        room.Oval(0, .067f, -.75f, 9.42f, .04f, 5.34f, 0x83b9a0);
        room.Oval(0, .09f, -.75f, 9.12f, .04f, 5.07f, 0x519684);
        // 朝の窓、遠景、木枠とカーテン
        room.Box(-3, 2.65f, 3.34f, 3.9f, 3.14f, .24f, Wood);
        room.Box(-3, 2.72f, 3.19f, 3.58f, 2.92f, .1f, 0xbce9f1);
        room.Oval(-3.9f, 2.9f, 3.1f, .78f, .78f, .04f, 0xfff7bf);
        for (int i = 0; i < 5; i++)
            room.Oval(-4.45f + .71f * i, 1.76f, 3.05f - i * .02f, 1.1f, 1.06f + (i % 3) * .4f, .10f,
                i % 2 == 0 ? 0x9fd3a2 : 0x6eb58c);
        room.Box(-3, 2.6f, 2.9f, .12f, 2.9f, .19f, Cream);
        room.Box(-3, 2.75f, 2.88f, 3.66f, .12f, .18f, Cream);
        room.Box(-3, 1.23f, 2.97f, 4.15f, .22f, .76f, 0xffce8c);
        for (int i = 0; i < 3; i++) room.Box(-5 + i * .22f, 2.66f, 2.61f, .38f, 3.25f, .3f, 0xec9660 + i * 0x060503, .15f);
        // コルクボード
        room.Box(.42f, 2.65f, 3.29f, 2.3f, 1.73f, .22f, 0xa46740);
        room.Box(.42f, 2.65f, 3.13f, 2.11f, 1.52f, .13f, 0xd89554);
        for (int i = 0; i < 3; i++)
        {
            float x = -.20f + i * .61f, y = 2.52f + (i % 2) * .31f;
            room.Box(x, y, 3, .53f, .61f, .05f, new[] { 0xffe98e, 0xffae99, 0xb4e7cb }[i], .02f, 0, i == 1 ? -9 : 7);
            room.Oval(x, y + .22f, 2.94f, .10f, .10f, .08f, Ink);
            for (int j = 0; j < 2; j++) room.Box(x, y - .1f * j, 2.95f, .31f, .026f, .02f, 0xab754a);
        }
        room.Box(3.72f, 1.20f, 2.91f, 3.52f, 2.36f, .86f, 0xb2754c);
        for (int j = 0; j < 2; j++)
        {
            room.Box(3.72f, .67f + j * 1.07f, 2.43f, 3.27f, .90f, .10f, 0x744831);
            for (int i = 0; i < 8; i++)
            {
                float h = .48f + ((i + 3 * j) % 4) * .11f;
                int color = new[] { 0x458c83, 0xfdb84e, 0xe97554, 0xffe9b9, 0x6ea6b7 }[(i + 2 * j) % 5];
                room.Box(2.32f + i * .30f, .24f + j * 1.07f + h / 2, 2.22f, .27f, h, .51f, color);
                room.Box(2.32f + i * .30f, .4f + j * 1.07f, 1.957f, .19f, .05f, .018f, Cream);
            }
        }
        room.Box(3.72f, 2.42f, 2.72f, 3.7f, .2f, 1.35f, 0xf3bb78);
        Plant(room, 3.95f, 2.53f, 2.55f, .64f);
        Plant(room, -4.62f, 0, 1.35f, 1.08f);
        Plant(room, 4.82f, 0, -2.45f, .92f);
        Plant(room, -4.94f, 0, -3, .72f);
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
        var alert = new StudioMesh();
        alert.Oval(0, 1.16f, -2.5f, .91f, .91f, .12f, 0xe44c32);
        alert.Box(0, 1.27f, -2.58f, .12f, .39f, .06f, Cream);
        alert.Oval(0, .95f, -2.58f, .13f, .13f, .07f, Cream);
        warning = Part(alert, "Service down");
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

    private Seat Desk(float x, int side)
    {
        var seat = new Seat();
        var desk = new StudioMesh();
        desk.Oval(x, .112f, -.4f, 4.10f, .03f, 3.72f, 0x377066);
        desk.Box(x, 1.1f, .99f, 1.84f, 1.79f, .52f, 0x336565, .23f);
        desk.Box(x, .53f, .49f, 1.85f, .36f, 1.54f, 0x447970, .17f);
        for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
                desk.Box(x + 1.46f * i, .61f, -1.04f + .54f * j, .21f, 1, .25f, 0x955537);
        desk.Box(x, 1.01f, -1.07f, 3.57f, .29f, 1.70f, 0xb16a3d, .13f);
        desk.Box(x, 1.16f, -1.09f, 3.7f, .21f, 1.74f, 0xffc183, .1f);
        desk.Box(x, 1.276f, -.96f, 1.77f, .035f, .9f, 0xc18d60);
        desk.Box(x, 1.33f, -.96f, 1.63f, .09f, .71f, 0x365352);
        for (int i = -4; i <= 4; i++)
            for (int j = 0; j < 3; j++)
                desk.Box(x + .17f * i, 1.41f, -1.19f + j * .194f, .155f, .088f, .155f, j == 0 ? 0x8eb9aa : Cream, .025f);
        float monitor = x - 1.58f * side;
        desk.Box(monitor, 1.35f, -1.23f, .77f, .13f, .69f, 0x354e51);
        desk.Box(monitor, 1.67f, -1.23f, .16f, .62f, .17f, 0x37595e);
        var screen = new StudioMesh();
        screen.Box(0, 0, 0, 1.41f, 1.06f, .16f, 0x345254, .075f);
        screen.Box(0, 0, -.096f, 1.28f, .9f, .04f, 0x243643);
        for (int i = 0; i < 5; i++)
        {
            float width = .5f + .21f * (i % 3);
            screen.Box(-.48f + width / 2, .29f - .138f * i, -.13f, width, .055f, .02f, i % 2 == 0 ? 0x8fe2b1 : 0xffc779);
        }
        seat.Monitor = Part(screen, "Console");
        seat.Monitor.localPosition = new Vector3(monitor, 2.04f, -1.26f);
        seat.Monitor.localRotation = Quaternion.Euler(0, -side * 32, 0);
        var alert = new StudioMesh();
        alert.Box(0, 0, -.17f, 1.28f, .9f, .05f, 0xda493b);
        alert.Box(0, .13f, -.22f, .12f, .38f, .05f, Cream);
        alert.Oval(0, -.22f, -.22f, .13f, .13f, .08f, Cream);
        seat.Alert = Part(alert, "Recovery", seat.Monitor);
        float mug = x + 1.25f * side;
        desk.Oval(mug, 1.28f, -1.12f, .67f, .03f, .58f, 0xd9945c);
        desk.Box(mug, 1.49f, -1.12f, .43f, .44f, .43f, Cream, .115f);
        desk.Oval(mug, 1.71f, -1.12f, .31f, .02f, .31f, 0x69392a);
        desk.Oval(mug + .22f * side, 1.52f, -1.12f, .22f, .23f, .13f, Cream);
        desk.Box(x, 1.07f, -1.97f, .83f, .24f, .09f, 0x935533);
        var lamp = new StudioMesh();
        lamp.Box(x, 1.08f, -2.035f, .68f, .13f, .05f, 0xa4ffbc);
        seat.Lamp = Part(lamp, "Selected");
        Part(desk, "Desk");

        var torso = new StudioMesh();
        torso.Oval(x, 1.33f, .33f, 1.83f, 1.82f, 1.57f, side > 0 ? 0x28877e : 0xe19c3b);
        torso.Oval(x, 1.74f, .25f, 2.03f, .65f, 1.7f, side > 0 ? 0x37a499 : 0xffbf45);
        seat.Scarf = Part(torso, "Hood");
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
        seat.Head = Part(face, "Face");
        seat.Head.localPosition = new Vector3(x, 2.46f, .2f);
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
        seat.Paws = Part(paws, "Paws");
        seat.Paws.localPosition = new Vector3(x, 1.58f, -.80f);
        var rest = new StudioMesh();
        for (int i = 0; i < 3; i++) rest.Oval(x + .87f * side + .13f * side * i, 2.98f + i * .25f, -.05f, .11f + i * .044f, .11f + i * .044f, .12f, 0xe2ffff);
        seat.Rest = Part(rest, "Sleeping");
        return seat;
    }

    internal static int FirstSeat(GameSimulation game, int selected) =>
        Mathf.Min(selected / 2 * 2, game.Employees.Count - 2);

    public void Bind(GameSimulation game, int selected)
    {
        warning.gameObject.SetActive(game.Incidents.Active);
        for (int i = 0; i < icons.Count; i++) icons[i].gameObject.SetActive(i < game.Releases.Count);
        int start = FirstSeat(game, selected);
        for (int i = 0; i < 2; i++)
        {
            var seat = seats[i];
            var employee = game.Employees[start + i];
            int candidate = game.Candidates.ToList().FindIndex(c => c.EmployeeId == employee.Id);
            int variant = candidate < 0 ? start + i : candidate + 2;
            if (seat.Variant != variant)
            {
                if (seat.Variant >= 0) seat.Coats[seat.Variant].gameObject.SetActive(false);
                seat.Coats[variant].gameObject.SetActive(true);
                seat.Variant = variant;
            }
            seat.Working = employee.AvailableHours < employee.WeeklyAvailableHours;
            seat.Tired = employee.Fatigue >= PrototypePresentation.SleepyFaceThreshold;
            seat.Rest.gameObject.SetActive(seat.Tired);
            seat.Lamp.gameObject.SetActive(start + i == selected);
            seat.Alert.gameObject.SetActive(game.Incidents.Active && game.GetAllocations()
                .Any(a => a.EmployeeId == employee.Id && a.TaskId == game.Incidents.TaskId));
        }
        Pose();
    }

    private void Update() => Pose();

    private void Pose()
    {
        for (int i = 0; i < seats.Length; i++)
        {
            var s = seats[i];
            if (s == null) continue;
            float t = Still ? 0 : Time.unscaledTime + i * 1.57f;
            float typing = s.Working && !s.Tired ? Mathf.Sin(t * 16) : 0;
            var p = s.Head.localPosition;
            p.y = (s.Tired ? 2.16f : 2.50f) + .04f * Mathf.Sin(3 * t);
            s.Head.localPosition = p;
            s.Head.localRotation = Quaternion.Euler(s.Tired ? -6 : s.Working ? 6 : 13, (i == 0 ? 1 : -1) * (s.Working ? 18 : 5), s.Tired ? 10 : 2 * Mathf.Sin(t * 2));
            s.Eyes.localScale = new Vector3(1, s.Tired || (!Still && t % 3.9f < .11f) ? .17f : 1, 1);
            s.Paws.localRotation = Quaternion.Euler(0, 0, typing * 10);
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
