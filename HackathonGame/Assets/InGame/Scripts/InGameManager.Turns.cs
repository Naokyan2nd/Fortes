using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using R3;
using UnityEngine;

/// <summary>
/// ラウンド進行・行動順・プレイヤー／敵ターン。
/// </summary>
public sealed partial class InGameManager
{
    private void ResetEnrageForNewWave()
    {
        _currentRoundCount = 0;
        _enrageMultiplier = 1f;
        _enrageBuffStackCount = 0;
    }

    private void OnRoundStart()
    {
        _enrageAppliedLastRoundStart = false;
        _currentRoundCount++;
        if (!ShouldApplyEnrageThisRound(_currentRoundCount))
        {
            return;
        }

        _enrageMultiplier += _enrageMultiplierStep;
        _enrageBuffStackCount++;
        _enrageAppliedLastRoundStart = true;
        _log?.Log(
            InGameLogCategory.Combat,
            $"狂暴化 round={_currentRoundCount} stack={_enrageBuffStackCount} mult={_enrageMultiplier:F2}");
    }

    private bool ShouldApplyEnrageThisRound(int roundCount)
    {
        return roundCount >= 3
            && roundCount % 2 == 1
            && _enrageBuffStackCount < _maxEnrageBuffStacks;
    }

    private async UniTask RunRoundLoopAsync(CancellationToken token)
    {
        _log?.LogState("RunRoundLoop", "開始（ウェーブ内ラウンド処理）");
        while (!_battleEnded && !_pendingWaveAdvance)
        {
            OnRoundStart();
            // 残響のチャージ完了紹介 → 狂暴化の紹介 の順に見せる。
            await TryPlayAllTargetSkillReadyTutorialAsync(token);
            if (_enrageAppliedLastRoundStart && !_enrageTutorialShown)
            {
                _enrageTutorialShown = true;
                await TryPlayWaveTutorialAsync(WaveTutorialMoment.OnEnrageRoundStart, token);
            }


            BuildActionQueue();
            if (_actionQueue.Count == 0)
            {
                _log?.Log(InGameLogCategory.TurnOrder, "行動キューが空のため結果判定へ");
                await CheckResultAsync(token);
                if (_battleEnded || _pendingWaveAdvance)
                {
                    break;
                }

                continue;
            }

            while (_actionQueue.Count > 0 && !_battleEnded && !_pendingWaveAdvance)
            {
                ActionUnit unit = _actionQueue.Dequeue();
                if (IsUnitDead(unit))
                {
                    continue;
                }

                if (unit.IsPlayer)
                {
                    _log?.Log(InGameLogCategory.TurnOrder, "実行: プレイヤーターン");
                    await PlayerTurnAsync(token);
                }
                else
                {
                    List<int> batchSlots = CollectConsecutiveEnemySlots(unit);
                    _log?.Log(InGameLogCategory.TurnOrder, $"実行: 敵まとめ攻撃 slots=[{string.Join(",", batchSlots)}]");
                    await EnemyBatchTurnAsync(batchSlots, token);
                }

                await CheckResultAsync(token);
            }
        }
    }

    private void BuildActionQueue()
    {
        _actionQueue.Clear();
        List<ActionUnit> list = new List<ActionUnit>();
        if (_player.CurrentHp.Value > 0)
        {
            list.Add(ActionUnit.ForPlayer());
        }

        for (int i = 0; i < EnemySlotCount; i++)
        {
            EnemyModel enemyModel = _enemySlots[i];
            if (enemyModel != null && enemyModel.IsAlive())
            {
                list.Add(ActionUnit.ForEnemy(i));
            }
        }

        var tieBreakKeys = new Dictionary<ActionUnit, float>(list.Count);
        for (int i = 0; i < list.Count; i++)
        {
            tieBreakKeys[list[i]] = UnityEngine.Random.value;
        }

        list.Sort((a, b) => CompareActionOrder(a, b, tieBreakKeys));
        for (int i = 0; i < list.Count; i++)
        {
            _actionQueue.Enqueue(list[i]);
        }

        if (_log != null && _log.IsEnabled(InGameLogCategory.TurnOrder))
        {
            _log.Log(InGameLogCategory.TurnOrder, "行動順キュー: " + DescribeActionQueue(list));
        }
    }

    private static string DescribeActionQueue(List<ActionUnit> ordered)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < ordered.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(" → ");
            }

            ActionUnit u = ordered[i];
            if (u.IsPlayer)
            {
                sb.Append("Player");
            }
            else
            {
                sb.Append("Enemy[");
                sb.Append(u.EnemySlot);
                sb.Append(']');
            }
        }

        return sb.Length == 0 ? "(空)" : sb.ToString();
    }

    private int CompareActionOrder(ActionUnit a, ActionUnit b, IReadOnlyDictionary<ActionUnit, float> tieBreakKeys)
    {
        int speedA = GetSpeed(a);
        int speedB = GetSpeed(b);
        int compare = speedB.CompareTo(speedA);
        if (compare != 0)
        {
            return compare;
        }

        return tieBreakKeys[a].CompareTo(tieBreakKeys[b]);
    }

    private int GetSpeed(ActionUnit unit)
    {
        if (unit.IsPlayer)
        {
            return _player.Speed.Value;
        }

        EnemyModel enemyModel = _enemySlots[unit.EnemySlot];
        if (enemyModel == null)
        {
            return 0;
        }

        return enemyModel.Speed.Value;
    }

    private bool IsUnitDead(ActionUnit unit)
    {
        if (unit.IsPlayer)
        {
            return _player.CurrentHp.Value <= 0;
        }

        EnemyModel enemyModel = _enemySlots[unit.EnemySlot];
        return enemyModel == null || !enemyModel.IsAlive();
    }

    private async UniTask PlayerTurnAsync(CancellationToken token)
    {
        _log?.LogState("PlayerTurn", "開始");
        RefreshCommandInteractable();
        await TryPlaySecondRoundTutorialAsync(token);
        await TryPlayAllTargetSkillReadyTutorialAsync(token);
        if (_tutorialAttackFocusPending)
        {
            BeginTutorialAttackFocus();
        }

        (int skillSlot, int targetSlot) = await RunCommandSelectionPausableAsync(token);
        ClearAllTargetMarkers();
        _commandPanelView.ClearSelection();
        SkillDataSO skill = _skillSlots[skillSlot];
        AdvanceSkillCooldowns(skillSlot);
        string skillId = skill != null ? skill.SkillId : "?";
        _log?.Log(InGameLogCategory.Player, $"スキル決定 slot={skillSlot} id={skillId} category={skill.Category}");
        if (targetSlot >= 0)
        {
            _log?.Log(InGameLogCategory.Player, $"攻撃ターゲット slot={targetSlot}");
        }

        UniTask scratchTask = _qtePresenter.PlayBgmScratchOnConfirmAsync(token);

        bool isAttackSkill = skill != null && skill.IsTargetedAttack;
        UniTask preQteSetupTask = UniTask.CompletedTask;
        if (!isAttackSkill)
        {
            _battleCamera?.FocusDefault();
            if (_targetSelectView != null)
            {
                preQteSetupTask = _targetSelectView.ResetStageAsync(token);
            }
        }

        _commandPanelView.SetAllInteractable(false);

        try
        {
            AudioSource activeBgm = SoundManager.EnsureInstance().ActiveBgmSource;
            float bgmVolumeBeforeQte = activeBgm != null ? activeBgm.volume : 1f;
            UniTask fadeDownTask = FadeBgmVolumeAfterDelayAsync(
                bgmVolumeBeforeQte * _bgmVolumeDuringQte,
                _bgmFadeSeconds,
                QtePresenter.DefaultBgmScratchLeadSeconds,
                token);
            UniTask hideHudTask = _battleHudSlide != null
                ? _battleHudSlide.PlayHideAsync(token)
                : UniTask.CompletedTask;
            UniTask qtePerformTask = _playerView != null
                ? _playerView.PlayQtePerformAsync(token)
                : UniTask.CompletedTask;
            await UniTask.WhenAll(scratchTask, preQteSetupTask, hideHudTask, fadeDownTask, qtePerformTask);
            if (!_hasPlayedBeforeFirstQteTutorial)
            {
                _hasPlayedBeforeFirstQteTutorial = true;
                await TryPlayWaveTutorialAsync(WaveTutorialMoment.BeforeFirstQte, token);
            }

            IReadOnlyList<QteJudgment> judgments =
                await _qtePresenter.RunSkillQteAsync(skill, _battleSettings, token);
            await FadeBgmVolumeAsync(bgmVolumeBeforeQte, token);
            _log?.Log(InGameLogCategory.Qte, $"QTE id={skillId} 結果=[{FormatJudgmentList(judgments)}]");

            if (_battleHudSlide != null)
            {
                await _battleHudSlide.PlayShowAsync(token);
            }

            await ApplySkillOutcomesAsync(skill, judgments, targetSlot, token);
            _hudView.Refresh(_player);
            _log?.Log(InGameLogCategory.Player, $"ターン終了時 hp={_player.CurrentHp.Value}/{_player.MaxHp.Value}");
        }
        finally
        {
            _battleHudSlide?.KillAndReset();
        }

        _log?.LogState("PlayerTurn", "終了");
    }

    private List<int> CollectConsecutiveEnemySlots(ActionUnit firstEnemyUnit)
    {
        var slots = new List<int> { firstEnemyUnit.EnemySlot };
        if (!_useEnemyBatchAttack)
        {
            return slots;
        }

        while (_actionQueue.Count > 0)
        {
            ActionUnit peek = _actionQueue.Peek();
            if (peek.IsPlayer || IsUnitDead(peek))
            {
                break;
            }

            slots.Add(_actionQueue.Dequeue().EnemySlot);
        }

        return slots;
    }

    private async UniTask EnemyBatchTurnAsync(IReadOnlyList<int> slots, CancellationToken token)
    {
        var attackers = new List<(int slot, EnemyModel model, EnemyView view)>();
        for (int i = 0; i < slots.Count; i++)
        {
            int slot = slots[i];
            EnemyModel enemyModel = _enemySlots[slot];
            EnemyView enemyView = _spawnedEnemyViews[slot];
            if (enemyModel == null || !enemyModel.IsAlive() || enemyView == null)
            {
                continue;
            }

            attackers.Add((slot, enemyModel, enemyView));
        }

        if (attackers.Count == 0)
        {
            return;
        }

        var slotList = new StringBuilder();
        for (int i = 0; i < attackers.Count; i++)
        {
            if (i > 0)
            {
                slotList.Append(',');
            }

            slotList.Append(attackers[i].slot);
        }

        _log?.LogState("EnemyBatchTurn", $"slots=[{slotList}] count={attackers.Count} 開始");

        List<UniTask> hopTasks = new List<UniTask>(attackers.Count);
        for (int i = 0; i < attackers.Count; i++)
        {
            float delay = i * _enemyBatchHopStaggerSeconds;
            hopTasks.Add(PlayAttackFxAfterDelayAsync(attackers[i].view, delay, token));
        }

        await UniTask.WhenAll(hopTasks);

        if (_playerView != null)
        {
            Transform hitPoint = _playerView.CombatHitPoint;
            // 複数の敵が同時に撃っても、飛び出す音は 1 回だけ
            InGameSe.Play(InGameSeKey.CombatEnemyAttackLaunch);
            List<UniTask> trailTasks = new List<UniTask>(attackers.Count);
            for (int i = 0; i < attackers.Count; i++)
            {
                trailTasks.Add(attackers[i].view.PlayAttackTrailToPlayerAsync(hitPoint, token));
            }

            await UniTask.WhenAll(trailTasks);
        }

        int totalDamage = 0;
        var damages = new int[attackers.Count];
        var damageBreakdown = new StringBuilder();
        for (int i = 0; i < attackers.Count; i++)
        {
            int basePower = attackers[i].model.Data != null ? attackers[i].model.Data.AttackPower : 0;
            int damage = Mathf.FloorToInt(basePower * _enrageMultiplier);
            damages[i] = damage;
            totalDamage += damage;
            if (i > 0)
            {
                damageBreakdown.Append('+');
            }

            damageBreakdown.Append(damage);
        }

        int hpBefore = _player.CurrentHp.Value;
        if (totalDamage > 0 && _hitStop != null)
        {
            await _hitStop.PlayAsync(CombatHitStopKind.PlayerDamage, token);
        }

        UniTask receiveDamageTask = UniTask.CompletedTask;
        if (totalDamage > 0)
        {
            _cameraGlitchManager?.TriggerDamageGlitch();
            _battleCamera?.PlayDamageShake();
            if (_playerView != null)
            {
                InGameSe.Play(InGameSeKey.CombatPlayerDamage);
                receiveDamageTask = _playerView.PlayReceiveDamageAsync(token);
            }
        }

        int shownHits = 0;
        for (int i = 0; i < damages.Length && _player.CurrentHp.Value > 0; i++)
        {
            if (damages[i] <= 0)
            {
                continue;
            }

            if (shownHits > 0 && _enemyBatchDamageStaggerSeconds > 0f)
            {
                await UniTask.Delay(TimeSpan.FromSeconds(_enemyBatchDamageStaggerSeconds), cancellationToken: token);
            }

            _player.ApplyDamage(damages[i]);
            _hudView.Refresh(_player);
            if (_playerView != null)
            {
                Vector3 textPosition = _playerView.GetFloatingTextWorldPosition()
                    + new Vector3(
                        _enemyBatchDamageTextStep.x * (shownHits - (attackers.Count - 1) * 0.5f),
                        _enemyBatchDamageTextStep.y * shownHits,
                        0f);
                ShowFloatingText(CombatFloatingTextKind.DamageToPlayer, damages[i], textPosition);
            }

            shownHits++;
        }

        _log?.Log(
            InGameLogCategory.Combat,
            $"敵まとめ攻撃 slots=[{slotList}] damages=[{damageBreakdown}] mult={_enrageMultiplier:F2} total={totalDamage} playerHp {hpBefore}→{_player.CurrentHp.Value}");

        await receiveDamageTask;

        _log?.LogState("EnemyBatchTurn", $"slots=[{slotList}] 終了");
    }

    private static async UniTask PlayAttackFxAfterDelayAsync(EnemyView view, float delay, CancellationToken token)
    {
        if (delay > 0f)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(delay), cancellationToken: token);
        }

        await view.PlayAttackFxAsync(token);
    }
}
