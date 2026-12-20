using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using R3;
using UnityEngine;

/// <summary>
/// プレイヤー攻撃・回復の演出とダメージ適用。
/// </summary>
public sealed partial class InGameManager
{
    // 全体攻撃（残響）の着弾演出の強さ（単体攻撃は 1）
    private const float AllTargetsImpactStrength = 1.35f;

    /// <summary>
    /// 着弾の瞬間に敵カメラへ切替（即時）。ステージ寄せは <see cref="FocusEnemyStageAsync"/>。
    /// </summary>
    private void FocusEnemyCameraForHit(int targetSlot)
    {
        _battleCamera?.FocusEnemy(targetSlot);
    }

    /// <summary>
    /// 敵スロットへステージ・パララックスを寄せる（Trail 飛行中は呼ばない）。
    /// </summary>
    private async UniTask FocusEnemyStageAsync(int targetSlot, CancellationToken token)
    {
        if (_targetSelectView != null)
        {
            await _targetSelectView.FocusEnemyAsync(targetSlot, token);
        }
    }

    /// <summary>
    /// 単体攻撃の着弾演出（カメラ切替 → 着弾 VFX ＋ダメージ一式 → ステージ寄せとパンチを並行）。
    /// </summary>
    private async UniTask PlayEnemyHitImpactPresentationAsync(
        int targetSlot,
        EnemyModel target,
        EnemyView targetView,
        PlayerAttackTrailSettings trailSettings,
        int damage,
        CancellationToken token)
    {
        if (!target.IsAlive() || targetView == null)
        {
            return;
        }

        FocusEnemyCameraForHit(targetSlot);
        SpawnEnemyAttackHitVfx(targetView, trailSettings);

        if (_hitStop != null)
        {
            await _hitStop.PlayAsync(CombatHitStopKind.AttackImpact, token);
        }

        _battleCamera?.PlayAttackHitShake();
        InGameSe.Play(InGameSeKey.CombatPlayerHit);
        AttackImpactOverlay.Play(targetView.GetCombatHitWorldPosition(), targetView.gameObject);
        int appliedDamage = damage;
        target.ApplyDamage(appliedDamage);
        ShowFloatingText(
            CombatFloatingTextKind.DamageToEnemy,
            appliedDamage,
            targetView.GetFloatingTextWorldPosition());

        UniTask stageTask = FocusEnemyStageAsync(targetSlot, token);
        await UniTask.WhenAll(stageTask, targetView.PlayHitFxAsync(token));
    }

    private static void SpawnEnemyAttackHitVfx(EnemyView targetView, PlayerAttackTrailSettings trailSettings)
    {
        if (trailSettings == null || targetView == null)
        {
            return;
        }

        targetView.SpawnAttackHitVfx(trailSettings.HitVfxPrefab, trailSettings.HitVfxDestroyDelay);
    }

    /// <summary>
    /// AP 全体攻撃の同時着弾（カメラ・ステージ切替なし、ヒットストップ・SE・シェイクは1回）。
    /// </summary>
    private async UniTask PlayAllTargetsHitImpactBatchAsync(
        IReadOnlyList<(EnemyModel target, EnemyView targetView)> targets,
        PlayerAttackTrailSettings trailSettings,
        int damage,
        CancellationToken token)
    {
        if (targets == null || targets.Count == 0)
        {
            return;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            EnemyModel target = targets[i].target;
            EnemyView targetView = targets[i].targetView;
            if (!target.IsAlive() || targetView == null)
            {
                continue;
            }

            SpawnEnemyAttackHitVfx(targetView, trailSettings);
        }

        if (damage > 0 && _hitStop != null)
        {
            await _hitStop.PlayAsync(CombatHitStopKind.AttackImpact, token);
        }

        if (damage > 0)
        {
            _battleCamera?.PlayAttackHitShake();
            InGameSe.Play(InGameSeKey.CombatPlayerHit);

            // 全体攻撃（残響）は 1 体ずつより強めに
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i].target.IsAlive() && targets[i].targetView != null)
                {
                    AttackImpactOverlay.Play(
                        targets[i].targetView.GetCombatHitWorldPosition(),
                        targets[i].targetView.gameObject,
                        AllTargetsImpactStrength);
                }
            }
        }

        List<UniTask> hitFxTasks = new List<UniTask>(targets.Count);
        for (int i = 0; i < targets.Count; i++)
        {
            EnemyModel target = targets[i].target;
            EnemyView targetView = targets[i].targetView;
            if (!target.IsAlive() || targetView == null)
            {
                continue;
            }

            int appliedDamage = damage;
            target.ApplyDamage(appliedDamage);
            ShowFloatingText(
                CombatFloatingTextKind.DamageToEnemy,
                appliedDamage,
                targetView.GetFloatingTextWorldPosition());
            hitFxTasks.Add(targetView.PlayHitFxAsync(token));
        }

        if (hitFxTasks.Count > 0)
        {
            await UniTask.WhenAll(hitFxTasks);
        }
    }

    private async UniTask PlaySingleTargetAttackOutcomeAsync(
        SkillDataSO skill,
        int targetSlot,
        int damage,
        float productMultiplier,
        CancellationToken token)
    {
        if (targetSlot < 0 || targetSlot >= EnemySlotCount || _enemySlots[targetSlot] == null)
        {
            _log?.Log(InGameLogCategory.Combat, $"単体攻撃（ターゲット無効）damage={damage} (x{productMultiplier:0.##})");
            return;
        }

        EnemyModel target = _enemySlots[targetSlot];
        string tid = target.Data != null ? target.Data.EnemyId : "?";
        EnemyView targetView = _spawnedEnemyViews[targetSlot];

        _deferEnemyRemoval = true;
        try
        {
            _battleCamera?.FocusDefault();
            if (_targetSelectView != null)
            {
                await _targetSelectView.ResetStageAsync(token);
            }

            int eHp = target.CurrentHp.Value;
            bool playHitPresentation = targetView != null && target.IsAlive();
            PlayerAttackTrailSettings trailSettings = skill.AttackTrailSettings;
            bool useAttackTrails = playHitPresentation
                && _playerView != null
                && trailSettings != null
                && trailSettings.IsConfigured;

            if (useAttackTrails)
            {
                await _playerView.PlayAttackWithTrailAsync(
                    trailSettings,
                    targetView,
                    ct => PlayEnemyHitImpactPresentationAsync(
                        targetSlot,
                        target,
                        targetView,
                        trailSettings,
                        damage,
                        ct),
                    token);
            }
            else if (playHitPresentation)
            {
                if (trailSettings != null && !trailSettings.IsConfigured)
                {
                    Debug.LogWarning("[InGameManager] Attack trail が未設定のため即ダメージにフォールバックします。");
                }

                await PlayEnemyHitImpactPresentationAsync(
                    targetSlot,
                    target,
                    targetView,
                    trailSettings,
                    damage,
                    token);
            }
            else
            {
                int appliedDamage = damage;
                target.ApplyDamage(appliedDamage);
            }

            _log?.Log(InGameLogCategory.Combat, $"単体攻撃 targetSlot={targetSlot} id={tid} damage={damage} (x{productMultiplier:0.##}) enemyHp {eHp}→{target.CurrentHp.Value}");
        }
        finally
        {
            _deferEnemyRemoval = false;
            FlushPendingEnemyRemovals();
            _battleCamera?.FocusDefault();
            if (_targetSelectView != null)
            {
                await _targetSelectView.ResetStageAsync(token);
            }
        }
    }

    private async UniTask PlayAllTargetAttackOutcomeAsync(
        SkillDataSO skill,
        int damage,
        float productMultiplier,
        CancellationToken token)
    {
        _deferEnemyRemoval = true;
        try
        {
            _battleCamera?.FocusDefault();
            if (_targetSelectView != null)
            {
                await _targetSelectView.ResetStageAsync(token);
            }

            var targets = new List<(EnemyModel target, EnemyView targetView)>();
            for (int slot = 0; slot < EnemySlotCount; slot++)
            {
                EnemyModel enemy = _enemySlots[slot];
                EnemyView enemyView = _spawnedEnemyViews[slot];
                if (enemy == null || !enemy.IsAlive() || enemyView == null)
                {
                    continue;
                }

                targets.Add((enemy, enemyView));
            }

            if (targets.Count == 0)
            {
                _log?.Log(InGameLogCategory.Combat, $"全体攻撃 damage={damage} (x{productMultiplier:0.##}) targets=0");
                return;
            }

            PlayerAttackTrailSettings trailSettings = skill.AttackTrailSettings;
            if (_playerView != null)
            {
                await _playerView.PlayAttackWindupAsync(token);
                InGameSe.Play(InGameSeKey.CombatHadouLaunch);

                // 残響は Trail を飛ばさず、主人公を囲む地面と平行な波が何重にも広がって敵全員に届く（先頭の波が届いたら着弾）
                var targetPositions = new List<Vector3>(targets.Count);
                for (int i = 0; i < targets.Count; i++)
                {
                    targetPositions.Add(targets[i].targetView.GetCombatHitWorldPosition());
                }

                await HadouPulseEffect.PlayAsync(_playerView.MainSpriteRenderer, targetPositions, token);
            }

            await PlayAllTargetsHitImpactBatchAsync(targets, trailSettings, damage, token);

            _log?.Log(InGameLogCategory.Combat, $"全体攻撃 damage={damage} (x{productMultiplier:0.##}) targets={targets.Count}");
        }
        finally
        {
            _deferEnemyRemoval = false;
            FlushPendingEnemyRemovals();
            _battleCamera?.FocusDefault();
            if (_targetSelectView != null)
            {
                await _targetSelectView.ResetStageAsync(token);
            }
        }
    }

    private async UniTask ApplySkillOutcomesAsync(SkillDataSO skill, IReadOnlyList<QteJudgment> judgments, int targetSlot, CancellationToken token)
    {
        float productMultiplier = QteOutcomeCalculator.ComputeProductMultiplier(judgments, _battleSettings);
        bool allPerfect = QteOutcomeCalculator.IsAllPerfect(judgments);

        if (skill.Category == SkillCategory.Attack)
        {
            int baseAttack = PlayerCombatStatsResolver.ResolveCurrent().Attack;
            int damage = QteOutcomeCalculator.ComputeAttackDamage(baseAttack, judgments, _battleSettings);
            damage = Mathf.FloorToInt(damage * skill.DamageMultiplier);
            damage = ApplyEquippedCdRarityBonus(damage);
            damage = ClampTutorialPlayerAttackDamage(damage, baseAttack);
            if (skill.HitsAllTargets)
            {
                await PlayAllTargetAttackOutcomeAsync(skill, damage, productMultiplier, token);
            }
            else
            {
                await PlaySingleTargetAttackOutcomeAsync(skill, targetSlot, damage, productMultiplier, token);
            }

            return;
        }

        if (skill.Category == SkillCategory.Heal)
        {
            int heal = QteOutcomeCalculator.ComputeHealAmount(skill, judgments, _battleSettings);
            int hpBefore = _player.CurrentHp.Value;

            InGameSe.Play(InGameSeKey.CombatPlayerHeal);
            if (_playerView != null)
            {
                // 主人公の周りから音符があふれて立ちのぼる（回復モーションと同時に）
                HealNoteOverlay.Play(_playerView.GetHealWorldPosition(), _playerView.gameObject, allPerfect);
                await _playerView.PlayHealAsync(token);
                _player.Heal(heal);
                ShowFloatingText(
                    CombatFloatingTextKind.HealHp,
                    heal,
                    _playerView.GetFloatingTextWorldPosition());
            }
            else
            {
                _player.Heal(heal);
            }

            string apTag = allPerfect ? " AP" : string.Empty;
            _log?.Log(InGameLogCategory.Combat, $"HP回復{apTag} heal={heal} (x{productMultiplier:0.##}) playerHp {hpBefore}→{_player.CurrentHp.Value}");
        }
    }

    /// <summary>
    /// 狂暴化チュートリアル前は QTE 倍率に関わらず1ヒットのダメージを上限値にクランプする。
    /// </summary>
    /// <summary>装備中 CD のレアリティに応じた追加ダメージを乗せる。</summary>
    private int ApplyEquippedCdRarityBonus(int damage)
    {
        ItemData equippedCd = EquippedCdResolver.GetEquippedCd();
        if (equippedCd == null || _battleSettings == null)
        {
            return damage;
        }

        float multiplier = _battleSettings.GetCdRarityDamageMultiplier(equippedCd.rarity);
        int boosted = Mathf.FloorToInt(damage * multiplier);
        if (boosted != damage)
        {
            _log?.Log(InGameLogCategory.Combat, $"CD レアリティ補正 cd={equippedCd.itemId} rarity={equippedCd.rarity} x{multiplier:0.##} damage {damage}→{boosted}");
        }

        return boosted;
    }

    private int ClampTutorialPlayerAttackDamage(int computedDamage, int baseAttack)
    {
        if (!_tutorialCapPlayerDamageUntilEnrageGuide || _battleSettings == null)
        {
            return computedDamage;
        }

        int cap = _battleSettings.TutorialPlayerDamageCapPerHit;
        if (cap <= 0)
        {
            // 0 = 上限なし。
            return computedDamage;
        }

        return Mathf.Min(computedDamage, cap);
    }

    private void ShowFloatingText(CombatFloatingTextKind kind, int amount, Vector3 worldPosition)
    {
        if (_floatingText == null)
        {
            return;
        }

        _floatingText.Show(kind, amount, worldPosition);
    }

    private static string FormatJudgmentList(IReadOnlyList<QteJudgment> judgments)
    {
        if (judgments == null || judgments.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        for (int i = 0; i < judgments.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(judgments[i]);
        }

        return sb.ToString();
    }

    private async UniTask FadeBgmVolumeAsync(float endVolume, CancellationToken token)
    {
        await SoundManager.EnsureInstance()
            .FadeBgmVolumeAsync(endVolume, _bgmFadeSeconds, token);
    }

    private async UniTask FadeBgmVolumeAfterDelayAsync(
        float endVolume,
        float fadeSeconds,
        float delaySeconds,
        CancellationToken token)
    {
        if (delaySeconds > 0f)
        {
            await UniTask.Delay(
                System.TimeSpan.FromSeconds(delaySeconds),
                cancellationToken: token,
                delayTiming: PlayerLoopTiming.Update);
        }

        await SoundManager.EnsureInstance()
            .FadeBgmVolumeAsync(endVolume, fadeSeconds, token);
    }
}
