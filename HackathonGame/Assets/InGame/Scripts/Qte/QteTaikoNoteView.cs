using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// スクロール中の音符 1 個（プール用）。
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public sealed class QteTaikoNoteView : MonoBehaviour
{
    [SerializeField]
    private RectTransform _rectTransform;

    [SerializeField]
    private CanvasGroup _canvasGroup;

    [SerializeField]
    private Image _noteImage;

    private Tweener _fadeTween;
    private Image _holdTail;
    private Image _holdEndCap;
    private Image _swipeMarker;
    private bool _swipeMarkerOnTail;

    /// <summary>払いマーカー（上向き矢印）をノートの上に出す高さ（ノート高さに対する割合）。</summary>
    private const float SwipeMarkerHeightRatio = 0.62f;

    /// <summary>ロングノーツの帯（ノート中心から右へ伸びる）。head の右端から始める割合。</summary>
    private const float HoldTailStartFromHalfWidth = 0.8f;

    private void Awake()
    {
        if (_rectTransform == null)
        {
            _rectTransform = transform as RectTransform;
        }

        if (_canvasGroup == null)
        {
            _canvasGroup = GetComponent<CanvasGroup>();
        }

        if (_noteImage == null)
        {
            _noteImage = GetComponent<Image>();
        }
    }

    private void OnDestroy()
    {
        KillFade();
    }

    /// <summary>プールに戻す（画面外へ退避してから非表示）。</summary>
    public void ResetForPool(float offScreenX, float laneY)
    {
        KillFade();
        ResetVisualAlpha();

        if (_rectTransform == null)
        {
            _rectTransform = transform as RectTransform;
        }

        _rectTransform.anchoredPosition = new Vector2(offScreenX, laneY);
        HideHoldTail();
        HideSwipeMarker();
        SetEmphasis(1f, Color.white);
        gameObject.SetActive(false);
    }

    /// <summary>
    /// ロングノーツの帯を表示する。<paramref name="tailEndOffsetFromCenter"/> はノート中心から帯の終端までの符号付き距離（親ローカル X、負なら左側へ伸びる）。
    /// </summary>
    public void SetHoldTail(float tailEndOffsetFromCenter, Color color, float heightRatio)
    {
        EnsureHoldTail();
        // 帯は流れる向きの後ろ側へ伸びる（左→右なら左、右→左なら右）。
        float side = tailEndOffsetFromCenter >= 0f ? 1f : -1f;
        float distance = Mathf.Abs(tailEndOffsetFromCenter);
        float start = NoteWidth * 0.5f * HoldTailStartFromHalfWidth;
        float width = Mathf.Max(0f, distance - start);
        RectTransform tailRect = _holdTail.rectTransform;
        tailRect.pivot = new Vector2(side > 0f ? 0f : 1f, 0.5f);
        tailRect.anchoredPosition = new Vector2(side * start, 0f);
        RectTransform rt = RectTransform;
        tailRect.sizeDelta = new Vector2(width, rt.rect.height * Mathf.Clamp01(heightRatio));
        _holdTail.color = color;
        _holdTail.gameObject.SetActive(width > 0.5f);

        // 帯の終端にも頭と同じアイコンを置く（icon + 帯 + icon）。
        RectTransform capRect = _holdEndCap.rectTransform;
        capRect.anchoredPosition = new Vector2(tailEndOffsetFromCenter, 0f);
        capRect.sizeDelta = rt.rect.size;
        if (_noteImage != null)
        {
            _holdEndCap.sprite = _noteImage.sprite;
            _holdEndCap.preserveAspect = _noteImage.preserveAspect;
        }

        _holdEndCap.gameObject.SetActive(distance > 0.5f);
        if (_swipeMarker != null && _swipeMarkerOnTail)
        {
            PlaceSwipeMarker(tailEndOffsetFromCenter);
        }
    }

    /// <summary>
    /// 払いノーツの目印（上向き矢印）を出す。<paramref name="onTail"/> なら帯の終端（押し続けて最後に払う）、そうでなければ頭の上。
    /// </summary>
    public void SetSwipeMarker(Sprite arrow, bool onTail, Color color)
    {
        if (_swipeMarker == null)
        {
            var markerObject = new GameObject("SwipeMarker", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            markerObject.transform.SetParent(RectTransform, false);
            _swipeMarker = markerObject.GetComponent<Image>();
            _swipeMarker.raycastTarget = false;
            _swipeMarker.preserveAspect = true;
            RectTransform markerRect = _swipeMarker.rectTransform;
            markerRect.anchorMin = markerRect.anchorMax = new Vector2(0.5f, 0.5f);
            markerRect.pivot = new Vector2(0.5f, 0.5f);
        }

        _swipeMarker.transform.SetAsLastSibling();
        _swipeMarker.sprite = arrow;
        _swipeMarker.color = color;
        float size = RectTransform.rect.height * 0.5f;
        _swipeMarker.rectTransform.sizeDelta = new Vector2(size, size);
        _swipeMarkerOnTail = onTail;
        PlaceSwipeMarker(0f);
        _swipeMarker.gameObject.SetActive(true);
    }

    /// <summary>特別なノーツ（技術ノーツなど）を大きく・色付きにする。プールに戻すと元に戻る。</summary>
    public void SetEmphasis(float scale, Color color)
    {
        RectTransform.localScale = Vector3.one * scale;
        if (_noteImage == null)
        {
            _noteImage = GetComponent<Image>();
        }

        if (_noteImage != null)
        {
            _noteImage.color = color;
        }
    }

    public void HideSwipeMarker()
    {
        if (_swipeMarker != null)
        {
            _swipeMarker.gameObject.SetActive(false);
        }
    }

    private void PlaceSwipeMarker(float offsetX)
    {
        _swipeMarker.rectTransform.anchoredPosition =
            new Vector2(offsetX, RectTransform.rect.height * SwipeMarkerHeightRatio);
    }

    public void HideHoldTail()
    {
        if (_holdTail != null)
        {
            _holdTail.gameObject.SetActive(false);
        }

        if (_holdEndCap != null)
        {
            _holdEndCap.gameObject.SetActive(false);
        }
    }

    private void EnsureHoldTail()
    {
        if (_holdTail != null)
        {
            return;
        }

        var tailObject = new GameObject("HoldTail", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        tailObject.transform.SetParent(RectTransform, false);
        _holdTail = tailObject.GetComponent<Image>();
        _holdTail.raycastTarget = false;
        RectTransform tailRect = _holdTail.rectTransform;
        tailRect.anchorMin = new Vector2(0.5f, 0.5f);
        tailRect.anchorMax = new Vector2(0.5f, 0.5f);
        tailRect.pivot = new Vector2(0f, 0.5f);
        tailRect.localScale = Vector3.one;
        // 帯は頭（ノート本体）の下に見せたいので先頭の子にする。
        tailObject.transform.SetAsFirstSibling();

        var capObject = new GameObject("HoldEndCap", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        capObject.transform.SetParent(RectTransform, false);
        capObject.transform.SetSiblingIndex(1);
        _holdEndCap = capObject.GetComponent<Image>();
        _holdEndCap.raycastTarget = false;
        RectTransform capRect = _holdEndCap.rectTransform;
        capRect.anchorMin = new Vector2(0.5f, 0.5f);
        capRect.anchorMax = new Vector2(0.5f, 0.5f);
        capRect.pivot = new Vector2(0.5f, 0.5f);
        capRect.localScale = Vector3.one;
    }

    /// <summary>音符の幅（ローカル）。</summary>
    public float NoteWidth
    {
        get
        {
            RectTransform rt = _rectTransform != null ? _rectTransform : transform as RectTransform;
            return rt != null ? rt.rect.width : 0f;
        }
    }

    /// <summary>画面外に配置してから表示する。</summary>
    public void ActivateAt(float anchoredX, float anchoredY)
    {
        if (_rectTransform == null)
        {
            _rectTransform = transform as RectTransform;
        }

        KillFade();
        ResetVisualAlpha();
        gameObject.SetActive(false);
        _rectTransform.anchoredPosition = new Vector2(anchoredX, anchoredY);
        gameObject.SetActive(true);
    }

    /// <summary>音符スプライトを差し替える。</summary>
    public void ApplySprite(Sprite sprite)
    {
        if (_noteImage == null)
        {
            _noteImage = GetComponent<Image>();
        }

        if (_noteImage != null && sprite != null)
        {
            _noteImage.sprite = sprite;
        }
    }

    /// <summary>Good 帯通過 Miss 時のフェードアウト。</summary>
    public void PlayPassMissFadeOut(float duration, Action onComplete)
    {
        if (_canvasGroup == null)
        {
            _canvasGroup = GetComponent<CanvasGroup>();
        }

        KillFade();
        _canvasGroup.alpha = 1f;

        if (duration <= 0f)
        {
            _canvasGroup.alpha = 0f;
            onComplete?.Invoke();
            return;
        }

        _fadeTween = _canvasGroup
            .DOFade(0f, duration)
            .SetEase(Ease.Linear)
            .SetUpdate(true)
            .SetLink(gameObject, LinkBehaviour.KillOnDestroy)
            .OnComplete(() =>
            {
                _fadeTween = null;
                onComplete?.Invoke();
            })
            .OnKill(() => _fadeTween = null);
    }

    /// <summary>進行中のフェードを停止する。</summary>
    public void KillFade()
    {
        if (_fadeTween != null && _fadeTween.IsActive())
        {
            _fadeTween.Kill(false);
        }

        _fadeTween = null;
    }

    /// <summary>位置のみ更新。</summary>
    public void SetAnchoredPosition(float anchoredX, float anchoredY)
    {
        _rectTransform.anchoredPosition = new Vector2(anchoredX, anchoredY);
    }

    /// <summary>判定に使う RectTransform。</summary>
    public RectTransform RectTransform
    {
        get
        {
            if (_rectTransform == null)
            {
                _rectTransform = transform as RectTransform;
            }

            return _rectTransform;
        }
    }

    /// <summary>ノート中心の anchoredPosition（親ローカル）。</summary>
    public Vector2 GetCenterAnchoredPosition()
    {
        RectTransform rt = RectTransform;
        return rt.anchoredPosition + new Vector2(GetCenterAnchoredOffsetX(), 0f);
    }

    /// <summary>rect.center と anchoredPosition（pivot）の X 差（親ローカル）。</summary>
    public float GetCenterAnchoredOffsetX()
    {
        RectTransform rt = RectTransform;
        RectTransform parent = rt.parent as RectTransform;
        if (parent == null)
        {
            return 0f;
        }

        Camera cam = null;
        Canvas canvas = rt.GetComponentInParent<Canvas>();
        if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            cam = canvas.worldCamera;
        }

        Vector3 centerWorld = rt.TransformPoint(rt.rect.center);
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                parent,
                RectTransformUtility.WorldToScreenPoint(cam, centerWorld),
                cam,
                out Vector2 centerLocal))
        {
            return 0f;
        }

        return centerLocal.x - rt.anchoredPosition.x;
    }

    private void ResetVisualAlpha()
    {
        if (_canvasGroup == null)
        {
            _canvasGroup = GetComponent<CanvasGroup>();
        }

        if (_canvasGroup != null)
        {
            _canvasGroup.alpha = 1f;
        }
    }
}
