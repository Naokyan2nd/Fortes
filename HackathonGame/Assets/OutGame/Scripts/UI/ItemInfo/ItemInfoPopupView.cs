using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>アイコン画像から判定する見た目上のレア度（枠の色）。</summary>
public enum ItemInfoTier
{
    Normal,
    SuperRare,
    SuperSuperRare,
}

/// <summary>
/// 長押しで出すアイテム情報ポップアップ（衣装画面の左側アイテム詳細パネルと同じ素材・構成）。
/// </summary>
public sealed class ItemInfoPopupView : MonoBehaviour
{
    [SerializeField]
    private GameObject _root;

    [SerializeField]
    private CanvasGroup _canvasGroup;

    [SerializeField]
    private RectTransform _panel;

    [SerializeField]
    [Tooltip("全画面の透明な受け皿。どこかをタップしたら閉じる。")]
    private PopupDismissArea _dismissArea;

    [Header("Content")]
    [SerializeField]
    private Image _iconBackground;

    [SerializeField]
    private Image _icon;

    [SerializeField]
    private TextMeshProUGUI _nameText;

    [SerializeField]
    private TextMeshProUGUI _categoryText;

    [SerializeField]
    private GameObject _statsRow;

    [SerializeField]
    private TextMeshProUGUI _hpText;

    [SerializeField]
    private TextMeshProUGUI _attackText;

    [SerializeField]
    private TextMeshProUGUI _ownedText;

    [SerializeField]
    private TextMeshProUGUI _descriptionText;

    [Header("Icon Backgrounds（衣装画面のメインアイコン背景）")]
    [SerializeField]
    private Sprite _normalBackground;

    [SerializeField]
    private Sprite _superRareBackground;

    [SerializeField]
    private Sprite _superSuperRareBackground;

    [Header("Animation")]
    [SerializeField]
    private float _showDuration = 0.18f;

    [SerializeField]
    private float _hideDuration = 0.12f;

    [SerializeField]
    private float _showStartScale = 0.9f;

    /// <summary>画面タップ（閉じる要求）。</summary>
    public Observable<Unit> OnCloseClicked => _dismissArea != null ? _dismissArea.OnClicked : Observable.Empty<Unit>();

    private void Awake()
    {
        if (_root == null || _canvasGroup == null || _panel == null || _dismissArea == null)
        {
            Debug.LogError("[ItemInfoPopupView] Root / CanvasGroup / Panel / DismissArea の参照が不足しています。", this);
        }

        if (_iconBackground == null || _icon == null || _nameText == null || _categoryText == null
            || _statsRow == null || _hpText == null || _attackText == null || _ownedText == null || _descriptionText == null)
        {
            Debug.LogError("[ItemInfoPopupView] 表示要素の参照が不足しています。", this);
        }

        if (_normalBackground == null || _superRareBackground == null || _superSuperRareBackground == null)
        {
            Debug.LogError("[ItemInfoPopupView] アイコン背景スプライトが不足しています。", this);
        }

        if (_root != null)
        {
            _root.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        DOTween.Kill(this);
    }

    /// <summary>
    /// 装備アイテム（衣装・CD）の情報を表示する。
    /// </summary>
    /// <param name="icon">押されたアイコンの画像。</param>
    /// <param name="tier">枠の色。</param>
    /// <param name="itemName">名前。</param>
    /// <param name="category">種類・レア度の表記。</param>
    /// <param name="hpBonus">最大 HP ボーナス。</param>
    /// <param name="attackBonus">攻撃力ボーナス。</param>
    /// <param name="description">説明（空なら非表示）。</param>
    public void ShowEquipment(Sprite icon, ItemInfoTier tier, string itemName, string category, int hpBonus, int attackBonus, string description)
    {
        ApplyCommon(icon, tier, itemName, category, description);
        _statsRow.SetActive(true);
        _hpText.text = $"+{hpBonus}";
        _attackText.text = $"+{attackBonus}";
        _ownedText.gameObject.SetActive(false);
        Open();
    }

    /// <summary>
    /// 合成素材の情報を表示する。
    /// </summary>
    /// <param name="icon">押されたアイコンの画像。</param>
    /// <param name="tier">枠の色。</param>
    /// <param name="itemName">名前。</param>
    /// <param name="category">種類・レア度の表記。</param>
    /// <param name="ownedCount">所持数。</param>
    /// <param name="description">説明。</param>
    public void ShowMaterial(Sprite icon, ItemInfoTier tier, string itemName, string category, int ownedCount, string description)
    {
        ApplyCommon(icon, tier, itemName, category, description);
        _statsRow.SetActive(false);
        _ownedText.gameObject.SetActive(true);
        _ownedText.text = $"所持数　{ownedCount}";
        Open();
    }

    /// <summary>フェードアウトして閉じる。</summary>
    public void Hide()
    {
        if (!_root.activeSelf)
        {
            return;
        }

        DOTween.Kill(this);
        _canvasGroup.blocksRaycasts = false;
        _canvasGroup.DOFade(0f, _hideDuration).SetTarget(this).OnComplete(() => _root.SetActive(false));
    }

    private void ApplyCommon(Sprite icon, ItemInfoTier tier, string itemName, string category, string description)
    {
        _icon.sprite = icon;
        _icon.enabled = icon != null;
        _iconBackground.sprite = ResolveBackground(tier);
        _nameText.text = itemName;
        _categoryText.text = category;
        _descriptionText.text = description;
        _descriptionText.gameObject.SetActive(!string.IsNullOrEmpty(description));
    }

    private void Open()
    {
        DOTween.Kill(this);
        _root.SetActive(true);
        _canvasGroup.alpha = 0f;
        _canvasGroup.blocksRaycasts = true;
        _panel.localScale = Vector3.one * _showStartScale;
        _canvasGroup.DOFade(1f, _showDuration).SetTarget(this);
        _panel.DOScale(1f, _showDuration).SetEase(Ease.OutBack).SetTarget(this);
    }

    private Sprite ResolveBackground(ItemInfoTier tier)
    {
        switch (tier)
        {
            case ItemInfoTier.SuperSuperRare:
                return _superSuperRareBackground;
            case ItemInfoTier.SuperRare:
                return _superRareBackground;
            default:
                return _normalBackground;
        }
    }
}
