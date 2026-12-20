using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ウェーブ設定に基づきチュートリアルを順次表示する（会話があるステップは案内役との会話、無ければポップアップ）。
/// </summary>
public sealed class BattleTutorialPresenter : MonoBehaviour
{
    [SerializeField]
    private BattleTutorialPopupView _popupView;

    [SerializeField]
    private TutorialDialogueView _dialogueView;

    [SerializeField]
    private BattleTutorialOpeningView _openingView;

    [SerializeField]
    private BattleTutorialCommandFocusOverlay _commandFocusOverlay;

    [SerializeField]
    private InGameManager _inGameManager;

    private static readonly TutorialDialogueLine[] RetryDialogue =
    {
        TutorialDialogueLine.Create(TutorialSpeaker.Guide, GuideExpression.Worried, "HPが0になっちゃった……。"),
        TutorialDialogueLine.Create(TutorialSpeaker.Heroine, GuideExpression.Worried, "……油断した。"),
        TutorialDialogueLine.Create(TutorialSpeaker.Guide, GuideExpression.Normal, "回復や残響を上手に使って、もう一度挑戦してみよう！"),
    };

    private void Awake()
    {
        if (_inGameManager == null)
        {
            _inGameManager = FindFirstObjectByType<InGameManager>();
        }

        if (_popupView == null)
        {
            _popupView = FindFirstObjectByType<BattleTutorialPopupView>(FindObjectsInactive.Include);
        }

        if (_popupView == null && SceneManager.GetActiveScene().name == SceneNames.InGameTutorial)
        {
            _popupView = BattleTutorialUiFactory.CreatePopupUnderCanvas(null);
        }

        if (_dialogueView == null)
        {
            _dialogueView = FindFirstObjectByType<TutorialDialogueView>(FindObjectsInactive.Include);
        }

        if (_openingView == null)
        {
            _openingView = FindFirstObjectByType<BattleTutorialOpeningView>(FindObjectsInactive.Include);
        }

        if (_openingView == null && SceneManager.GetActiveScene().name == SceneNames.InGameTutorial)
        {
            _openingView = BattleTutorialUiFactory.CreateOpeningOverlay(null);
        }

        if (_commandFocusOverlay == null)
        {
            _commandFocusOverlay = FindFirstObjectByType<BattleTutorialCommandFocusOverlay>(FindObjectsInactive.Include);
        }

        if (_commandFocusOverlay == null && SceneManager.GetActiveScene().name == SceneNames.InGameTutorial)
        {
            _commandFocusOverlay = BattleTutorialUiFactory.CreateCommandFocusOverlay(null);
        }
    }

    public void ShowAttackCommandFocus(RectTransform attackButtonRect)
    {
        if (attackButtonRect == null || _commandFocusOverlay == null)
        {
            return;
        }

        _commandFocusOverlay.Show(attackButtonRect);
    }

    public void HideAttackCommandFocus()
    {
        if (_commandFocusOverlay == null)
        {
            return;
        }

        _commandFocusOverlay.Hide();
    }

    /// <summary>
    /// チュートリアル入場時の黒画面を明ける。ノイズ出現の導入はタイトルのプロローグで済んでいるので、
    /// 旧 WARNING 文言は出さずにフェードアウトだけ行う。
    /// </summary>
    public async UniTask PlayOpeningWarningAsync(CancellationToken token)
    {
        if (_openingView == null)
        {
            return;
        }

        if (_inGameManager != null)
        {
            _inGameManager.SetBattleInputBlocked(true);
        }

        try
        {
            await _openingView.FadeOutAsync(0.5f, token);
        }
        finally
        {
            if (_inGameManager != null)
            {
                _inGameManager.SetBattleInputBlocked(false);
            }
        }
    }

    public async UniTask TryPlayAsync(
        WaveConfigSO wave,
        WaveTutorialMoment moment,
        CancellationToken token)
    {
        if (wave == null || (_popupView == null && _dialogueView == null))
        {
            return;
        }

        IReadOnlyList<BattleTutorialStepSO> steps = wave.GetTutorialStepsForMoment(moment);
        if (steps == null || steps.Count == 0)
        {
            return;
        }

        await PrewarmVideoStepsAsync(steps, token);

        if (_inGameManager != null)
        {
            _inGameManager.SetBattleInputBlocked(true);
        }

        try
        {
            for (int i = 0; i < steps.Count; i++)
            {
                BattleTutorialStepSO step = steps[i];
                if (step == null)
                {
                    continue;
                }

                bool isLast = i == steps.Count - 1;
                try
                {
                    if (step.HasDialogue && _dialogueView != null)
                    {
                        await _dialogueView.PlayStepAsync(step, token);
                    }
                    else if (_popupView != null)
                    {
                        await _popupView.ShowStepAsync(step, isLast, token);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
        finally
        {
            if (_inGameManager != null)
            {
                _inGameManager.SetBattleInputBlocked(false);
            }
        }
    }

    /// <summary>チュートリアル戦闘で敗北したとき、リトライを促す（会話を送り切る／ボタン押下で完了）。</summary>
    public async UniTask ShowRetryPromptAsync(CancellationToken token)
    {
        if (_dialogueView != null)
        {
            await _dialogueView.PlayAsync(RetryDialogue, null, token);
            return;
        }

        if (_popupView == null)
        {
            return;
        }

        BattleTutorialStepSO step = BattleTutorialStepSO.CreateRuntime(
            "tutorial_retry",
            "【敗北…】",
            "HPが0になってしまいました。\n回復や残響を上手に使って、もう一度挑戦してみましょう！");
        try
        {
            await _popupView.ShowStepAsync(step, true, token, "リトライ");
        }
        finally
        {
            Destroy(step);
        }
    }

    /// <summary>ウェーブ内の動画ステップを、プレイヤー操作前にバックグラウンドで読み込む。</summary>
    public void PrewarmWaveVideos(WaveConfigSO wave, CancellationToken token)
    {
        if (wave == null || _popupView == null)
        {
            return;
        }

        IReadOnlyList<BattleTutorialStepSO> steps = wave.TutorialSteps;
        if (steps == null || steps.Count == 0)
        {
            return;
        }

        PrewarmVideoStepsAsync(steps, token).Forget();
    }

    async UniTask PrewarmVideoStepsAsync(IReadOnlyList<BattleTutorialStepSO> steps, CancellationToken token)
    {
        if (_popupView == null)
        {
            return;
        }

        var tasks = new List<UniTask>(steps.Count);
        for (int i = 0; i < steps.Count; i++)
        {
            BattleTutorialStepSO step = steps[i];
            if (step == null || !step.UsesVideo || step.LoopVideo == null)
            {
                continue;
            }

            tasks.Add(_popupView.PrewarmLoopVideoAsync(step.LoopVideo, token));
        }

        if (tasks.Count > 0)
        {
            await UniTask.WhenAll(tasks);
        }
    }
}
