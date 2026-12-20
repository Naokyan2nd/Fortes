using System;
using System.Collections.Generic;
using R3;
using R3.Triggers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// 太鼓風 QTE の UI ルート（タップ受付・音符プール）。
/// </summary>
[DefaultExecutionOrder(-200)]
public sealed class QteTaikoView : MonoBehaviour,
    IPointerDownHandler,
    IPointerUpHandler,
    IInitializePotentialDragHandler,
    IDragHandler
{
    private const float OffScreenSpawnMargin = 48f;

    [SerializeField]
    private RectTransform _noteParent;

    [SerializeField]
    private QteTaikoNoteView _notePrefab;

    [SerializeField]
    private Image _raycastCatcher;

    [SerializeField]
    private int _notePoolPrewarmCount = 5;

    [SerializeField]
    [Tooltip("オンなら音符が流れるレーンの上を押したときだけタップとして受け付ける。オフで画面のどこでも可。")]
    private bool _requireTapOnNoteTrack = false;

    [SerializeField]
    [Tooltip("各レーン中心からの上下の押し判定範囲（NoteParent ローカル単位）。音符の半分の高さ＋余裕。")]
    private float _noteTrackTapPaddingY = 150f;

    [SerializeField]
    [Tooltip("払いと見なす指の移動量（画面の高さに対する割合）。押したまま続けて払える。")]
    [Range(0.02f, 0.2f)]
    private float _swipeThresholdScreenRatio = 0.06f;

    private readonly Stack<QteTaikoNoteView> _pool = new Stack<QteTaikoNoteView>();
    private readonly Subject<double> _tapDspSubject = new Subject<double>();
    private readonly Subject<QteTapInput> _tapSubject = new Subject<QteTapInput>();
    private bool _inputEnabled = true;
    private readonly Dictionary<int, int> _heldPointerLanes = new Dictionary<int, int>();
    private readonly Subject<QteSwipeInput> _swipeSubject = new Subject<QteSwipeInput>();
    private readonly Dictionary<int, Vector2> _swipeAnchors = new Dictionary<int, Vector2>();
    private float[] _laneLocalYs = { 0f };

    /// <summary>タップ（レーン付き）。レーンは押した位置に最も近いレーン。</summary>
    public Observable<QteTapInput> OnTap => _tapSubject;

    /// <summary>払い（押したままの指が一定以上動いた）。続けて動かせば何度でも来る。</summary>
    public Observable<QteSwipeInput> OnSwipe => _swipeSubject;

    /// <summary>ロングノーツ用: 指定レーンを押し続けているか。</summary>
    public bool IsHeld(int lane)
    {
        if (!_inputEnabled)
        {
            return false;
        }

        foreach (KeyValuePair<int, int> entry in _heldPointerLanes)
        {
            if (entry.Value == lane)
            {
                return true;
            }
        }

        return IsLaneKeyHeld(lane);
    }

    /// <summary>レーンの中心 Y（NoteParent ローカル）を設定する。1 要素なら単一レーン。</summary>
    public void SetLaneLayout(float[] laneLocalYs)
    {
        _laneLocalYs = laneLocalYs != null && laneLocalYs.Length > 0 ? laneLocalYs : new[] { 0f };
    }

    public int LaneCount => _laneLocalYs.Length;

    /// <summary>音符の親（五線譜の子）。</summary>
    public RectTransform NoteParent => _noteParent;

    /// <summary>タップ時の dsp 時刻ストリーム。</summary>
    public Observable<double> OnTapDsp => _tapDspSubject;

    private void Awake()
    {
        if (_raycastCatcher != null)
        {
            _raycastCatcher.raycastTarget = true;
        }

        PrewarmNotePool();
    }

    private void OnDestroy()
    {
        _tapDspSubject.Dispose();
        _tapSubject.Dispose();
        _swipeSubject.Dispose();
    }

    /// <summary>
    /// タップを無効化（判定確定後など）。
    /// </summary>
    public void SetInputEnabled(bool enabled)
    {
        _inputEnabled = enabled;
        if (!enabled)
        {
            _heldPointerLanes.Clear();
            _swipeAnchors.Clear();
        }
    }

    private void Update()
    {
        if (!_inputEnabled)
        {
            return;
        }

        for (int lane = 0; lane < _laneLocalYs.Length; lane++)
        {
            if (WasLaneKeyPressedThisFrame(lane))
            {
                NotifyTap(lane);
            }
        }

        if (TryGetSwipeKeyPressedThisFrame(out QteSwipeDirection keyDirection))
        {
            _swipeSubject.OnNext(new QteSwipeInput(Time.realtimeSinceStartupAsDouble, keyDirection));
        }
    }

    // キーボード（エディタ確認用）: 矢印キーで払い。
    private static bool TryGetSwipeKeyPressedThisFrame(out QteSwipeDirection direction)
    {
        direction = QteSwipeDirection.Up;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            Keyboard k = Keyboard.current;
            if (k.upArrowKey.wasPressedThisFrame) { direction = QteSwipeDirection.Up; return true; }
            if (k.downArrowKey.wasPressedThisFrame) { direction = QteSwipeDirection.Down; return true; }
            if (k.leftArrowKey.wasPressedThisFrame) { direction = QteSwipeDirection.Left; return true; }
            if (k.rightArrowKey.wasPressedThisFrame) { direction = QteSwipeDirection.Right; return true; }
            return false;
        }
#endif
        if (Input.GetKeyDown(KeyCode.UpArrow)) { direction = QteSwipeDirection.Up; return true; }
        if (Input.GetKeyDown(KeyCode.DownArrow)) { direction = QteSwipeDirection.Down; return true; }
        if (Input.GetKeyDown(KeyCode.LeftArrow)) { direction = QteSwipeDirection.Left; return true; }
        if (Input.GetKeyDown(KeyCode.RightArrow)) { direction = QteSwipeDirection.Right; return true; }
        return false;
    }

    // キーボード（エディタ確認用）: 上レーン = Space / F、下レーン = J。
    private static bool WasLaneKeyPressedThisFrame(int lane)
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            return lane == 0
                ? Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.fKey.wasPressedThisFrame
                : Keyboard.current.jKey.wasPressedThisFrame;
        }
#endif
        return lane == 0
            ? Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.F)
            : Input.GetKeyDown(KeyCode.J);
    }

    private static bool IsLaneKeyHeld(int lane)
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            return lane == 0
                ? Keyboard.current.spaceKey.isPressed || Keyboard.current.fKey.isPressed
                : Keyboard.current.jKey.isPressed;
        }
#endif
        return lane == 0
            ? Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.F)
            : Input.GetKey(KeyCode.J);
    }

    /// <summary>
    /// 押した位置からレーンを求める。音符レーン外を押した場合は false（タップとして扱わない）。
    /// </summary>
    private bool TryResolveLane(PointerEventData eventData, out int lane)
    {
        lane = 0;
        if (_noteParent == null)
        {
            return true;
        }

        Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : eventData.enterEventCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_noteParent, eventData.position, cam, out Vector2 local))
        {
            return !_requireTapOnNoteTrack;
        }

        if (_requireTapOnNoteTrack && !IsInsideNoteTrack(local))
        {
            return false;
        }

        if (_laneLocalYs.Length <= 1)
        {
            return true;
        }

        int best = 0;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < _laneLocalYs.Length; i++)
        {
            float distance = Mathf.Abs(local.y - _laneLocalYs[i]);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        lane = best;
        return true;
    }

    /// <summary>NoteParent ローカル座標がいずれかのレーン（中心 ± 余白）の上か。</summary>
    private bool IsInsideNoteTrack(Vector2 local)
    {
        Rect rect = _noteParent.rect;
        if (local.x < rect.xMin || local.x > rect.xMax)
        {
            return false;
        }

        for (int i = 0; i < _laneLocalYs.Length; i++)
        {
            if (Mathf.Abs(local.y - _laneLocalYs[i]) <= _noteTrackTapPaddingY)
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public void OnPointerDown(PointerEventData eventData)
    {
        if (!_inputEnabled)
        {
            return;
        }

        if (!TryResolveLane(eventData, out int lane))
        {
            return;
        }

        _heldPointerLanes[eventData.pointerId] = lane;
        _swipeAnchors[eventData.pointerId] = eventData.position;
        NotifyTap(lane);
    }

    /// <inheritdoc />
    public void OnPointerUp(PointerEventData eventData)
    {
        // 押してすぐ払って離した（1 フレーム内）場合も払いを拾う
        TryNotifySwipe(eventData.pointerId, eventData.position);
        _heldPointerLanes.Remove(eventData.pointerId);
        _swipeAnchors.Remove(eventData.pointerId);
    }

    /// <inheritdoc />
    public void OnInitializePotentialDrag(PointerEventData eventData)
    {
        // 小さな払いもすぐ拾えるよう、ドラッグ開始のしきい値を使わない
        eventData.useDragThreshold = false;
    }

    /// <inheritdoc />
    public void OnDrag(PointerEventData eventData)
    {
        if (_inputEnabled)
        {
            TryNotifySwipe(eventData.pointerId, eventData.position);
        }
    }

    // 押した位置（前回の払い位置）から一定以上動いたら払いを通知し、起点を今の位置に移す
    private void TryNotifySwipe(int pointerId, Vector2 screenPosition)
    {
        if (!_swipeAnchors.TryGetValue(pointerId, out Vector2 anchor))
        {
            return;
        }

        Vector2 delta = screenPosition - anchor;
        if (delta.magnitude < Screen.height * _swipeThresholdScreenRatio)
        {
            return;
        }

        QteSwipeDirection direction = Mathf.Abs(delta.x) > Mathf.Abs(delta.y)
            ? delta.x > 0f ? QteSwipeDirection.Right : QteSwipeDirection.Left
            : delta.y > 0f ? QteSwipeDirection.Up : QteSwipeDirection.Down;
        _swipeAnchors[pointerId] = screenPosition;
        _swipeSubject.OnNext(new QteSwipeInput(Time.realtimeSinceStartupAsDouble, direction));
    }

    private void NotifyTap(int lane)
    {
        _tapDspSubject.OnNext(AudioSettings.dspTime);
        _tapSubject.OnNext(new QteTapInput(Time.realtimeSinceStartupAsDouble, lane));
    }

    /// <summary>
    /// 判定対象とする水平範囲（NoteParent ローカル・中心 X）。
    /// </summary>
    public bool TryGetPlayViewportXBounds(out float xMin, out float xMax)
    {
        if (_noteParent == null)
        {
            xMin = float.NegativeInfinity;
            xMax = float.PositiveInfinity;
            return false;
        }

        Rect rect = _noteParent.rect;
        xMin = rect.xMin;
        xMax = rect.xMax;
        return true;
    }

    /// <summary>ノート中心がプレイ表示範囲内か（画面外右／左は false）。</summary>
    public bool IsNoteCenterInPlayViewport(float centerAnchoredX)
    {
        if (!TryGetPlayViewportXBounds(out float xMin, out float xMax))
        {
            return true;
        }

        return centerAnchoredX >= xMin && centerAnchoredX <= xMax;
    }

    /// <summary>
    /// 親 Rect の右端より外側（画面外）のスポーン X を返す。
    /// </summary>
    public float GetOffScreenSpawnX()
    {
        if (_noteParent == null)
        {
            return OffScreenSpawnMargin;
        }

        float noteHalfWidth = _notePrefab != null ? _notePrefab.NoteWidth * 0.5f : 0f;
        float parentHalfWidth = _noteParent.rect.width * 0.5f;
        return parentHalfWidth + noteHalfWidth + OffScreenSpawnMargin;
    }

    private void PrewarmNotePool()
    {
        if (_notePoolPrewarmCount <= 0 || _notePrefab == null || _noteParent == null)
        {
            if (_notePoolPrewarmCount > 0 && (_notePrefab == null || _noteParent == null))
            {
                Debug.LogError("[QteTaikoView] 音符 Prewarm に _notePrefab / _noteParent が必要です。", this);
            }

            return;
        }

        float offScreenX = GetOffScreenSpawnX();
        for (int i = _pool.Count; i < _notePoolPrewarmCount; i++)
        {
            QteTaikoNoteView instance = Instantiate(_notePrefab, _noteParent);
            instance.ResetForPool(offScreenX, 0f);
            _pool.Push(instance);
        }
    }

    /// <summary>
    /// プールから音符を取得する（非表示のまま。ActivateAt まで表示しない）。
    /// </summary>
    public QteTaikoNoteView RentNote(float offScreenX, float laneY)
    {
        QteTaikoNoteView note;
        if (_pool.Count > 0)
        {
            note = _pool.Pop();
        }
        else
        {
            note = Instantiate(_notePrefab, _noteParent);
            note.gameObject.SetActive(false);
        }

        note.ResetForPool(offScreenX, laneY);
        return note;
    }

    /// <summary>音符をプールへ戻す。</summary>
    public void ReturnNote(QteTaikoNoteView note, float offScreenX, float laneY)
    {
        if (note == null)
        {
            return;
        }

        note.ResetForPool(offScreenX, laneY);
        _pool.Push(note);
    }
}

/// <summary>QTE の払い入力（実時間と向き）。</summary>
public readonly struct QteSwipeInput
{
    public readonly double Realtime;
    public readonly QteSwipeDirection Direction;

    public QteSwipeInput(double realtime, QteSwipeDirection direction)
    {
        Realtime = realtime;
        Direction = direction;
    }
}

/// <summary>QTE のタップ入力（実時間とレーン）。</summary>
public readonly struct QteTapInput
{
    public readonly double Realtime;
    public readonly int Lane;

    public QteTapInput(double realtime, int lane)
    {
        Realtime = realtime;
        Lane = lane;
    }
}
