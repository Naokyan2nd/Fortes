using R3;
using UnityEngine;

/// <summary>
/// アウトゲームメニューの Presenter：音量設定（GameAudioSettings）・クレジット・タイトルへ戻る。
/// </summary>
public sealed class OutGameMenuPresenter : MonoBehaviour
{
    [SerializeField]
    private OutGameMenuView _view;

    [SerializeField]
    [Tooltip("Home の紹介・今日の距離ポップアップ表示中はメニューを押せなくする（任意）。")]
    private HomeSceneManager _homeSceneManager;

    [SerializeField]
    [Min(0f)]
    [Tooltip("SE スライダー操作中に試聴音を鳴らす最短間隔（秒）。")]
    private float _sePreviewIntervalSeconds = 0.12f;

    private float _lastSePreviewTime = float.NegativeInfinity;
    private bool _isNavigating;

    private void Start()
    {
        if (_view == null)
        {
            Debug.LogError("[OutGameMenuPresenter] _view が未設定です。", this);
            return;
        }

        // Home 側が操作を受け付けない間（紹介・距離ポップアップ）はメニューボタンも無効
        Observable.EveryUpdate()
            .Select(_ => !IsHomeInputBlocked())
            .DistinctUntilChanged()
            .Subscribe(_view.SetMenuButtonAvailable)
            .AddTo(this);

        // 初回のレコとの会話中は背景以外を出さないので、メニューボタンも隠す
        Observable.EveryUpdate()
            .Select(_ => _homeSceneManager == null || !_homeSceneManager.IsHomeIntroDialoguePlaying)
            .DistinctUntilChanged()
            .Subscribe(_view.SetMenuButtonVisible)
            .AddTo(this);

        _view.OnMenuClicked.Subscribe(_ => Open()).AddTo(this);
        _view.OnCloseClicked.Subscribe(_ => Close()).AddTo(this);
        _view.OnToTitleClicked.Subscribe(_ => ReturnToTitle()).AddTo(this);
        _view.OnCreditsClicked.Subscribe(_ => _view.ShowCredits()).AddTo(this);
        _view.OnCreditsCloseClicked.Subscribe(_ => _view.HideCredits()).AddTo(this);
        // クレジット画面の左上の隅を連打すると、隠しの距離デバッグ画面へ
        _view.OnCreditsSecretCornerTapped.Subscribe(_ =>
        {
            if (_homeSceneManager != null)
            {
                _homeSceneManager.RegisterCreditsSecretCornerTap();
            }
        }).AddTo(this);

        // 音量（スライダー → 設定 → 表示値）
        _view.OnMasterVolumeChanged.Subscribe(GameAudioSettings.SetMasterVolume).AddTo(this);
        _view.OnBgmVolumeChanged.Subscribe(GameAudioSettings.SetBgmVolume).AddTo(this);
        _view.OnSeVolumeChanged.Subscribe(volume =>
        {
            GameAudioSettings.SetSeVolume(volume);
            TryPlaySePreview();
        }).AddTo(this);
        Observable.Merge(GameAudioSettings.MasterVolume, GameAudioSettings.BgmVolume, GameAudioSettings.SeVolume)
            .Subscribe(_ => _view.SetVolumeLabels(
                GameAudioSettings.MasterVolume.CurrentValue,
                GameAudioSettings.BgmVolume.CurrentValue,
                GameAudioSettings.SeVolume.CurrentValue))
            .AddTo(this);
    }

    private void OnDestroy()
    {
        GameAudioSettings.Save();
    }

    private void Open()
    {
        if (_isNavigating || IsHomeInputBlocked())
        {
            return;
        }

        _view.SetVolumes(
            GameAudioSettings.MasterVolume.CurrentValue,
            GameAudioSettings.BgmVolume.CurrentValue,
            GameAudioSettings.SeVolume.CurrentValue);
        _view.Show();
    }

    private void Close()
    {
        GameAudioSettings.Save();
        _view.Hide();
    }

    private void ReturnToTitle()
    {
        if (_isNavigating || SceneTransferManager.Instance == null)
        {
            return;
        }

        _isNavigating = true;
        _view.SetInteractable(false);
        GameAudioSettings.Save();
        SceneTransferManager.Instance.ClearHistory();
        SceneTransferManager.Instance.LoadNewScene(SceneNames.Title, saveToHistory: false);
    }

    private bool IsHomeInputBlocked()
    {
        return _homeSceneManager != null && _homeSceneManager.IsHomeInputBlocked;
    }

    private void TryPlaySePreview()
    {
        float now = Time.unscaledTime;
        if (now - _lastSePreviewTime < _sePreviewIntervalSeconds)
        {
            return;
        }

        _lastSePreviewTime = now;
        OutGameUiButtonClickSound.Play();
    }
}
