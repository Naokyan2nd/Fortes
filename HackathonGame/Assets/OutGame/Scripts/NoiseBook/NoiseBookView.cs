using System.Collections.Generic;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ノイズ図鑑画面の表示（合成所と同じヘッダー・戻るボタン・カード並び）。
/// </summary>
public sealed class NoiseBookView : MonoBehaviour
{
    private const string UnknownName = "？？？";
    private const float RowHeightScale = 1.22f;

    [SerializeField]
    private Button _backButton;

    [SerializeField]
    private NoiseBookCardView[] _cards;

    [SerializeField]
    private TextMeshProUGUI _progressText;

    [Header("Detail")]
    [SerializeField]
    private TextMeshProUGUI _detailNameText;

    [SerializeField]
    private TextMeshProUGUI _detailDescriptionText;

    [SerializeField]
    private TextMeshProUGUI _detailStatsText;

    [Header("Rarity Frames（スキャン画面のレア度枠）")]
    [SerializeField]
    private Sprite _normalFrame;

    [SerializeField]
    private Sprite _rareFrame;

    [SerializeField]
    private Sprite _superRareFrame;

    [SerializeField]
    private Sprite _normalUnknownFrame;

    [SerializeField]
    private Sprite _rareUnknownFrame;

    [SerializeField]
    private Sprite _superRareUnknownFrame;

    [Header("Rarity Label Colors")]
    [SerializeField]
    private Color _normalColor = new Color(0.82f, 0.82f, 0.86f, 1f);

    [SerializeField]
    private Color _rareColor = new Color(1f, 0.49f, 0.98f, 1f);

    [SerializeField]
    private Color _superRareColor = new Color(1f, 0.8f, 0.35f, 1f);

    [Header("Entry Animation")]
    [SerializeField]
    private float _cardEntryOffsetY = -80f;

    [SerializeField]
    private float _cardEntryDuration = 0.35f;

    [SerializeField]
    private float _cardEntryStagger = 0.06f;

    private ScrollRect _cardScroll;
    private RectTransform _cardContent;
    private int _columns;
    private float _rowSpacing;

    /// <summary>戻るボタン（スライドイン演出の対象）。</summary>
    public Button BackButton => _backButton;

    public Observable<Unit> OnBackClicked => _backButton.OnClickAsObservable();

    public int CardCount => _cards != null ? _cards.Length : 0;

    private void Awake()
    {
        if (_backButton == null || _cards == null || _cards.Length == 0 || _progressText == null)
        {
            Debug.LogError("[NoiseBookView] 戻るボタン / カード / 進捗テキストの参照が不足しています。", this);
        }

        if (_detailNameText == null || _detailDescriptionText == null || _detailStatsText == null)
        {
            Debug.LogError("[NoiseBookView] 詳細表示テキストの参照が不足しています。", this);
        }

        if (_normalFrame == null || _rareFrame == null || _superRareFrame == null
            || _normalUnknownFrame == null || _rareUnknownFrame == null || _superRareUnknownFrame == null)
        {
            Debug.LogError("[NoiseBookView] レア度枠スプライトが不足しています。", this);
        }
    }

    private void OnDestroy()
    {
        DOTween.Kill(this);
    }

    /// <summary>
    /// カードのタップ（インデックス付き）。
    /// </summary>
    /// <returns>タップされたカードのインデックス。</returns>
    public Observable<int> OnCardClicked()
    {
        List<Observable<int>> streams = new List<Observable<int>>();
        for (int i = 0; i < _cards.Length; i++)
        {
            int index = i;
            streams.Add(_cards[i].OnClicked.Select(_ => index));
        }

        return Observable.Merge(streams);
    }

    /// <summary>
    /// カードが足りなければ最後のカードを複製して増やし、シーンの 1 列の並び（列数・間隔）のまま下の段へ折り返す。
    /// 見えるのは 1 段分で、下の段は縦スクロールで見る。
    /// </summary>
    /// <param name="count">必要なカードの枚数。</param>
    public void EnsureCardCount(int count)
    {
        if (_cards == null || _cards.Length == 0 || count <= _cards.Length)
        {
            return;
        }

        var first = (RectTransform)_cards[0].transform;
        var last = (RectTransform)_cards[_cards.Length - 1].transform;
        int columns = _cards.Length;
        float spacingX = columns > 1
            ? (last.anchoredPosition.x - first.anchoredPosition.x) / (columns - 1)
            : last.sizeDelta.x * 1.4f;
        Vector2 rowCenter = new Vector2((first.anchoredPosition.x + last.anchoredPosition.x) * 0.5f, first.anchoredPosition.y);
        Vector2 cardSize = first.sizeDelta;
        // 選択中のカードは拡大するので、その分も 1 段の高さに含める
        _rowSpacing = cardSize.y * RowHeightScale;

        var cards = new List<NoiseBookCardView>(_cards);
        while (cards.Count < count)
        {
            NoiseBookCardView extra = Instantiate(_cards[_cards.Length - 1], last.parent, false);
            extra.name = $"Card{cards.Count + 1:00}";
            cards.Add(extra);
        }

        _cards = cards.ToArray();
        int rows = Mathf.CeilToInt(_cards.Length / (float)columns);
        Vector2 viewportSize = new Vector2(spacingX * columns, _rowSpacing);
        _cardContent = BuildCardScroll(first.parent, rowCenter, viewportSize, rows * _rowSpacing);
        _columns = columns;

        float startX = -spacingX * (columns - 1) * 0.5f;
        for (int i = 0; i < _cards.Length; i++)
        {
            var rect = (RectTransform)_cards[i].transform;
            rect.SetParent(_cardContent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(startX + spacingX * (i % columns), -_rowSpacing * (i / columns + 0.5f));
            rect.localScale = Vector3.one;
        }
    }

    // カードの並びを入れる縦スクロール（1 段分だけ見せ、はみ出した段は切り抜く）
    private RectTransform BuildCardScroll(Transform parent, Vector2 center, Vector2 viewportSize, float contentHeight)
    {
        var viewport = new GameObject("CardScroll", typeof(RectTransform), typeof(RectMask2D), typeof(Image), typeof(ScrollRect));
        var viewportRect = (RectTransform)viewport.transform;
        viewportRect.SetParent(parent, false);
        viewportRect.SetSiblingIndex(_cards[0].transform.GetSiblingIndex());
        viewportRect.anchorMin = viewportRect.anchorMax = new Vector2(0.5f, 0.5f);
        viewportRect.pivot = new Vector2(0.5f, 0.5f);
        viewportRect.anchoredPosition = center;
        viewportRect.sizeDelta = viewportSize;
        // カードの隙間をドラッグしてもスクロールできるよう、透明な面で受ける
        viewport.GetComponent<Image>().color = Color.clear;

        var content = new GameObject("Content", typeof(RectTransform));
        var contentRect = (RectTransform)content.transform;
        contentRect.SetParent(viewportRect, false);
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(0f, contentHeight);

        _cardScroll = viewport.GetComponent<ScrollRect>();
        _cardScroll.viewport = viewportRect;
        _cardScroll.content = contentRect;
        _cardScroll.horizontal = false;
        _cardScroll.vertical = true;
        _cardScroll.movementType = ScrollRect.MovementType.Elastic;
        _cardScroll.scrollSensitivity = 40f;
        return contentRect;
    }

    // 選択したカードの段が見えるようにスクロールする
    private void ScrollToCard(int index, bool animate)
    {
        if (_cardScroll == null || _columns <= 0)
        {
            return;
        }

        _cardScroll.StopMovement();
        float maxY = Mathf.Max(0f, _cardContent.rect.height - _cardScroll.viewport.rect.height);
        float targetY = Mathf.Clamp(_rowSpacing * (index / _columns), 0f, maxY);
        _cardContent.DOKill();
        if (animate)
        {
            _cardContent.DOAnchorPosY(targetY, 0.25f).SetEase(Ease.OutCubic);
        }
        else
        {
            _cardContent.anchoredPosition = new Vector2(_cardContent.anchoredPosition.x, targetY);
        }
    }

    /// <summary>
    /// 図鑑の項目をカードに反映する。カードより項目が少ない場合、余りのカードは隠す。
    /// </summary>
    /// <param name="entries">図鑑の項目。</param>
    public void ShowEntries(IReadOnlyList<NoiseBookEntry> entries)
    {
        for (int i = 0; i < _cards.Length; i++)
        {
            NoiseBookCardView card = _cards[i];
            bool hasEntry = i < entries.Count;
            card.gameObject.SetActive(hasEntry);
            if (!hasEntry)
            {
                continue;
            }

            NoiseBookEntry entry = entries[i];
            NoiseBookCatalogSO.Entry data = entry.CatalogEntry;
            bool unknown = entry.State == NoiseBookEntryState.Unknown;
            card.Bind(
                ResolveFrame(data.Rarity, unknown),
                unknown ? null : data.Portrait,
                entry.State == NoiseBookEntryState.Encountered,
                unknown ? UnknownName : data.DisplayName,
                ResolveRarityLabel(data.Rarity),
                ResolveRarityColor(data.Rarity),
                ResolveStatus(entry));
        }
    }

    /// <summary>
    /// 収集状況（ヘッダー右）を表示する。
    /// </summary>
    /// <param name="discovered">遭遇済みの種類数。</param>
    /// <param name="defeated">撃破済みの種類数。</param>
    /// <param name="total">図鑑の総数。</param>
    public void SetProgress(int discovered, int defeated, int total)
    {
        _progressText.text = $"発見 {discovered}/{total}　撃破 {defeated}/{total}";
    }

    /// <summary>
    /// 選択中のカードを強調する。
    /// </summary>
    /// <param name="selectedIndex">選択中インデックス。</param>
    /// <param name="animate">アニメーションするか。</param>
    public void SetSelected(int selectedIndex, bool animate)
    {
        for (int i = 0; i < _cards.Length; i++)
        {
            if (_cards[i].gameObject.activeSelf)
            {
                _cards[i].SetFocused(i == selectedIndex, animate);
            }
        }

        ScrollToCard(selectedIndex, animate);
    }

    /// <summary>
    /// 下部の詳細欄に選択中ノイズの情報を出す（未発見・未撃破は情報を伏せる）。
    /// </summary>
    /// <param name="entry">選択中の項目。</param>
    public void ShowDetail(NoiseBookEntry entry)
    {
        NoiseBookCatalogSO.Entry data = entry.CatalogEntry;
        switch (entry.State)
        {
            case NoiseBookEntryState.Unknown:
                _detailNameText.text = UnknownName;
                _detailDescriptionText.text = "まだ出会っていないノイズ。ステージで探してみよう。";
                _detailStatsText.text = string.Empty;
                break;
            case NoiseBookEntryState.Encountered:
                _detailNameText.text = data.DisplayName;
                _detailDescriptionText.text = "まだ浄化していないノイズ。倒すと詳しい情報が記録される。";
                _detailStatsText.text = "HP ???\n攻撃力 ???";
                break;
            default:
                _detailNameText.text = data.DisplayName;
                _detailDescriptionText.text = data.Description;
                _detailStatsText.text = $"HP {data.Enemy.MaxHp}\n攻撃力 {data.Enemy.AttackPower}";
                break;
        }
    }

    /// <summary>カードを下から順にフェードインさせる入場演出。</summary>
    public void PlayEntryAnimation()
    {
        for (int i = 0; i < _cards.Length; i++)
        {
            NoiseBookCardView card = _cards[i];
            if (!card.gameObject.activeSelf)
            {
                continue;
            }

            RectTransform rect = (RectTransform)card.transform;
            Vector2 rest = rect.anchoredPosition;
            rect.anchoredPosition = rest + new Vector2(0f, _cardEntryOffsetY);
            card.CanvasGroup.alpha = 0f;
            float delay = _cardEntryStagger * i;
            rect.DOAnchorPos(rest, _cardEntryDuration).SetDelay(delay).SetEase(Ease.OutCubic).SetTarget(this);
            card.CanvasGroup.DOFade(1f, _cardEntryDuration).SetDelay(delay).SetTarget(this);
        }
    }

    private Sprite ResolveFrame(NoiseRarity rarity, bool unknown)
    {
        switch (rarity)
        {
            case NoiseRarity.SuperRare:
                return unknown ? _superRareUnknownFrame : _superRareFrame;
            case NoiseRarity.Rare:
                return unknown ? _rareUnknownFrame : _rareFrame;
            default:
                return unknown ? _normalUnknownFrame : _normalFrame;
        }
    }

    private static string ResolveRarityLabel(NoiseRarity rarity)
    {
        switch (rarity)
        {
            case NoiseRarity.SuperRare:
                return "[スーパーレアノイズ]";
            case NoiseRarity.Rare:
                return "[レアノイズ]";
            default:
                return "[ノーマルノイズ]";
        }
    }

    private Color ResolveRarityColor(NoiseRarity rarity)
    {
        switch (rarity)
        {
            case NoiseRarity.SuperRare:
                return _superRareColor;
            case NoiseRarity.Rare:
                return _rareColor;
            default:
                return _normalColor;
        }
    }

    private static string ResolveStatus(NoiseBookEntry entry)
    {
        switch (entry.State)
        {
            case NoiseBookEntryState.Unknown:
                return "未発見";
            case NoiseBookEntryState.Encountered:
                return "未撃破";
            default:
                return $"撃破数 {entry.DefeatCount}";
        }
    }
}
