using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using R3;
using UnityEngine;

/// <summary>
/// ポーズメニューの Presenter。
/// コマンド選択待ち中だけポーズを許可し、Time.timeScale を止めてバトル入力をブロックする。
/// BGM は止めずに流し続ける（音量調整を聞きながら行えるように / QTE のループ同期を崩さないため）。
/// </summary>
public sealed class PauseMenuPresenter : MonoBehaviour
{
    [SerializeField]
    private InGameManager _inGameManager;

    [SerializeField]
    private PauseMenuView _view;

    [SerializeField]
    [Tooltip("「バトルをやめる」で戻るシーン。")]
    private string _quitSceneName = SceneNames.Stage;

    [SerializeField]
    [Min(0f)]
    private float _quitBgmFadeSeconds = 0.3f;

    [SerializeField]
    [Min(0f)]
    [Tooltip("SE スライダー操作中に試聴 SE を鳴らす最短間隔（実時間・秒）。")]
    private float _sePreviewIntervalSeconds = 0.12f;

    private bool _isPaused;
    private bool _isQuitting;
    private float _timeScaleBeforePause = 1f;
    private float _lastSePreviewTime = float.NegativeInfinity;

    private void Start()
    {
        if (_inGameManager == null)
        {
            Debug.LogError("[PauseMenuPresenter] _inGameManager が未設定です。", this);
            return;
        }

        if (_view == null)
        {
            Debug.LogError("[PauseMenuPresenter] _view が未設定です。", this);
            return;
        }

        // ポーズ可否 → HUD ボタンの押下可否
        _inGameManager.CanOpenPauseMenu
            .Subscribe(canOpen => _view.SetPauseButtonInteractable(canOpen))
            .AddTo(this);

        // メニュー操作
        _view.OnPauseClicked.Subscribe(_ => OpenPause()).AddTo(this);
        _view.OnResumeClicked.Subscribe(_ => ClosePause()).AddTo(this);
        _view.OnEscapePressed.Subscribe(_ => TogglePause()).AddTo(this);
        _view.OnQuitClicked.Subscribe(_ =>
        {
            InGameSe.Play(InGameSeKey.UiCommandSelect);
            _view.SetQuitConfirmVisible(true);
        }).AddTo(this);
        _view.OnQuitCancelled.Subscribe(_ =>
        {
            InGameSe.Play(InGameSeKey.UiCommandBack);
            _view.SetQuitConfirmVisible(false);
        }).AddTo(this);
        _view.OnQuitConfirmed
            .Subscribe(_ => QuitBattleAsync(this.GetCancellationTokenOnDestroy()).Forget())
            .AddTo(this);

        // 音量（スライダー → 設定 → 表示値）
        _view.OnMasterVolumeChanged.Subscribe(GameAudioSettings.SetMasterVolume).AddTo(this);
        _view.OnBgmVolumeChanged.Subscribe(GameAudioSettings.SetBgmVolume).AddTo(this);
        _view.OnSeVolumeChanged.Subscribe(volume =>
        {
            GameAudioSettings.SetSeVolume(volume);
            TryPlaySePreview();
        }).AddTo(this);
        Observable.Merge(
                GameAudioSettings.MasterVolume,
                GameAudioSettings.BgmVolume,
                GameAudioSettings.SeVolume)
            .Subscribe(_ => RefreshVolumeLabels())
            .AddTo(this);
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        // バックグラウンドに回ったら、復帰時にいきなり操作が進まないようメニューを開いておく。
        if (pauseStatus)
        {
            OpenPause();
        }
    }

    private void OnDestroy()
    {
        // ポーズ中にシーンが破棄されても timeScale が 0 のまま残らないようにする。
        if (_isPaused)
        {
            Time.timeScale = _timeScaleBeforePause;
            _isPaused = false;
        }

        GameAudioSettings.Save();
    }

    private void TogglePause()
    {
        if (_isPaused)
        {
            ClosePause();
        }
        else
        {
            OpenPause();
        }
    }

    /// <summary>ポーズ可能ならメニューを開いて時間と入力を止める。</summary>
    private void OpenPause()
    {
        if (_isPaused || _isQuitting || _inGameManager == null || _view == null)
        {
            return;
        }

        if (!_inGameManager.CanOpenPauseMenu.CurrentValue)
        {
            return;
        }

        _isPaused = true;
        _timeScaleBeforePause = Time.timeScale;
        Time.timeScale = 0f;
        _inGameManager.EnterPause();

        _view.SetVolumes(
            GameAudioSettings.MasterVolume.CurrentValue,
            GameAudioSettings.BgmVolume.CurrentValue,
            GameAudioSettings.SeVolume.CurrentValue);
        _view.SetQuitButtonVisible(_inGameManager.CanQuitBattleFromPause);
        _view.ShowMenu();
        InGameSe.Play(InGameSeKey.UiCommandSelect);
    }

    /// <summary>メニューを閉じてバトルを再開する。</summary>
    private void ClosePause()
    {
        if (!_isPaused || _isQuitting)
        {
            return;
        }

        _isPaused = false;
        Time.timeScale = _timeScaleBeforePause;
        _inGameManager.ExitPause();
        _view.HideMenu();
        GameAudioSettings.Save();
        InGameSe.Play(InGameSeKey.UiCommandBack);
    }

    /// <summary>
    /// バトルを中断して指定シーンへ戻る（報酬・経験値・撃破記録は付与しない）。
    /// </summary>
    /// <param name="token">破棄時キャンセル。</param>
    /// <returns>遷移開始までの UniTask。</returns>
    private async UniTaskVoid QuitBattleAsync(CancellationToken token)
    {
        if (_isQuitting)
        {
            return;
        }

        _isQuitting = true;
        _view.SetMenuInteractable(false);
        InGameSe.Play(InGameSeKey.UiCommandConfirm);
        GameAudioSettings.Save();

        try
        {
            // バトル BGM は DontDestroyOnLoad の SoundManager が持つため、離脱前に止める。
            SoundManager soundManager = SoundManager.Instance;
            if (soundManager != null)
            {
                await soundManager.FadeOutAndStopActiveBgmAsync(_quitBgmFadeSeconds, token);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }

        _isPaused = false;
        Time.timeScale = _timeScaleBeforePause;

        if (SceneTransferManager.Instance == null)
        {
            Debug.LogError("[PauseMenuPresenter] SceneTransferManager が見つかりません。", this);
            return;
        }

        SceneTransferManager.Instance.ClearHistory();
        SceneTransferManager.Instance.LoadNewScene(_quitSceneName, saveToHistory: false);
    }

    private void TryPlaySePreview()
    {
        float now = Time.unscaledTime;
        if (now - _lastSePreviewTime < _sePreviewIntervalSeconds)
        {
            return;
        }

        _lastSePreviewTime = now;
        InGameSe.Play(InGameSeKey.UiCommandSelect);
    }

    private void RefreshVolumeLabels()
    {
        _view.SetVolumeLabels(
            GameAudioSettings.MasterVolume.CurrentValue,
            GameAudioSettings.BgmVolume.CurrentValue,
            GameAudioSettings.SeVolume.CurrentValue);
    }
}
