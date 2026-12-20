using System;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// インゲームのポーズボタンとポーズメニュー（音量設定・再開・バトル離脱）の表示と入力通知。
/// Time.timeScale = 0 の間に動くため、演出はすべて unscaled time で再生する。
/// </summary>
public sealed class PauseMenuView : MonoBehaviour
{
    private const string FadeTweenId = "PauseMenuFade";

    [Header("HUD")]
    [SerializeField]
    private Button _pauseButton;

    [SerializeField]
    private CanvasGroup _pauseButtonCanvasGroup;

    [SerializeField]
    [Range(0f, 1f)]
    private float _pauseButtonDisabledAlpha = 0.35f;

    [Header("Menu")]
    [SerializeField]
    private GameObject _menuRoot;

    [SerializeField]
    [Tooltip("_menuRoot に付いた CanvasGroup（フェードと操作可否に使う）。")]
    private CanvasGroup _menuCanvasGroup;

    [SerializeField]
    private Button _resumeButton;

    [SerializeField]
    private Button _quitButton;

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

    [Header("Quit Confirm")]
    [SerializeField]
    private GameObject _quitConfirmRoot;

    [SerializeField]
    private Button _quitConfirmYesButton;

    [SerializeField]
    private Button _quitConfirmNoButton;

    [Header("Animation")]
    [SerializeField]
    private float _fadeSeconds = 0.15f;

    private readonly Subject<Unit> _escapePressed = new Subject<Unit>();

    /// <summary>HUD のポーズボタン押下。</summary>
    public Observable<Unit> OnPauseClicked => _pauseButton.OnClickAsObservable();

    /// <summary>「つづける」押下。</summary>
    public Observable<Unit> OnResumeClicked => _resumeButton.OnClickAsObservable();

    /// <summary>「バトルをやめる」押下（確認ダイアログを開く前）。</summary>
    public Observable<Unit> OnQuitClicked => _quitButton.OnClickAsObservable();

    /// <summary>離脱確認で「はい」。</summary>
    public Observable<Unit> OnQuitConfirmed => _quitConfirmYesButton.OnClickAsObservable();

    /// <summary>離脱確認で「いいえ」。</summary>
    public Observable<Unit> OnQuitCancelled => _quitConfirmNoButton.OnClickAsObservable();

    /// <summary>キーボード Esc（エディタ / 外部キーボード用のトグル）。</summary>
    public Observable<Unit> OnEscapePressed => _escapePressed;

    public Observable<float> OnMasterVolumeChanged => _masterSlider.OnValueChangedAsObservable().Skip(1);

    public Observable<float> OnBgmVolumeChanged => _bgmSlider.OnValueChangedAsObservable().Skip(1);

    public Observable<float> OnSeVolumeChanged => _seSlider.OnValueChangedAsObservable().Skip(1);

    private void Awake()
    {
        if (_pauseButton == null)
        {
            Debug.LogError("[PauseMenuView] _pauseButton が未設定です。", this);
        }

        if (_menuRoot == null || _menuCanvasGroup == null || _resumeButton == null || _quitButton == null)
        {
            Debug.LogError("[PauseMenuView] メニューの参照（_menuRoot / _menuCanvasGroup / _resumeButton / _quitButton）が不足しています。", this);
        }

        if (_masterSlider == null || _bgmSlider == null || _seSlider == null)
        {
            Debug.LogError("[PauseMenuView] 音量スライダーの参照が不足しています。", this);
        }

        if (_masterValueText == null || _bgmValueText == null || _seValueText == null)
        {
            Debug.LogError("[PauseMenuView] 音量表示テキストの参照が不足しています。", this);
        }

        if (_quitConfirmRoot == null || _quitConfirmYesButton == null || _quitConfirmNoButton == null)
        {
            Debug.LogError("[PauseMenuView] 離脱確認ダイアログの参照が不足しています。", this);
        }

        HideImmediate();
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            _escapePressed.OnNext(Unit.Default);
        }
    }

    private void OnDestroy()
    {
        DOTween.Kill(FadeTweenId);
        _escapePressed.Dispose();
    }

    /// <summary>
    /// HUD のポーズボタンを押せるかを切り替える（押せない間は半透明）。
    /// </summary>
    /// <param name="interactable">押せるなら true。</param>
    public void SetPauseButtonInteractable(bool interactable)
    {
        if (_pauseButton != null)
        {
            _pauseButton.interactable = interactable;
        }

        if (_pauseButtonCanvasGroup != null)
        {
            _pauseButtonCanvasGroup.alpha = interactable ? 1f : _pauseButtonDisabledAlpha;
        }
    }

    /// <summary>
    /// 「バトルをやめる」ボタンの表示を切り替える。
    /// </summary>
    /// <param name="visible">表示するなら true。</param>
    public void SetQuitButtonVisible(bool visible)
    {
        if (_quitButton != null)
        {
            _quitButton.gameObject.SetActive(visible);
        }
    }

    /// <summary>
    /// 音量スライダーと表示値を、通知を発火させずに設定する。
    /// </summary>
    /// <param name="master">マスター（0〜1）。</param>
    /// <param name="bgm">BGM（0〜1）。</param>
    /// <param name="se">SE（0〜1）。</param>
    public void SetVolumes(float master, float bgm, float se)
    {
        _masterSlider?.SetValueWithoutNotify(master);
        _bgmSlider?.SetValueWithoutNotify(bgm);
        _seSlider?.SetValueWithoutNotify(se);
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
        SetPercentText(_masterValueText, master);
        SetPercentText(_bgmValueText, bgm);
        SetPercentText(_seValueText, se);
    }

    /// <summary>メニューをフェードインで表示する。</summary>
    public void ShowMenu()
    {
        SetQuitConfirmVisible(false);
        SetMenuInteractable(true);
        _menuRoot?.SetActive(true);
        PlayFade(1f, null);
    }

    /// <summary>メニューをフェードアウトで閉じる。</summary>
    public void HideMenu()
    {
        SetMenuInteractable(false);
        PlayFade(0f, () => _menuRoot?.SetActive(false));
    }

    /// <summary>
    /// 離脱確認ダイアログの表示を切り替える。
    /// </summary>
    /// <param name="visible">表示するなら true。</param>
    public void SetQuitConfirmVisible(bool visible)
    {
        _quitConfirmRoot?.SetActive(visible);
    }

    /// <summary>
    /// メニュー内の全ボタン・スライダーの操作可否を切り替える（シーン遷移中の多重押し防止）。
    /// </summary>
    /// <param name="interactable">操作可能なら true。</param>
    public void SetMenuInteractable(bool interactable)
    {
        if (_menuCanvasGroup != null)
        {
            _menuCanvasGroup.interactable = interactable;
            _menuCanvasGroup.blocksRaycasts = interactable;
        }
    }

    private void HideImmediate()
    {
        DOTween.Kill(FadeTweenId);
        if (_menuCanvasGroup != null)
        {
            _menuCanvasGroup.alpha = 0f;
        }

        SetMenuInteractable(false);
        SetQuitConfirmVisible(false);
        _menuRoot?.SetActive(false);
    }

    private void PlayFade(float endAlpha, Action onComplete)
    {
        DOTween.Kill(FadeTweenId);
        if (_menuCanvasGroup == null)
        {
            onComplete?.Invoke();
            return;
        }

        _menuCanvasGroup
            .DOFade(endAlpha, _fadeSeconds)
            .SetId(FadeTweenId)
            .SetUpdate(true)
            .OnComplete(() => onComplete?.Invoke());
    }

    private static void SetPercentText(TextMeshProUGUI text, float volume)
    {
        if (text != null)
        {
            text.text = Mathf.RoundToInt(volume * 100f).ToString();
        }
    }
}
