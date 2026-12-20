using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 図鑑のノイズ 1 枚分のカード（合成所のアイテムカードと同じ見た目・フォーカス演出）。
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public sealed class NoiseBookCardView : MonoBehaviour
{
    private const string FocusTweenId = "NoiseBookCardFocus";

    [SerializeField]
    private Button _button;

    [SerializeField]
    private RectTransform _scaleRoot;

    [SerializeField]
    private Image _frameImage;

    [SerializeField]
    private Image _portraitImage;

    [SerializeField]
    private TextMeshProUGUI _nameText;

    [SerializeField]
    private TextMeshProUGUI _rarityText;

    [SerializeField]
    private TextMeshProUGUI _statusText;

    [SerializeField]
    private GameObject _selectedFrame;

    [Header("Focus（合成所の CraftPanelSlotFocus と同じ値）")]
    [SerializeField]
    private float _focusedScale = 1.15f;

    [SerializeField]
    [Range(0.1f, 1f)]
    private float _unfocusedBrightness = 0.45f;

    [SerializeField]
    private float _focusDuration = 0.2f;

    [Header("Silhouette")]
    [SerializeField]
    private Color _silhouetteColor = new Color(0.04f, 0.04f, 0.07f, 1f);

    private Graphic[] _dimTargets;
    private Color[] _restColors;
    private CanvasGroup _canvasGroup;

    /// <summary>カードのタップ。</summary>
    public Observable<Unit> OnClicked => _button.OnClickAsObservable();

    /// <summary>入場演出用。</summary>
    public CanvasGroup CanvasGroup => _canvasGroup;

    private void Awake()
    {
        _canvasGroup = GetComponent<CanvasGroup>();
        if (_button == null || _scaleRoot == null || _frameImage == null || _portraitImage == null)
        {
            Debug.LogError("[NoiseBookCardView] Button / ScaleRoot / Frame / Portrait の参照が不足しています。", this);
        }

        if (_nameText == null || _rarityText == null || _statusText == null || _selectedFrame == null)
        {
            Debug.LogError("[NoiseBookCardView] テキストまたは選択枠の参照が不足しています。", this);
        }
    }

    private void OnDestroy()
    {
        DOTween.Kill(this);
    }

    /// <summary>
    /// カードの表示内容を設定する。
    /// </summary>
    /// <param name="frame">レア度枠（未発見時は ? 入りの枠）。</param>
    /// <param name="portrait">立ち絵。未発見時は null。</param>
    /// <param name="silhouette">立ち絵を黒塗りにするか（未撃破）。</param>
    /// <param name="displayName">名前。</param>
    /// <param name="rarityLabel">レア度表記。</param>
    /// <param name="rarityColor">レア度表記の色。</param>
    /// <param name="status">撃破数などの状態表記。</param>
    public void Bind(
        Sprite frame,
        Sprite portrait,
        bool silhouette,
        string displayName,
        string rarityLabel,
        Color rarityColor,
        string status)
    {
        _frameImage.sprite = frame;
        _portraitImage.sprite = portrait;
        _portraitImage.enabled = portrait != null;
        _portraitImage.color = silhouette ? _silhouetteColor : Color.white;
        _nameText.text = displayName;
        _rarityText.text = rarityLabel;
        _rarityText.color = rarityColor;
        _statusText.text = status;
        CacheRestColors();
    }

    /// <summary>
    /// フォーカス状態を反映する（選択中は拡大＋白枠、他は暗くする）。
    /// </summary>
    /// <param name="focused">このカードが選択中か。</param>
    /// <param name="animate">アニメーションするか。</param>
    public void SetFocused(bool focused, bool animate)
    {
        if (_dimTargets == null)
        {
            CacheRestColors();
        }

        _selectedFrame.SetActive(focused);
        float scale = focused ? _focusedScale : 1f;
        float brightness = focused ? 1f : _unfocusedBrightness;
        DOTween.Kill(this);

        if (!animate)
        {
            _scaleRoot.localScale = Vector3.one * scale;
            ApplyBrightness(brightness);
            return;
        }

        _scaleRoot.DOScale(scale, _focusDuration).SetEase(Ease.OutCubic).SetId(FocusTweenId).SetTarget(this);
        for (int i = 0; i < _dimTargets.Length; i++)
        {
            Graphic graphic = _dimTargets[i];
            graphic.DOColor(ScaleRgb(_restColors[i], brightness), _focusDuration).SetEase(Ease.OutCubic).SetTarget(this);
        }
    }

    private void CacheRestColors()
    {
        // 選択枠は常に白のまま見せるため減光対象から外す
        Graphic[] graphics = _scaleRoot.GetComponentsInChildren<Graphic>(true);
        int count = 0;
        for (int i = 0; i < graphics.Length; i++)
        {
            if (!graphics[i].transform.IsChildOf(_selectedFrame.transform))
            {
                graphics[count++] = graphics[i];
            }
        }

        _dimTargets = new Graphic[count];
        _restColors = new Color[count];
        for (int i = 0; i < count; i++)
        {
            _dimTargets[i] = graphics[i];
            _restColors[i] = graphics[i].color;
        }
    }

    private void ApplyBrightness(float brightness)
    {
        for (int i = 0; i < _dimTargets.Length; i++)
        {
            _dimTargets[i].color = ScaleRgb(_restColors[i], brightness);
        }
    }

    private static Color ScaleRgb(Color color, float brightness)
    {
        return new Color(color.r * brightness, color.g * brightness, color.b * brightness, color.a);
    }
}
