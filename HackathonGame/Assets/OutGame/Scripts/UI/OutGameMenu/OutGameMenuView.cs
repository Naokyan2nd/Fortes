using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// アウトゲーム（Home）のメニュー：右上のメニューボタンと、Home のポップアップと同じ白枠カードのメニュー本体。
/// </summary>
public sealed class OutGameMenuView : MonoBehaviour
{
    [SerializeField]
    private Button _menuButton;

    [SerializeField]
    private CanvasGroup _menuButtonCanvasGroup;

    [SerializeField]
    [Range(0f, 1f)]
    private float _menuButtonDisabledAlpha = 0.35f;

    [Header("Menu")]
    [SerializeField]
    private GameObject _menuRoot;

    [SerializeField]
    private CanvasGroup _menuCanvasGroup;

    [SerializeField]
    private RectTransform _card;

    [SerializeField]
    private Button _closeButton;

    [SerializeField]
    private PopupDismissArea _dismissArea;

    [SerializeField]
    private Button _toTitleButton;

    [SerializeField]
    private Button _creditsButton;

    [Header("Credits")]
    [SerializeField]
    private GameObject _creditsRoot;

    [SerializeField]
    private CanvasGroup _creditsCanvasGroup;

    [SerializeField]
    private RectTransform _creditsCard;

    [SerializeField]
    private Button _creditsCloseButton;

    [SerializeField]
    private PopupDismissArea _creditsDismissArea;

    [SerializeField]
    private ScrollRect _creditsScroll;

    [SerializeField]
    private TextMeshProUGUI _creditsText;

    [SerializeField]
    [Tooltip("クレジット本文（TMP のリッチテキスト可）。")]
    private TextAsset _creditsSource;

    [SerializeField]
    [Tooltip("クレジットのカードの左上にある隠しタップ領域の大きさ（px）。")]
    private Vector2 _creditsSecretCornerPixels = new Vector2(200f, 200f);

    [Header("Volume")]
    [SerializeField]
    private Slider _masterSlider;

    [SerializeField]
    private Slider _bgmSlider;

    [SerializeField]
    private Slider _seSlider;

    [SerializeField]
    private TextMeshProUGUI _masterValueText;

    [SerializeField]
    private TextMeshProUGUI _bgmValueText;

    [SerializeField]
    private TextMeshProUGUI _seValueText;

    [Header("Animation")]
    [SerializeField]
    private float _showDuration = 0.18f;

    [SerializeField]
    private float _hideDuration = 0.12f;

    [SerializeField]
    private float _showStartScale = 0.9f;

    private static OutGameMenuView s_instance;

    /// <summary>
    /// メニューかクレジットが開いているか。開いている間は後ろの CD・レコの音量つまみ・ボタンを操作できないようにする
    /// （CD とつまみは UI のタップではなく指の位置を直接見ているので、手前の暗幕だけでは止まらない）。
    /// </summary>
    public static bool IsAnyPanelOpen =>
        (s_instance != null
            && ((s_instance._menuRoot != null && s_instance._menuRoot.activeSelf)
                || (s_instance._creditsRoot != null && s_instance._creditsRoot.activeSelf)));

    public Observable<Unit> OnMenuClicked => _menuButton.OnClickAsObservable();

    public Observable<Unit> OnCloseClicked => Observable.Merge(_closeButton.OnClickAsObservable(), _dismissArea.OnClicked);

    public Observable<Unit> OnToTitleClicked => _toTitleButton.OnClickAsObservable();

    public Observable<Unit> OnCreditsClicked => _creditsButton.OnClickAsObservable();

    /// <summary>クレジットのカードの左上の隅（隠し領域）がタップされた。</summary>
    public Observable<Unit> OnCreditsSecretCornerTapped => _creditsSecretCornerTapped;

    private readonly Subject<Unit> _creditsSecretCornerTapped = new Subject<Unit>();

    public Observable<Unit> OnCreditsCloseClicked =>
        Observable.Merge(_creditsCloseButton.OnClickAsObservable(), _creditsDismissArea.OnClicked);

    public Observable<float> OnMasterVolumeChanged => _masterSlider.OnValueChangedAsObservable().Skip(1);

    public Observable<float> OnBgmVolumeChanged => _bgmSlider.OnValueChangedAsObservable().Skip(1);

    public Observable<float> OnSeVolumeChanged => _seSlider.OnValueChangedAsObservable().Skip(1);

    private void Awake()
    {
        s_instance = this;
        if (_menuButton == null || _menuRoot == null || _menuCanvasGroup == null || _card == null)
        {
            Debug.LogError("[OutGameMenuView] メニューボタン / メニュー本体の参照が不足しています。", this);
        }

        if (_closeButton == null || _dismissArea == null || _toTitleButton == null)
        {
            Debug.LogError("[OutGameMenuView] 閉じる / タイトルへ戻るの参照が不足しています。", this);
        }

        if (_masterSlider == null || _bgmSlider == null || _seSlider == null
            || _masterValueText == null || _bgmValueText == null || _seValueText == null)
        {
            Debug.LogError("[OutGameMenuView] 音量スライダー / 表示テキストの参照が不足しています。", this);
        }

        if (_creditsButton == null || _creditsRoot == null || _creditsCanvasGroup == null || _creditsCard == null
            || _creditsCloseButton == null || _creditsDismissArea == null || _creditsScroll == null || _creditsText == null)
        {
            Debug.LogError("[OutGameMenuView] クレジット画面の参照が不足しています。", this);
        }

        if (_menuRoot != null)
        {
            _menuRoot.SetActive(false);
        }

        if (_creditsRoot != null)
        {
            if (_creditsCard != null)
            {
                BuildCreditsSecretCorner();
            }

            _creditsRoot.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (s_instance == this)
        {
            s_instance = null;
        }

        DOTween.Kill(this);
        _creditsSecretCornerTapped.Dispose();
    }

    // クレジットのカードの左上に見えないタップ領域を置く（カードの中身より手前。ここを押してもクレジットは閉じない）
    private void BuildCreditsSecretCorner()
    {
        var go = new GameObject("SecretCorner", typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(_creditsCard, false);
        rect.SetAsLastSibling();
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = _creditsSecretCornerPixels;
        Image image = go.AddComponent<Image>();
        image.color = new Color(0f, 0f, 0f, 0f);
        image.raycastTarget = true;
        go.AddComponent<OutGameMenuSecretCornerTap>().Bind(() => _creditsSecretCornerTapped.OnNext(Unit.Default));
    }

    /// <summary>
    /// 音量スライダーと表示値を、通知を発火させずに設定する。
    /// </summary>
    /// <param name="master">マスター（0〜1）。</param>
    /// <param name="bgm">BGM（0〜1）。</param>
    /// <param name="se">SE（0〜1）。</param>
    public void SetVolumes(float master, float bgm, float se)
    {
        _masterSlider.SetValueWithoutNotify(master);
        _bgmSlider.SetValueWithoutNotify(bgm);
        _seSlider.SetValueWithoutNotify(se);
        SetVolumeLabels(master, bgm, se);
    }

    /// <summary>
    /// 音量の数値表示（0〜100）を更新する。
    /// </summary>
    /// <param name="master">マスター（0〜1）。</param>
    /// <param name="bgm">BGM（0〜1）。</param>
    /// <param name="se">SE（0〜1）。</param>
    public void SetVolumeLabels(float master, float bgm, float se)
    {
        _masterValueText.text = Mathf.RoundToInt(master * 100f).ToString();
        _bgmValueText.text = Mathf.RoundToInt(bgm * 100f).ToString();
        _seValueText.text = Mathf.RoundToInt(se * 100f).ToString();
    }

    /// <summary>メニューを開く（フェード＋カードの拡大）。</summary>
    public void Show()
    {
        DOTween.Kill(this);
        _creditsRoot.SetActive(false);
        _menuRoot.SetActive(true);
        _menuCanvasGroup.alpha = 0f;
        _menuCanvasGroup.interactable = true;
        _menuCanvasGroup.blocksRaycasts = true;
        _card.localScale = Vector3.one * _showStartScale;
        _menuCanvasGroup.DOFade(1f, _showDuration).SetTarget(this);
        _card.DOScale(1f, _showDuration).SetEase(Ease.OutBack).SetTarget(this);
    }

    /// <summary>メニューを閉じる。</summary>
    public void Hide()
    {
        if (!_menuRoot.activeSelf)
        {
            return;
        }

        DOTween.Kill(this);
        _menuCanvasGroup.interactable = false;
        _menuCanvasGroup.blocksRaycasts = false;
        _menuCanvasGroup.DOFade(0f, _hideDuration).SetTarget(this).OnComplete(() => _menuRoot.SetActive(false));
    }

    /// <summary>
    /// メニューボタンを押せるかを切り替える（紹介・ポップアップ表示中は押せないよう半透明にする）。
    /// </summary>
    /// <param name="available">押せるなら true。</param>
    public void SetMenuButtonAvailable(bool available)
    {
        _menuButton.interactable = available;
        if (_menuButtonCanvasGroup != null)
        {
            _menuButtonCanvasGroup.alpha = available ? 1f : _menuButtonDisabledAlpha;
            _menuButtonCanvasGroup.blocksRaycasts = available;
        }
    }

    /// <summary>メニューボタンの表示／非表示を切り替える。</summary>
    /// <param name="visible">表示するなら true。</param>
    public void SetMenuButtonVisible(bool visible)
    {
        _menuButton.gameObject.SetActive(visible);
    }

    /// <summary>クレジットを先頭から表示する（メニューの上に重ねる）。</summary>
    public void ShowCredits()
    {
        if (_creditsSource != null)
        {
            _creditsText.text = _creditsSource.text;
        }

        _creditsScroll.verticalNormalizedPosition = 1f;
        _creditsRoot.SetActive(true);
        _creditsCanvasGroup.alpha = 0f;
        _creditsCanvasGroup.blocksRaycasts = true;
        _creditsCard.localScale = Vector3.one * _showStartScale;
        _creditsCanvasGroup.DOFade(1f, _showDuration).SetTarget(this);
        _creditsCard.DOScale(1f, _showDuration).SetEase(Ease.OutBack).SetTarget(this);
    }

    /// <summary>クレジットを閉じてメニューに戻る。</summary>
    public void HideCredits()
    {
        if (!_creditsRoot.activeSelf)
        {
            return;
        }

        _creditsCanvasGroup.blocksRaycasts = false;
        _creditsCanvasGroup.DOFade(0f, _hideDuration).SetTarget(this).OnComplete(() => _creditsRoot.SetActive(false));
    }

    /// <summary>シーン遷移中の多重操作を防ぐ。</summary>
    public void SetInteractable(bool interactable)
    {
        _menuCanvasGroup.interactable = interactable;
        _menuButton.interactable = interactable;
    }
}

/// <summary>クレジット画面の左上の隠しタップ領域。タップを View へ伝えるだけ。</summary>
sealed class OutGameMenuSecretCornerTap : MonoBehaviour, IPointerClickHandler
{
    System.Action _onTapped;

    public void Bind(System.Action onTapped)
    {
        _onTapped = onTapped;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        _onTapped?.Invoke();
    }
}
