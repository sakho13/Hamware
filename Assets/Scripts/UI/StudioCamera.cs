using UnityEngine;
using UnityEngine.UIElements;

/// <summary>開発室の正投影カメラ。表示パネルの再構築時も視点を保つ。</summary>
internal sealed class StudioCamera
{
    private readonly Camera lens;
    private int count;
    private float yaw, pitch, size;
    private Vector3 center;
    private Transform following;
    private float HomeSize => count == 2 ? 5.9f : count == 3 ? 6.95f : count == 4 ? 7.6f : 8.95f;
    public void FollowSelection(Transform hamster)
    {
        if (following != null) following = hamster;
    }

    public StudioCamera(Camera camera) => lens = camera;

    public void Home(int occupants)
    {
        count = occupants;
        following = null;
        yaw = count == 2 ? -24 : -18;
        pitch = count == 2 ? 36 : 38;
        size = HomeSize;
        center = new Vector3(0, 1.36f, count == 2 ? 0 : -2.8f);
        if (count == 5) center = new Vector3(-.6f, 1.36f, -4.86f);
        if (count == 3) center += Quaternion.Euler(pitch, yaw, 0) * Vector3.up * .65f;
    }

    public void Focus(Transform hamster)
    {
        following = hamster;
        size = 2.35f;
    }

    public void Zoom(float steps)
    {
        size = Mathf.Clamp(size * Mathf.Pow(1.16f, Mathf.Clamp(steps, -8, 8)), 1.45f, HomeSize * 1.25f);
    }

    public void Orbit(Vector2 delta)
    {
        // 奥と左の壁が手前に回り込まない範囲に留める。
        yaw = Mathf.Clamp(yaw + delta.x * .32f, -76, 76);
        pitch = Mathf.Clamp(pitch - delta.y * .25f, 24, 66);
    }

    private void Pan(Vector2 delta, float scale)
    {
        if (scale <= 0) return;
        following = null;
        var horizontal = Quaternion.Euler(0, yaw, 0);
        float metres = 2 * lens.orthographicSize / (scale * lens.targetTexture.height);
        var next = center + horizontal * new Vector3(-delta.x, 0, delta.y / Mathf.Sin(Angle * Mathf.Deg2Rad)) * metres;
        float front = count == 2 ? -3.5f : count == 5 ? -14 : -8.5f;
        // L字の切り欠きでは床の縁に沿って移動し、反対側へ飛ばないようにする。
        float corner = count == 3 ? -3.5f : count == 5 ? -8.5f : front;
        if (next.x > 0 && next.z < corner)
        {
            if (center.z < corner) next.x = 0;
            else next.z = corner;
        }
        center.x = Mathf.Clamp(next.x, -6, 6);
        center.z = Mathf.Clamp(next.z, front, 2.5f);
    }

    private float Angle => Mathf.Max(pitch, 24 + Mathf.Max(0, yaw) * .34f);

    // ScaleAndCrop の倍率を3Dの投影・ヒット判定・ドラッグ移動で共有する。
    public float Apply(Vector2 viewport)
    {
        if (viewport.x <= 0 || viewport.y <= 0) return 0;
        var texture = lens.targetTexture;
        float scale = Mathf.Max(viewport.x / texture.width, viewport.y / texture.height);
        if (following != null)
            center = lens.transform.parent.InverseTransformPoint(following.position) + Vector3.up * 1.22f;
        var rotation = Quaternion.Euler(Angle, yaw, 0);
        lens.transform.localRotation = rotation;
        lens.transform.localPosition = center - rotation * Vector3.forward * 30;
        lens.orthographicSize = size * scale * texture.height / Mathf.Min(viewport.y, viewport.x / 1.6f);
        return scale;
    }

    public void Bind(VisualElement stage)
    {
        int pointer = -1, button = -1;
        Vector2 last = default;
        bool dragged = false;
        stage.RegisterCallback<WheelEvent>(evt =>
        {
            if (!stage.enabledInHierarchy) return;
            Zoom(evt.delta.y / 3f);
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);
        stage.RegisterCallback<PointerDownEvent>(evt =>
        {
            if (!stage.enabledInHierarchy || pointer >= 0) return;
            dragged = false;
            last = evt.position;
            if (evt.button != 1 && evt.button != 2) return;
            pointer = evt.pointerId;
            button = evt.button;
            stage.CapturePointer(pointer);
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);
        stage.RegisterCallback<PointerMoveEvent>(evt =>
        {
            var position = (Vector2)evt.position;
            if (evt.pointerId != pointer)
            {
                if ((evt.pressedButtons & 1) != 0 && (position - last).sqrMagnitude > 16) dragged = true;
                return;
            }
            var delta = position - last;
            last = position;
            if (stage.enabledInHierarchy)
            {
                if (button == 1) Orbit(delta);
                else Pan(delta, Apply(stage.contentRect.size));
            }
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);
        stage.RegisterCallback<PointerUpEvent>(evt =>
        {
            if (evt.pointerId != pointer || evt.button != button) return;
            stage.ReleasePointer(pointer);
            pointer = -1;
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);
        stage.RegisterCallback<PointerCaptureOutEvent>(evt =>
        {
            if (evt.pointerId == pointer) pointer = -1;
        });
        stage.RegisterCallback<ClickEvent>(evt =>
        {
            if (dragged || evt.button > 0) evt.StopImmediatePropagation();
        }, TrickleDown.TrickleDown);
    }
}
