using System.Collections.Generic;
using R3;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// レコ（ターンテーブル）左上のつまみ。指でぐるっと回すと BGM の音量（GameAudioSettings.BgmVolume）が変わる。
/// つまみの絵は本体に描いてあり、ここでは青い目盛り線（Resources/CdReco/knob_pointer）だけを重ねて回す。
/// CD の画像がつまみの上に重なるので EventSystem には頼らず、HomeSceneManager と同じく自前でポインタを見る。
/// </summary>
public sealed class RecoVolumeKnob : MonoBehaviour
{
    // 目盛り線が真上を向いたときが音量 0.5。左下（音量 0）から右下（音量 1）まで回る
    private const float MaxAngleFromTop = 135f;
    // つまみが小さく指で回しにくいので、押せる範囲はつまみより広めにとる（つまみ半径に対する割合）
    private const float HitRadiusRatio = 2.2f;
    // 指がつまみの外にあるときは回した角度で、つまみの上にあるときは上下左右のなぞりで音量を変える
    // （中心に近いと角度が暴れるため）。上・右へなぞると音量アップ。0→1 になぞる距離（つまみ半径に対する割合）
    private const float LinearDragRangeRatio = 6f;

    private RectTransform _root;
    private RectTransform _pointer;
    private float _hitRadius;
    private float _knobRadius;
    private RectTransform _cd;
    private Canvas _canvas;
    private bool _dragging;
    private Vector2 _lastLocal;
    private float _volume;
    private readonly List<RaycastResult> _raycastResults = new List<RaycastResult>();

    public bool IsDragging => _dragging;

    /// <param name="body">ターンテーブル本体の RectTransform</param>
    /// <param name="center">本体の中心から見たつまみの中心（本体ローカル）</param>
    /// <param name="knobRadius">つまみ（黒い外周）の半径（本体ローカル）</param>
    /// <param name="cd">本体の上に載っている CD。指が最前面で CD に当たっているときだけ操作を受け付ける</param>
    public static RecoVolumeKnob Create(RectTransform body, Vector2 center, float knobRadius, Sprite pointerSprite, RectTransform cd)
    {
        var go = new GameObject("RecoVolumeKnob", typeof(RectTransform));
        var root = (RectTransform)go.transform;
        root.SetParent(body, false);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.anchoredPosition = center;
        root.sizeDelta = Vector2.one * knobRadius * 2f;

        RecoVolumeKnob knob = go.AddComponent<RecoVolumeKnob>();
        knob._root = root;
        knob._knobRadius = knobRadius;
        knob._hitRadius = knobRadius * HitRadiusRatio;
        knob._cd = cd;
        knob._canvas = body.GetComponentInParent<Canvas>()?.rootCanvas;

        var pointerGo = new GameObject("Pointer", typeof(RectTransform));
        knob._pointer = (RectTransform)pointerGo.transform;
        knob._pointer.SetParent(root, false);
        knob._pointer.anchorMin = knob._pointer.anchorMax = new Vector2(0.5f, 0.5f);
        // 目盛り線の絵はつまみの黒い外周より少し大きい正方形（中心がつまみの中心）
        knob._pointer.sizeDelta = Vector2.one * knobRadius * 2f * (80f / 92f);
        Image pointerImage = pointerGo.AddComponent<Image>();
        pointerImage.sprite = pointerSprite;
        pointerImage.raycastTarget = false;

        knob._volume = GameAudioSettings.BgmVolume.CurrentValue;
        knob.ApplyAngle();
        GameAudioSettings.BgmVolume
            .Subscribe(v =>
            {
                knob._volume = v;
                knob.ApplyAngle();
            })
            .AddTo(knob);
        return knob;
    }

    /// <summary>この画面座標を押したらつまみの操作になるか（HomeSceneManager が CD の手回しと取り合わないように使う）</summary>
    public bool IsPointerOverKnob(Vector2 screenPosition)
    {
        return isActiveAndEnabled
            && TryGetLocal(screenPosition, out Vector2 local)
            && local.magnitude <= _hitRadius
            && IsTopmostUiOurs(screenPosition);
    }

    private void Update()
    {
        // メニュー・クレジット表示中は触れない
        if (OutGameMenuView.IsAnyPanelOpen)
        {
            EndDrag();
            return;
        }

        if (!TryGetPrimaryPointer(out Vector2 screen, out bool pressed, out bool began))
        {
            EndDrag();
            return;
        }

        if (began && IsPointerOverKnob(screen))
        {
            _dragging = TryGetLocal(screen, out _lastLocal);
            _pointer.localScale = Vector3.one * 1.12f;
        }

        if (!pressed)
        {
            EndDrag();
            return;
        }

        if (!_dragging || !TryGetLocal(screen, out Vector2 now))
        {
            return;
        }

        float volumeDelta;
        if (now.magnitude >= _knobRadius && _lastLocal.magnitude >= _knobRadius)
        {
            // 時計回り（角度が減る向き）で音量アップ
            float lastAngle = Mathf.Atan2(_lastLocal.y, _lastLocal.x) * Mathf.Rad2Deg;
            float angle = Mathf.Atan2(now.y, now.x) * Mathf.Rad2Deg;
            volumeDelta = -Mathf.DeltaAngle(lastAngle, angle) / (MaxAngleFromTop * 2f);
        }
        else
        {
            Vector2 move = now - _lastLocal;
            volumeDelta = (move.x + move.y) / (_knobRadius * LinearDragRangeRatio);
        }

        _lastLocal = now;
        float next = Mathf.Clamp01(_volume + volumeDelta);
        if (!Mathf.Approximately(next, _volume))
        {
            GameAudioSettings.SetBgmVolume(next);
        }
    }

    private void EndDrag()
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        _pointer.localScale = Vector3.one;
        GameAudioSettings.Save();
    }

    private void OnDisable()
    {
        EndDrag();
    }

    private void ApplyAngle()
    {
        if (_pointer != null)
        {
            _pointer.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(MaxAngleFromTop, -MaxAngleFromTop, _volume));
        }
    }

    private Camera EventCamera =>
        _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay ? _canvas.worldCamera : null;

    private bool TryGetLocal(Vector2 screenPosition, out Vector2 local)
    {
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screenPosition, EventCamera, out local);
    }

    // 弾窗やボタンが上に重なっているときは触らない。CD（またはこの本体）より手前に
    // 押せる UI（ボタン・タップ反応など）が無ければ操作できる。飾りの画像（raycastTarget だけ有効）は無視する
    private bool IsTopmostUiOurs(Vector2 screenPosition)
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            return true;
        }

        _raycastResults.Clear();
        eventSystem.RaycastAll(new PointerEventData(eventSystem) { position = screenPosition }, _raycastResults);
        if (_raycastResults.Count == 0)
        {
            return true;
        }

        for (int i = 0; i < _raycastResults.Count; i++)
        {
            GameObject hit = _raycastResults[i].gameObject;
            if (hit == null)
            {
                continue;
            }

            Transform t = hit.transform;
            if ((_cd != null && t.IsChildOf(_cd)) || t.IsChildOf(_root.parent))
            {
                return true;
            }

            if (IsInteractiveUi(hit))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsInteractiveUi(GameObject hit)
    {
        return ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit) != null
            || ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit) != null
            || ExecuteEvents.GetEventHandler<IBeginDragHandler>(hit) != null;
    }

    private static bool TryGetPrimaryPointer(out Vector2 screenPosition, out bool isPressed, out bool beganPress)
    {
        if (Input.touchCount > 0)
        {
            Touch touch = Input.GetTouch(0);
            screenPosition = touch.position;
            isPressed = touch.phase != TouchPhase.Ended && touch.phase != TouchPhase.Canceled;
            beganPress = touch.phase == TouchPhase.Began;
            return true;
        }

        screenPosition = Input.mousePosition;
        isPressed = Input.GetMouseButton(0);
        beganPress = Input.GetMouseButtonDown(0);
        return true;
    }
}
