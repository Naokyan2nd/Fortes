using UnityEngine;

/// <summary>
/// RectTransform のアンカーを Screen.safeArea に合わせる（ノッチ・角丸の外に UI がはみ出さないように）。
/// 回転や解像度変更にも追従する。親は画面全体に広がる Canvas 直下を想定。
/// </summary>
[RequireComponent(typeof(RectTransform))]
public sealed class SafeAreaFitter : MonoBehaviour
{
    private RectTransform _rectTransform;
    private Rect _appliedSafeArea;
    private Vector2Int _appliedScreenSize;

    private void Awake()
    {
        _rectTransform = (RectTransform)transform;
        Apply();
    }

    private void Update()
    {
        // 回転・解像度変更時のみ再計算する
        if (Screen.safeArea != _appliedSafeArea
            || Screen.width != _appliedScreenSize.x
            || Screen.height != _appliedScreenSize.y)
        {
            Apply();
        }
    }

    private void Apply()
    {
        Rect safeArea = Screen.safeArea;
        _appliedSafeArea = safeArea;
        _appliedScreenSize = new Vector2Int(Screen.width, Screen.height);
        if (Screen.width <= 0 || Screen.height <= 0)
        {
            return;
        }

        _rectTransform.anchorMin = new Vector2(safeArea.xMin / Screen.width, safeArea.yMin / Screen.height);
        _rectTransform.anchorMax = new Vector2(safeArea.xMax / Screen.width, safeArea.yMax / Screen.height);
        _rectTransform.offsetMin = Vector2.zero;
        _rectTransform.offsetMax = Vector2.zero;
    }
}
