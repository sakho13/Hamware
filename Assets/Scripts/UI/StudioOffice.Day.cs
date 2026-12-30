using UnityEngine;

internal sealed partial class StudioOffice
{
    // 右の出入口。増築後も共通の入口と、端末の手前を通る通路を使う。
    private static readonly Vector3 Door = new Vector3(6.96f, .1f, 1.57f);

    private static void Entrance(StudioMesh room)
    {
        room.Box(6.13f, .035f, Door.z, 1.87f, .06f, 1.65f, 0x266d66);
        room.Box(6.13f, .071f, Door.z, 1.68f, .032f, 1.48f, 0x78b4a2);
        for (int i = -1; i <= 1; i += 2)
        {
            room.Box(7, .53f, Door.z + i * .88f, .22f, 1.06f, .22f, Wood);
            room.Oval(7, 1.09f, Door.z + i * .88f, .29f, .23f, .29f, 0xffcf6b);
            room.Oval(6.21f, .10f, Door.z + i * .18f, .13f, .03f, .13f, Cream);
        }
        room.Oval(6, .10f, Door.z, .36f, .03f, .41f, Cream);
        room.Oval(6.32f, .10f, Door.z, .13f, .03f, .13f, Cream);
    }

    private static Vector3[] Route(Seat s, int index)
    {
        Vector3 Local(float x, float z) => new Vector3(x, .1f, z) - s.Bay.localPosition;
        if (index < 2) return new[] { s.Home, s.Corner, Door };
        return new[] { s.Home, s.Corner, Local(-.71f, s.Corner.z + s.Bay.localPosition.z),
            Local(-.71f, -3.63f), Local(4.96f, -3.63f), Local(4.96f, Door.z), Door - s.Bay.localPosition };
    }

    private static Vector3 AlongRoute(Seat s)
    {
        float left = s.Travel;
        for (int k = 1; k < s.Route.Length; k++)
        {
            var a = s.Route[k - 1];
            var b = s.Route[k];
            float span = Vector3.Distance(a, b);
            if (left <= span) return Vector3.Lerp(a, b, left / span);
            left -= span;
        }
        return s.Route[s.Route.Length - 1];
    }

    private static void Settle(Seat s)
    {
        s.Root.gameObject.SetActive(!s.Absent);
        if (s.Absent && s.PetHit != null) s.PetHit.style.display = UnityEngine.UIElements.DisplayStyle.None;
        s.Root.localPosition = s.Home;
        s.Travel = s.Absent ? s.PathLength : 0;
        s.Leaving = s.Returning = s.Walking = false;
        s.Distance = s.Stride = 0;
        s.Wait = s.StartWait;
        s.Snap = true;
    }

    private void BindDay(Seat s, StudioActivity activity, bool reset, bool morning, bool overnight, bool hourChanged)
    {
        bool changed = s.Absent != activity.Absent;
        bool mealChanged = s.Lunch != activity.Lunch || s.Snack != activity.Snack;
        s.Absent = activity.Absent;
        s.Lunch = activity.Lunch;
        s.Snack = activity.Snack;
        // 途中ロードやスキップ時に、過ぎた行き帰りを再生しない。
        if (Motion != StudioMotion.Full || ClockSpeed == 10 || reset || morning || (mealChanged && !changed) ||
            (hourChanged && !changed && (s.Travel > 0 || !s.Root.gameObject.activeSelf)))
        {
            Settle(s);
            if (Motion == StudioMotion.Full && ClockSpeed != 10 && morning && !s.Absent)
            {
                s.Leaving = overnight && !changed;
                s.Travel = s.Leaving ? 0 : s.PathLength - s.Lead;
                s.Root.localPosition = AlongRoute(s);
            }
        }
        else if (changed)
        {
            s.Leaving = false;
            if (!s.Absent)
            {
                s.Root.gameObject.SetActive(true);
                s.Root.localPosition = AlongRoute(s);
            }
            // 散歩の途中なら、机まで戻らず奥の通路から入口に合流する。
            if (s.Distance > 0 && s.Distance <= s.First)
            {
                s.Travel = s.Distance;
                s.Distance = 0;
            }
            s.Returning = false;
            s.Wait = s.StartWait;
            s.Walking = true;
        }
    }

    private void Move(Seat s, float dt)
    {
        // 10倍では1時間が約0.33秒。移動を持ち越さず、その枠の在席を優先する。
        if (Motion != StudioMotion.Full || ClockSpeed == 10)
        {
            if (s.Walking || s.Distance > 0 || s.Root.gameObject.activeSelf == s.Absent) Settle(s);
            return;
        }
        if (s.Lunch && s.Travel <= 0) return;
        if (!s.Absent && !s.Leaving && s.Travel == 0)
        {
            if (dt > 0) Walk(s, dt);
            return;
        }
        if (!s.Root.gameObject.activeSelf) return;
        // 着席と離席の境界で逆方向に予定を変更したときも同じ道を引き返す。
        if (s.Distance > s.First)
        {
            s.Returning = true;
            s.Wait = 0;
            Walk(s, dt * 4);
            if (s.Distance > s.First) return;
            s.Travel = s.Distance;
            s.Distance = 0;
        }
        float target = s.Absent || s.Leaving ? s.PathLength : 0;
        if (s.Travel != target)
        {
            float speed = Mathf.Max(6f, s.PathLength / 1.65f);
            if (ClockSpeed == 3) speed *= 3;
            if (s.Leaving) speed *= 1.5f;
            s.Travel = Mathf.MoveTowards(s.Travel, target, dt * speed);
        }
        if (s.Travel == target)
        {
            if (s.Leaving)
            {
                s.Leaving = false;
                s.Root.localPosition = AlongRoute(s);
                return;
            }
            Settle(s);
            return;
        }
        var next = AlongRoute(s);
        var delta = next - s.Root.localPosition;
        if (delta.sqrMagnitude > .000001f)
        {
            s.Facing = Mathf.Atan2(-delta.x, -delta.z) * Mathf.Rad2Deg;
            s.Stride += delta.magnitude * 5;
            s.Root.localPosition = next;
        }
        s.Walking = true;
    }

    private void LunchProps(Seat s)
    {
        var snack = new StudioMesh();
        // 先細りの殻と明るい縦縞。左右の手も同じ支点で口元に運ぶ。
        snack.Oval(0, -.04f, 0, .49f, .63f, .34f, 0x473439);
        snack.Oval(0, .18f, 0, .33f, .46f, .26f, 0x473439);
        snack.Oval(0, .07f, -.15f, .078f, .60f, .072f, 0xffde94);
        for (int i = -1; i <= 1; i += 2)
        {
            snack.Oval(i * .133f, 0, -.119f, .047f, .44f, .058f, 0xffefcf, i * 10);
            snack.Oval(i * .28f, -.085f, -.015f, .30f, .31f, .34f, Cream);
        }
        s.Seed = Part(snack, "Sunflower seed", s.Body);
        var cheeks = new StudioMesh();
        for (int i = -1; i <= 1; i += 2)
        {
            cheeks.Oval(i * .59f, -.31f, -.81f, .93f, .76f, .61f, Cream);
            cheeks.Oval(i * .66f, -.24f, -1.10f, .27f, .12f, .05f, 0xff9784);
        }
        s.Cheeks = Part(cheeks, "Cheek pouches", s.Head);
        var dream = new StudioMesh();
        dream.Box(0, .14f, 0, .34f, .075f, .08f, Cream);
        dream.Box(0, 0, 0, .08f, .42f, .08f, Cream, .02f, 0, -43);
        dream.Box(0, -.14f, 0, .34f, .075f, .08f, Cream);
        s.Dream = Part(dream, "Nap", s.Body);
    }

    private void LunchPose(Seat s, float time)
    {
        bool snack = s.Snack && !s.Walking;
        bool nap = s.Lunch && !s.Snack && !s.Walking;
        s.Seed.gameObject.SetActive(snack);
        s.Cheeks.gameObject.SetActive(snack);
        s.Paws.gameObject.SetActive(!snack);
        s.Dream.gameObject.SetActive(nap);
        if (snack)
        {
            float chew = Still ? .55f : .5f + .5f * Mathf.Sin(time * 13);
            float lift = Still ? .7f : Mathf.SmoothStep(0, 1, .6f + .55f * Mathf.Sin(time * 3));
            s.Head.localPosition = new Vector3(0, 2.62f - .06f * chew, .01f);
            s.Seed.localPosition = new Vector3(0, 1.84f + .22f * lift + .04f * chew, -1.42f + .20f * lift);
            s.Seed.localRotation = Quaternion.Euler(-13 + 16 * lift, 0, 6 * chew);
            float puff = Still ? .9f : .5f + .5f * Mathf.Sin(time * 3 - 1.5f);
            s.Cheeks.localScale = new Vector3(1 + .13f * puff, 1 + .15f * puff, .94f + .09f * chew);
        }
        else if (nap)
        {
            float breath = Mathf.Sin(time * 2.45f);
            s.Head.localPosition = new Vector3(0, 2.72f + .045f * breath, -.91f);
            s.Paws.localPosition = new Vector3(0, 2.04f, -1.81f);
            s.Dream.localPosition = new Vector3(.99f, 3.85f + .16f * breath, -.84f);
            s.Dream.localRotation = Quaternion.Euler(0, -25, -9 + 6 * breath);
            s.Dream.localScale = Vector3.one * (1.1f + .15f * breath);
        }
    }
}
