using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using R3;
using UnityEngine;

/// <summary>
/// 勝敗判定・チュートリアル・報酬／経験値付与。
/// </summary>
public sealed partial class InGameManager
{
    private async UniTask CheckResultAsync(CancellationToken token)
    {
        if (_player.CurrentHp.Value <= 0)
        {
            _battleEnded = true;
            _log?.Log(InGameLogCategory.Result, "敗北（プレイヤー HP 0）");
            GrantBattleExp(isVictory: false);

            UniTask lostTask = _playerView != null
                ? _playerView.PlayLostAsync(token)
                : UniTask.CompletedTask;
            UniTask cameraTask = ReturnToDefaultViewForVictoryResultAsync(token);
            await UniTask.WhenAll(lostTask, cameraTask);

            if (IsActiveTutorialStage() && _battleTutorial != null)
            {
                // チュートリアルは結果画面へ行かず、リトライ確認の後にチュートリアルを最初からやり直す。
                InGameSe.Play(InGameSeKey.ResultDefeat);
                await _battleTutorial.ShowRetryPromptAsync(token);
                SceneTransferManager.Instance.LoadNewScene(SceneNames.InGameTutorial, saveToHistory: false);
                return;
            }

            await PrepareForResultPresentationAsync(token);
            InGameSe.Play(InGameSeKey.ResultDefeat);
            await _resultView.ShowDefeatCutInAsync(token);
            return;
        }

        if (AllEnemiesDead())
        {
            if (_waveIndex >= WaveCount - 1)
            {
                _battleEnded = true;
                _log?.Log(InGameLogCategory.Result, "勝利（全ウェーブ完了）");
                bool isTutorialStage = IsActiveTutorialStage();
                if (isTutorialStage)
                {
                    if (!BattleTutorialProgress.IsCompleted)
                    {
                        GrantBattleExp(isVictory: true);
                    }

                    BattleTutorialProgress.MarkCompleted();
                    TitleIntroProgress.MarkCompleted();
                }
                else
                {
                    string defeatedNoiseName = BattleStageSession.CommittedBattleNoiseChildName;
                    if (string.IsNullOrEmpty(defeatedNoiseName))
                    {
                        defeatedNoiseName = BattleStageSession.LastPlayedNoiseChildName;
                    }

                    if (string.IsNullOrEmpty(defeatedNoiseName)
                        && StageBattleStageIds.TryResolveNoiseChildNameForStageId(
                            BattleStageSession.LastRequestedStageId,
                            out string noiseFromStageId))
                    {
                        defeatedNoiseName = noiseFromStageId;
                    }

                    bool markedDefeated = false;
                    if (!string.IsNullOrEmpty(defeatedNoiseName))
                    {
                        StageDefeatedNoiseRegistry.MarkDefeated(defeatedNoiseName);
                        markedDefeated = StageDefeatedNoiseRegistry.IsDefeated(defeatedNoiseName);
                        BattleStageSession.ClearCommittedBattleNoise();
                    }

                    if (markedDefeated)
                    {
                        OutGameScanNoiseRevealCount.ConsumeOneAfterBattleVictory(0f);
                    }
                    else
                    {
                        Debug.LogWarning(
                            "[InGameManager] 撃破した Noises 子名が未確定のため、距離リビールのみは行いません。"
                            + " StageScene で ToReady 後に戦闘したノイズがフォーカスされているか確認してください。",
                            this);
                    }

                    GrantVictoryBattleRewards();
                    GrantBattleExp(isVictory: true);
                }

                await ReturnToDefaultViewForVictoryResultAsync(token);
                await PrepareForResultPresentationAsync(token);
                InGameSe.Play(InGameSeKey.ResultVictory);
                await _resultView.ShowVictoryCutInAsync(token);
                return;
            }

            _pendingWaveAdvance = true;
            _waveIndex++;
            InGameSe.Play(InGameSeKey.BattleWaveClear);
            _log?.Log(InGameLogCategory.Result, $"ウェーブ全滅 → 次ウェーブへ advance waveIndex={_waveIndex}");
            await UniTask.Yield(token);
        }
    }

    private bool IsActiveTutorialStage()
    {
        if (_activeStage != null && _activeStage.IsTutorialStage)
        {
            return true;
        }

        string stageId = _activeStage != null ? _activeStage.StageId : null;
        return TutorialStageIds.IsTutorialStageId(stageId);
    }

    private bool HasWaveTutorialSteps(WaveTutorialMoment moment)
    {
        WaveConfigSO wave = _activeStage != null ? _activeStage.GetWave(_waveIndex) : null;
        IReadOnlyList<BattleTutorialStepSO> steps = wave != null ? wave.GetTutorialStepsForMoment(moment) : null;
        return steps != null && steps.Count > 0;
    }

    private async UniTask TryPlayWaveTutorialAsync(WaveTutorialMoment moment, CancellationToken token)
    {
        if (_battleTutorial == null || _activeStage == null)
        {
            return;
        }

        WaveConfigSO wave = _activeStage.GetWave(_waveIndex);
        if (wave == null)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.LogWarning(
                $"[InGameManager] チュートリアルをスキップ: wave が null (moment={moment}, waveIndex={_waveIndex})",
                this);
#endif
            return;
        }

        IReadOnlyList<BattleTutorialStepSO> steps = wave.GetTutorialStepsForMoment(moment);
        if (steps == null || steps.Count == 0)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.LogWarning(
                $"[InGameManager] チュートリアルステップ 0 件のためスキップ: moment={moment}, wave={wave.name}",
                this);
#endif
            return;
        }

        try
        {
            await _battleTutorial.TryPlayAsync(wave, moment, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            _log?.Log(InGameLogCategory.Wave, $"チュートリアル表示がキャンセルされました: moment={moment}");
        }

        if (moment == WaveTutorialMoment.OnEnrageRoundStart)
        {
            _tutorialCapPlayerDamageUntilEnrageGuide = false;
        }
    }

    private void GrantVictoryBattleRewards()
    {
        if (IsActiveTutorialStage())
        {
            return;
        }

        if (PlayerBattleRewardManager.Instance == null)
        {
            return;
        }

        string stageId = BattleStageSession.LastPlayedStageId;
        if (string.IsNullOrEmpty(stageId))
        {
            stageId = BattleStageSession.LastRequestedStageId;
        }

        if (string.IsNullOrEmpty(stageId))
        {
            return;
        }

        BattleRewardCounts granted =
            PlayerBattleRewardManager.Instance.GrantVictoryRewardsForStageId(stageId);
        if (granted.IsEmpty)
        {
            return;
        }

        _log?.Log(
            InGameLogCategory.Result,
            $"バトル報酬付与 stage={stageId} → {granted}");
    }

    private void GrantBattleExp(bool isVictory)
    {
        PlayerLevelManager levelManager = PlayerLevelManager.Instance;
        if (levelManager == null)
        {
            return;
        }

        string stageId = IsActiveTutorialStage()
            ? TutorialStageIds.TutorialStage
            : BattleStageSession.LastPlayedStageId;
        if (string.IsNullOrEmpty(stageId))
        {
            stageId = BattleStageSession.LastRequestedStageId;
        }

        StageVictoryRewardSettings rewardSettings = PlayerBattleRewardManager.Instance != null
            ? PlayerBattleRewardManager.Instance.VictoryRewardSettings
            : StageVictoryRewardSettings.CreateDefaults();
        int exp = rewardSettings.GetBattleExpForStageId(stageId, isVictory);

        PlayerLevelGainResult gain = levelManager.AddExp(exp);
        BattleResultSession.SetExpGain(gain);
        _log?.Log(InGameLogCategory.Result, $"経験値付与 stage={stageId} victory={isVictory} → {gain}");
    }

    private async UniTask PrepareForResultPresentationAsync(CancellationToken token)
    {
        UniTask fadeOutTask = SoundManager.EnsureInstance()
            .FadeOutAndStopActiveBgmAsync(_resultBgmFadeSeconds, token);
        UniTask hideHudTask = _battleHudSlide != null
            ? _battleHudSlide.PlayHideAsync(token)
            : UniTask.CompletedTask;
        await UniTask.WhenAll(fadeOutTask, hideHudTask);

        if (_resultSeDelayAfterFadeStart > 0f)
        {
            await UniTask.Delay(
                System.TimeSpan.FromSeconds(_resultSeDelayAfterFadeStart),
                cancellationToken: token);
        }
    }

    /// <summary>
    /// 勝利リザルト表示前にカメラ・ステージをデフォルトへ戻す。
    /// </summary>
    private async UniTask ReturnToDefaultViewForVictoryResultAsync(CancellationToken token)
    {
        if (_battleCamera != null)
        {
            await _battleCamera.FocusDefaultAsync(token);
        }

        if (_targetSelectView != null)
        {
            await _targetSelectView.ResetStageAsync(token);
        }
    }

    private bool AllEnemiesDead()
    {
        for (int i = 0; i < EnemySlotCount; i++)
        {
            EnemyModel enemyModel = _enemySlots[i];
            if (enemyModel != null && enemyModel.IsAlive())
            {
                return false;
            }
        }

        return true;
    }
}
