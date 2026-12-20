using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 常時表示のウェーブ数（WAVE current/total）。
/// 見た目（斜めの暗い板・ネオンの縁・ウェーブ数ぶんの進行マス）は実行時に組み立てる。
/// </summary>
public sealed class WavePanelView : MonoBehaviour
{
    // 「WAVE」は小さく控えめに、今のウェーブ数を大きくネオン色で、総数は小さく
    private const string Format =
        "<size=55%><color=#A8B8D0>WAVE</color></size>  <color=#4DF2FF>{0}</color><size=60%><color=#7F8FA8> / {1}</color></size>";

    private static readonly Color PanelColor = new Color(0.03f, 0.02f, 0.09f, 0.78f);
    private static readonly Color AccentColor = new Color(0.3f, 0.95f, 1f, 1f);
    private static readonly Color UnderlineColor = new Color(1f, 0.3f, 0.85f, 0.9f);
    private static readonly Color PipOffColor = new Color(1f, 1f, 1f, 0.18f);
    private static readonly Color PipOnColor = new Color(0.3f, 0.95f, 1f, 1f);

    private const float PanelSkew = 0.35f;
    private const float AccentWidth = 8f;
    private const float UnderlineHeight = 3f;
    private const float PipHeight = 4f;
    private const float PipGap = 4f;
    private const float TextFontSize = 40f;

    [SerializeField]
    private TextMeshProUGUI _waveText;

    [SerializeField]
    [Tooltip("ウェーブが進んだときに縁を一瞬光らせる色。")]
    private Color _advanceFlashColor = Color.white;

    private readonly List<Image> _pips = new List<Image>();
    private RectTransform _pipRow;
    private Image _accent;
    private Image _underline;
    private bool _styled;
    private int _shownWave = -1;

    private void Awake()
    {
        if (_waveText == null)
        {
            Debug.LogError("[WavePanelView] _waveText が未設定です。", this);
        }
    }

    /// <summary>ウェーブパネルの表示／非表示を切り替える。</summary>
    public void SetVisible(bool visible)
    {
        gameObject.SetActive(visible);
    }

    /// <summary>
    /// ウェーブ表示を更新する。
    /// </summary>
    /// <param name="waveIndex">0始まりの現在ウェーブインデックス。</param>
    /// <param name="totalWaves">総ウェーブ数。</param>
    public void Refresh(int waveIndex, int totalWaves)
    {
        if (_waveText == null)
        {
            return;
        }

        // 非表示のまま Refresh されることがあるので、Awake ではなく初回の更新で組み立てる
        EnsureStyled();

        if (totalWaves <= 0)
        {
            _waveText.text = string.Format(Format, 0, 0);
            RefreshPips(0, 0);
            return;
        }

        int current = Mathf.Clamp(waveIndex + 1, 1, totalWaves);
        _waveText.text = string.Format(Format, current, totalWaves);
        RefreshPips(current, totalWaves);
        if (_shownWave >= 0 && current != _shownWave)
        {
            PlayAdvancePunch(current);
        }

        _shownWave = current;
    }

    private void EnsureStyled()
    {
        if (_styled)
        {
            return;
        }

        _styled = true;
        var panel = (RectTransform)transform;

        Image background = GetComponent<Image>();
        if (background != null)
        {
            background.color = PanelColor;
            if (GetComponent<UISkew>() == null)
            {
                gameObject.AddComponent<UISkew>().skewX = PanelSkew;
            }
        }

        _accent = CreateImage("Accent", panel, AccentColor);
        RectTransform accentRect = _accent.rectTransform;
        accentRect.anchorMin = new Vector2(0f, 0f);
        accentRect.anchorMax = new Vector2(0f, 1f);
        accentRect.pivot = new Vector2(0f, 0.5f);
        accentRect.anchoredPosition = Vector2.zero;
        accentRect.sizeDelta = new Vector2(AccentWidth, 0f);

        _underline = CreateImage("Underline", panel, UnderlineColor);
        RectTransform underlineRect = _underline.rectTransform;
        underlineRect.anchorMin = new Vector2(0f, 0f);
        underlineRect.anchorMax = new Vector2(1f, 0f);
        underlineRect.pivot = new Vector2(0.5f, 1f);
        underlineRect.anchoredPosition = Vector2.zero;
        underlineRect.sizeDelta = new Vector2(0f, UnderlineHeight);

        // 縁は文字より奥に描く
        _underline.transform.SetAsFirstSibling();
        _accent.transform.SetAsFirstSibling();

        // 進行マスは板のすぐ下に、ウェーブ数ぶん並べる
        _pipRow = new GameObject("WavePips", typeof(RectTransform)).GetComponent<RectTransform>();
        _pipRow.SetParent(panel, false);
        _pipRow.anchorMin = new Vector2(0f, 0f);
        _pipRow.anchorMax = new Vector2(1f, 0f);
        _pipRow.pivot = new Vector2(0.5f, 1f);
        float pipTop = -(UnderlineHeight + PipGap);
        _pipRow.offsetMin = new Vector2(AccentWidth + 12f, pipTop - PipHeight);
        _pipRow.offsetMax = new Vector2(-16f, pipTop);

        // 文字は板いっぱいに広げて中央揃え（以前は右にずれていた）
        RectTransform textRect = _waveText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.pivot = new Vector2(0.5f, 0.5f);
        textRect.offsetMin = new Vector2(AccentWidth + 4f, 0f);
        textRect.offsetMax = Vector2.zero;
        _waveText.alignment = TextAlignmentOptions.Center;
        _waveText.richText = true;
        _waveText.fontStyle = FontStyles.Bold | FontStyles.Italic;
        _waveText.fontSize = TextFontSize;
        _waveText.enableAutoSizing = false;
        _waveText.characterSpacing = 4f;
        _waveText.color = Color.white;
        _waveText.textWrappingMode = TextWrappingModes.NoWrap;
        _waveText.overflowMode = TextOverflowModes.Overflow;
        _waveText.raycastTarget = false;
    }

    private void RefreshPips(int current, int total)
    {
        while (_pips.Count < total)
        {
            _pips.Add(CreateImage("Pip", _pipRow, PipOffColor));
        }

        float rowWidth = _pipRow.rect.width;
        float pipWidth = total > 0 ? (rowWidth - PipGap * (total - 1)) / total : 0f;
        for (int i = 0; i < _pips.Count; i++)
        {
            Image pip = _pips[i];
            bool used = i < total;
            pip.gameObject.SetActive(used);
            if (!used)
            {
                continue;
            }

            RectTransform rect = pip.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(i * (pipWidth + PipGap), 0f);
            rect.sizeDelta = new Vector2(pipWidth, PipHeight);
            pip.DOKill();
            pip.color = i < current ? PipOnColor : PipOffColor;
        }
    }

    private void PlayAdvancePunch(int current)
    {
        RectTransform textRect = _waveText.rectTransform;
        textRect.DOKill(true);
        textRect.localScale = Vector3.one;
        textRect.DOPunchScale(Vector3.one * 0.3f, 0.45f, 6, 0.6f).SetLink(gameObject);

        FlashGraphic(_accent, AccentColor);
        FlashGraphic(_underline, UnderlineColor);

        int newest = current - 1;
        if (newest >= 0 && newest < _pips.Count)
        {
            Image pip = _pips[newest];
            pip.color = _advanceFlashColor;
            pip.DOColor(PipOnColor, 0.5f).SetEase(Ease.InQuad).SetLink(gameObject);
        }
    }

    private void FlashGraphic(Graphic graphic, Color restColor)
    {
        if (graphic == null)
        {
            return;
        }

        graphic.DOKill();
        graphic.color = _advanceFlashColor;
        graphic.DOColor(restColor, 0.5f).SetEase(Ease.InQuad).SetLink(gameObject);
    }

    private static Image CreateImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Image image = go.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }
}
