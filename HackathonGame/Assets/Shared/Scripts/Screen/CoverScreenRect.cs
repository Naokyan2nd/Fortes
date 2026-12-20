using UnityEngine;

/// <summary>
/// 全画面の背景・暗幕を、画面（Canvas）が基準より大きく見える端末でも覆い切れるよう、縦横比を保ったまま拡大する。
/// 画面より小さいときだけ大きくし、基準どおりの端末では元の大きさのまま。親が小さな入れ物でも使える。
/// </summary>
[RequireComponent(typeof(RectTransform))]
public sealed class CoverScreenRect : MonoBehaviour
{
    private RectTransform _rect;
    private RectTransform _canvasRect;
    private Vector2 _baseSize;
    private Vector2 _appliedCanvasSize;

    private void Awake()
    {
        _rect = (RectTransform)transform;
        _baseSize = _rect.sizeDelta;
        Canvas canvas = GetComponentInParent<Canvas>();
        _canvasRect = canvas != null ? (RectTransform)canvas.rootCanvas.transform : null;
    }

    private void OnEnable()
    {
        _appliedCanvasSize = Vector2.zero;
        Apply();
    }

    private void LateUpdate()
    {
        Apply();
    }

    private void Apply()
    {
        if (_canvasRect == null || _baseSize.x <= 0f || _baseSize.y <= 0f)
        {
            return;
        }

        Vector2 canvasSize = _canvasRect.rect.size;
        if (canvasSize == _appliedCanvasSize)
        {
            return;
        }

        _appliedCanvasSize = canvasSize;
        float scale = Mathf.Max(1f, canvasSize.x / _baseSize.x, canvasSize.y / _baseSize.y);
        _rect.sizeDelta = _baseSize * scale;
    }
}
