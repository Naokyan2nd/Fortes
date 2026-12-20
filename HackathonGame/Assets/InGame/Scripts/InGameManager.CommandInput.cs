using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using R3;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// コマンド選択・攻撃ターゲット選択。
/// </summary>
public sealed partial class InGameManager
{
    private void RefreshCommandInteractable()
    {
        for (int i = 0; i < _skillSlots.Length; i++)
        {
            ApplyCommandSlotInteractable(i, IsSkillSlotUsable(i));
            _commandPanelView.SetSlotCooldownDimmedWithoutRefresh(i, IsSkillSlotRecharging(i));
            _commandPanelView.SetSlotChargeProgress(i, GetSkillChargeProgress(i), GetSkillChargeRequired(i));
        }

        _commandPanelView.RefreshAfterInteractableBatch();
    }

    private void ApplyCommandSlotInteractable(int slotIndex, bool interactable)
    {
        if (_commandPanelView == null)
        {
            return;
        }

        _commandPanelView.SetSlotInteractableWithoutRefresh(slotIndex, interactable);
    }

    private bool IsSkillSlotUsable(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= _skillSlots.Length)
        {
            return false;
        }

        if (_tutorialAttackOnlyActive && slotIndex != _tutorialFocusSlot)
        {
            return false;
        }

        return _skillSlots[slotIndex] != null && !IsSkillSlotRecharging(slotIndex);
    }

    private void BeginTutorialAttackFocus()
    {
        if (!_tutorialAttackFocusPending || _commandPanelView == null)
        {
            return;
        }

        _tutorialAttackOnlyActive = true;
        RefreshCommandInteractable();

        RectTransform focusButton = _commandPanelView.GetSlotButtonRectTransform(_tutorialFocusSlot);
        _battleTutorial?.ShowAttackCommandFocus(focusButton);
        _commandPanelView.SetAttackArrowVisible(_tutorialFocusSlot == CommandPanelView.AttackSlotIndex);
    }

    /// <summary>
    /// 残響のチャージが初めて完了したターンに紹介ポップアップを出し、チュートリアルでは残響ボタンにフォーカスする。
    /// </summary>
    private async UniTask TryPlayAllTargetSkillReadyTutorialAsync(CancellationToken token)
    {
        if (_allTargetSkillReadyTutorialShown
            || !HasWaveTutorialSteps(WaveTutorialMoment.OnAllTargetSkillReady)
            || FindReadyAllTargetSkillSlot() < 0)
        {
            return;
        }

        _allTargetSkillReadyTutorialShown = true;
        await TryPlayWaveTutorialAsync(WaveTutorialMoment.OnAllTargetSkillReady, token);
        QueueTutorialAllTargetSkillFocus();
    }

    private int FindReadyAllTargetSkillSlot()
    {
        for (int i = 0; _skillSlots != null && i < _skillSlots.Length; i++)
        {
            SkillDataSO skill = _skillSlots[i];
            if (skill != null && skill.Category == SkillCategory.Attack && skill.HitsAllTargets && !IsSkillSlotRecharging(i))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>ウェーブ 2 ラウンド目に回復の紹介を出し、チュートリアルでは回復ボタンにフォーカスする。</summary>
    private async UniTask TryPlaySecondRoundTutorialAsync(CancellationToken token)
    {
        if (_secondRoundTutorialShown
            || _currentRoundCount != 2
            || !HasWaveTutorialSteps(WaveTutorialMoment.OnSecondRound))
        {
            return;
        }

        _secondRoundTutorialShown = true;
        await TryPlayWaveTutorialAsync(WaveTutorialMoment.OnSecondRound, token);
        QueueTutorialSkillFocus(skill => skill.Category == SkillCategory.Heal);
    }

    /// <summary>チュートリアル: 次のプレイヤーターンで全体攻撃（残響）ボタンだけを選べるようにする。</summary>
    private void QueueTutorialAllTargetSkillFocus()
    {
        QueueTutorialSkillFocus(skill => skill.Category == SkillCategory.Attack && skill.HitsAllTargets);
    }

    /// <summary>チュートリアル: 条件に合う最初のスキル枠だけを選べるようにしてスポットライトを当てる。</summary>
    private void QueueTutorialSkillFocus(Func<SkillDataSO, bool> predicate)
    {
        if (!_tutorialRun || !IsActiveTutorialStage() || _skillSlots == null)
        {
            return;
        }

        for (int i = 0; i < _skillSlots.Length; i++)
        {
            SkillDataSO skill = _skillSlots[i];
            if (skill != null && predicate(skill))
            {
                _tutorialFocusSlot = i;
                _tutorialAttackFocusPending = true;
                return;
            }
        }
    }

    private void EndTutorialAttackFocus()
    {
        if (!_tutorialAttackFocusPending && !_tutorialAttackOnlyActive)
        {
            return;
        }

        _tutorialAttackFocusPending = false;
        _tutorialAttackOnlyActive = false;
        _battleTutorial?.HideAttackCommandFocus();
        _commandPanelView?.SetAttackArrowVisible(false);
        RefreshCommandInteractable();
    }

    /// <summary>
    /// コマンド選択開始時の初期選択枠（常に未選択）。
    /// </summary>
    private int GetDefaultCommandSelectSlot()
    {
        return -1;
    }

    private async UniTask<(int skillSlot, int targetSlot)> RunCommandAndTargetSelectionAsync(CancellationToken token)
    {
        _commandPanelView.ClearSelection();
        _battleCamera?.FocusDefault();
        int selectedSlot = GetDefaultCommandSelectSlot();
        if (selectedSlot >= 0)
        {
            _commandPanelView.SetSelectedSlot(selectedSlot);
            UpdateCommandTargetMarkers(selectedSlot);
        }

        AttackTargetFocusState attackFocusState = new AttackTargetFocusState();

        while (true)
        {
            CommandSelectInput commandInput = await WaitCommandSelectInputAsync(
                selectedSlot,
                attackFocusState,
                token);
            if (commandInput.Kind == CommandSelectInputKind.ConfirmAttackTarget)
            {
                _lastTargetSlot = commandInput.Slot;
                return (selectedSlot, commandInput.Slot);
            }

            if (commandInput.Kind == CommandSelectInputKind.Cancel)
            {
                bool needStageReset = IsAttackSkillSlot(selectedSlot) && attackFocusState.HasFocused;
                selectedSlot = -1;
                attackFocusState.HasFocused = false;
                _commandPanelView.ClearSelection(animate: true);
                ClearAllTargetMarkers();
                _battleCamera?.FocusDefault();
                if (needStageReset)
                {
                    await _targetSelectView.ResetStageAsync(token);
                }

                continue;
            }

            if (commandInput.Kind == CommandSelectInputKind.SelectOnly)
            {
                // 縮小表示の他ボタンを押した場合は、そのボタンへ直接切り替える。
                bool needStageReset = IsAttackSkillSlot(selectedSlot) && attackFocusState.HasFocused;
                if (needStageReset)
                {
                    ClearAllTargetMarkers();
                    await _targetSelectView.ResetStageAsync(token);
                }

                selectedSlot = commandInput.Slot;
                attackFocusState.HasFocused = false;
                _commandPanelView.SetSelectedSlot(selectedSlot);
                UpdateCommandTargetMarkers(selectedSlot);
                ApplyCameraForCommandSlot(selectedSlot);
                continue;
            }

            int skillSlot = commandInput.Slot;
            if (_tutorialAttackOnlyActive && skillSlot == _tutorialFocusSlot)
            {
                EndTutorialAttackFocus();
            }

            SkillDataSO skill = _skillSlots[skillSlot];
            if (skill == null || !skill.IsTargetedAttack)
            {
                return (skillSlot, -1);
            }

            int targetSlot = ResolveAttackTargetSlotForConfirm();
            ApplySelectionToEnemies(targetSlot);
            if (!attackFocusState.HasFocused)
            {
                UniTask cameraTask = _battleCamera != null
                    ? _battleCamera.FocusEnemyAsync(targetSlot, token)
                    : UniTask.CompletedTask;
                UniTask stageTask = _targetSelectView != null
                    ? _targetSelectView.FocusEnemyAsync(targetSlot, token)
                    : UniTask.CompletedTask;
                await UniTask.WhenAll(cameraTask, stageTask);
            }
            else
            {
                _battleCamera?.FocusEnemy(targetSlot);
            }

            _lastTargetSlot = targetSlot;
            return (skillSlot, targetSlot);
        }
    }

    private bool IsAttackSkillSlot(int skillSlot)
    {
        if (skillSlot < 0 || skillSlot >= _skillSlots.Length)
        {
            return false;
        }

        SkillDataSO skill = _skillSlots[skillSlot];
        return skill != null && skill.IsTargetedAttack;
    }

    private sealed class AttackTargetFocusState
    {
        public bool HasFocused;
    }

    private async UniTask<CommandSelectInput> WaitCommandSelectInputAsync(
        int currentSelectedSlot,
        AttackTargetFocusState attackFocusState,
        CancellationToken token)
    {
        while (true)
        {
            CommandSelectInput input = await WaitCommandSelectInputOnceAsync(
                currentSelectedSlot,
                attackFocusState,
                token);
            if (!IsAttackSkillSlot(currentSelectedSlot))
            {
                return input;
            }

            if (input.Kind == CommandSelectInputKind.EnemySwitch)
            {
                ApplySelectionToEnemies(input.Slot);
                UniTask cameraTask = _battleCamera != null
                    ? _battleCamera.FocusEnemyAsync(input.Slot, token)
                    : UniTask.CompletedTask;
                UniTask stageTask = _targetSelectView != null
                    ? _targetSelectView.FocusEnemyAsync(input.Slot, token)
                    : UniTask.CompletedTask;
                await UniTask.WhenAll(cameraTask, stageTask);
                attackFocusState.HasFocused = true;
                continue;
            }

            return input;
        }
    }

    private async UniTask<CommandSelectInput> WaitCommandSelectInputOnceAsync(
        int currentSelectedSlot,
        AttackTargetFocusState attackFocusState,
        CancellationToken token)
    {
        UniTaskCompletionSource<CommandSelectInput> completionSource = new UniTaskCompletionSource<CommandSelectInput>();
        List<IDisposable> subscriptions = new List<IDisposable>();

        IDisposable skillSub = _commandPanelView.OnSkillSlotClicked.Subscribe(index =>
        {
            if (_battleInputBlocked)
            {
                return;
            }

            if (!IsSkillSlotUsable(index))
            {
                return;
            }

            if (_attackCommandInputMode == AttackCommandInputMode.QuickConfirm
                && IsAttackSkillSlot(index))
            {
                completionSource.TrySetResult(CommandSelectInput.Confirm(index));
                return;
            }

            if (currentSelectedSlot < 0 || index != currentSelectedSlot)
            {
                completionSource.TrySetResult(CommandSelectInput.SelectOnly(index));
                return;
            }

            completionSource.TrySetResult(CommandSelectInput.Confirm(index));
        });
        subscriptions.Add(skillSub);

        bool enemyTapEnabled = IsAttackSkillSlot(currentSelectedSlot)
            && _attackCommandInputMode == AttackCommandInputMode.TwoStep;

        void HandleEnemyTapped(int slotIndex)
        {
            if (_battleInputBlocked)
            {
                return;
            }

            EnemyModel model = _enemySlots[slotIndex];
            if (model == null || !model.IsAlive())
            {
                return;
            }

            int markedSlot = FindSelectedEnemySlot();
            if (markedSlot < 0)
            {
                markedSlot = ComputeDefaultTargetSlot();
            }

            if (slotIndex == markedSlot && attackFocusState.HasFocused)
            {
                completionSource.TrySetResult(CommandSelectInput.ConfirmAttackTarget(slotIndex));
                return;
            }

            completionSource.TrySetResult(CommandSelectInput.EnemySwitch(slotIndex));
        }

        if (enemyTapEnabled)
        {
            for (int i = 0; i < EnemySlotCount; i++)
            {
                EnemyView enemyView = _spawnedEnemyViews[i];
                if (enemyView == null)
                {
                    continue;
                }

                subscriptions.Add(enemyView.OnTapped.Subscribe(HandleEnemyTapped));
            }
        }

        using CancellationTokenSource outsideTapCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (currentSelectedSlot >= 0)
        {
            WatchOutsideTapToCancelAsync(
                currentSelectedSlot,
                completionSource,
                enemyTapEnabled ? HandleEnemyTapped : null,
                outsideTapCts.Token).Forget();
        }

        try
        {
            return await completionSource.Task.AttachExternalCancellation(token);
        }
        finally
        {
            outsideTapCts.Cancel();
            for (int i = 0; i < subscriptions.Count; i++)
            {
                subscriptions[i].Dispose();
            }
        }
    }

    /// <summary>
    /// 選択中にスキルボタン以外（攻撃選択中は敵も除く）を押したら選択を解除する。
    /// 敵の手前に装飾 UI（raycastTarget 有効）が重なって OnPointerDown が届かない場合も、
    /// RaycastAll の結果から敵タップを拾って onEnemyTapped へ渡す。
    /// </summary>
    private async UniTaskVoid WatchOutsideTapToCancelAsync(
        int currentSelectedSlot,
        UniTaskCompletionSource<CommandSelectInput> completionSource,
        Action<int> onEnemyTapped,
        CancellationToken token)
    {
        // 選択したタップと同じフレームの入力で即解除しないよう 1 フレーム待つ。
        if (await UniTask.Yield(PlayerLoopTiming.Update, token).SuppressCancellationThrow())
        {
            return;
        }

        var raycastResults = new List<RaycastResult>();
        while (!token.IsCancellationRequested)
        {
            Pointer pointer = Pointer.current;
            if (!_battleInputBlocked
                && pointer != null
                && pointer.press.wasPressedThisFrame)
            {
                Vector2 screenPosition = pointer.position.ReadValue();
                if (onEnemyTapped != null
                    && TryFindTappedEnemySlot(screenPosition, raycastResults, out int enemySlot))
                {
                    onEnemyTapped(enemySlot);
                    return;
                }

                if (IsOutsideTapForCommandCancel(screenPosition, currentSelectedSlot, raycastResults))
                {
                    completionSource.TrySetResult(CommandSelectInput.Cancel());
                    return;
                }
            }

            if (await UniTask.Yield(PlayerLoopTiming.Update, token).SuppressCancellationThrow())
            {
                return;
            }
        }
    }

    /// <summary>
    /// タップ位置の RaycastAll 結果から敵を探す。敵より手前に操作可能な UI（ボタン等）があればそちらを優先する。
    /// </summary>
    private bool TryFindTappedEnemySlot(Vector2 screenPosition, List<RaycastResult> raycastResults, out int enemySlot)
    {
        enemySlot = -1;
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            return false;
        }

        raycastResults.Clear();
        eventSystem.RaycastAll(new PointerEventData(eventSystem) { position = screenPosition }, raycastResults);
        for (int i = 0; i < raycastResults.Count; i++)
        {
            GameObject hit = raycastResults[i].gameObject;
            if (hit == null)
            {
                continue;
            }

            if (_commandPanelView.IsPartOfAnySlotButton(hit))
            {
                return false;
            }

            EnemyView enemyView = hit.GetComponentInParent<EnemyView>();
            if (enemyView != null)
            {
                int slot = Array.IndexOf(_spawnedEnemyViews, enemyView);
                if (slot < 0)
                {
                    return false;
                }

                enemySlot = slot;
                return true;
            }

            UnityEngine.UI.Selectable selectable = hit.GetComponentInParent<UnityEngine.UI.Selectable>();
            if (selectable != null && selectable.IsInteractable())
            {
                return false;
            }
        }

        return false;
    }

    private bool IsOutsideTapForCommandCancel(Vector2 screenPosition, int currentSelectedSlot, List<RaycastResult> raycastResults)
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            return true;
        }

        raycastResults.Clear();
        eventSystem.RaycastAll(new PointerEventData(eventSystem) { position = screenPosition }, raycastResults);
        bool attackSelected = IsAttackSkillSlot(currentSelectedSlot);
        for (int i = 0; i < raycastResults.Count; i++)
        {
            GameObject hit = raycastResults[i].gameObject;
            if (_commandPanelView.IsPartOfAnySlotButton(hit))
            {
                return false;
            }

            if (attackSelected && hit != null && hit.GetComponentInParent<EnemyView>() != null)
            {
                return false;
            }
        }

        return true;
    }

    private void BindBattleCameraEnemyTargets()
    {
        if (_battleCamera == null)
        {
            return;
        }

        Transform[] enemyTransforms = new Transform[EnemySlotCount];
        for (int i = 0; i < EnemySlotCount; i++)
        {
            EnemyView view = _spawnedEnemyViews[i];
            enemyTransforms[i] = view != null ? view.transform : null;
        }

        _battleCamera.BindEnemyTargets(enemyTransforms);
    }

    private void ApplyCameraForCommandSlot(int skillSlot)
    {
        if (_battleCamera == null)
        {
            return;
        }

        if (skillSlot < 0 || skillSlot >= _skillSlots.Length)
        {
            _battleCamera.FocusDefault();
            return;
        }

        SkillDataSO skill = _skillSlots[skillSlot];
        if (skill == null)
        {
            _battleCamera.FocusDefault();
            return;
        }

        if (skill.IsTargetedAttack)
        {
            int previewSlot = FindSelectedEnemySlot();
            if (previewSlot < 0)
            {
                previewSlot = ComputeDefaultTargetSlot();
            }

            _battleCamera.FocusEnemy(previewSlot);
            return;
        }

        if (skill.Category == SkillCategory.Heal)
        {
            _battleCamera.FocusPlayer();
            return;
        }

        _battleCamera.FocusDefault();
    }

    /// <summary>
    /// コマンド選択中のスキルに応じて敵またはプレイヤーのターゲットマーカーを表示する。
    /// </summary>
    private void UpdateCommandTargetMarkers(int skillSlot)
    {
        if (skillSlot < 0 || skillSlot >= _skillSlots.Length)
        {
            ClearAllTargetMarkers();
            return;
        }

        SkillDataSO skill = _skillSlots[skillSlot];
        if (skill != null && skill.Category == SkillCategory.Attack && skill.HitsAllTargets)
        {
            ClearPlayerTargetMarker();
            ApplySelectionToAllAliveEnemies();
        }
        else if (skill != null && skill.Category == SkillCategory.Attack)
        {
            ClearPlayerTargetMarker();
            int previewSlot = FindSelectedEnemySlot();
            if (previewSlot < 0)
            {
                previewSlot = ComputeDefaultTargetSlot();
            }

            ApplySelectionToEnemies(previewSlot);
        }
        else if (skill != null && skill.Category == SkillCategory.Heal)
        {
            ClearAllEnemySelection();
            _playerView?.SetTargetMarkerVisible(true);
        }
        else
        {
            ClearAllTargetMarkers();
        }
    }

    private int ResolveAttackTargetSlotForConfirm()
    {
        if (_attackCommandInputMode == AttackCommandInputMode.QuickConfirm)
        {
            return ComputeLeftmostAliveEnemySlot();
        }

        int selected = FindSelectedEnemySlot();
        return selected >= 0 ? selected : ComputeDefaultTargetSlot();
    }

    /// <summary>
    /// 配列インデックスが最も小さい生存敵（画面上の左端想定）。
    /// </summary>
    private int ComputeLeftmostAliveEnemySlot()
    {
        for (int i = 0; i < EnemySlotCount; i++)
        {
            EnemyModel enemyModel = _enemySlots[i];
            if (enemyModel != null && enemyModel.IsAlive())
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>
    /// 前回ターゲット（生存時）→ 未選択ならインデックス最小の生存敵。
    /// </summary>
    private int ComputeDefaultTargetSlot()
    {
        if (_lastTargetSlot >= 0 && _lastTargetSlot < EnemySlotCount)
        {
            EnemyModel preferred = _enemySlots[_lastTargetSlot];
            if (preferred != null && preferred.IsAlive())
            {
                return _lastTargetSlot;
            }
        }

        for (int i = 0; i < EnemySlotCount; i++)
        {
            EnemyModel enemyModel = _enemySlots[i];
            if (enemyModel != null && enemyModel.IsAlive())
            {
                return i;
            }
        }

        return 0;
    }

    private int FindSelectedEnemySlot()
    {
        for (int i = 0; i < EnemySlotCount; i++)
        {
            EnemyModel enemyModel = _enemySlots[i];
            if (enemyModel != null && enemyModel.IsAlive() && enemyModel.IsSelected.Value)
            {
                return i;
            }
        }

        return -1;
    }

    private void ApplySelectionToAllAliveEnemies()
    {
        for (int i = 0; i < EnemySlotCount; i++)
        {
            EnemyModel enemyModel = _enemySlots[i];
            enemyModel?.SetSelected(enemyModel.IsAlive());
        }
    }

    private void ApplySelectionToEnemies(int selectedSlot)
    {
        for (int i = 0; i < EnemySlotCount; i++)
        {
            EnemyModel enemyModel = _enemySlots[i];
            if (enemyModel == null)
            {
                continue;
            }

            enemyModel.SetSelected(i == selectedSlot && enemyModel.IsAlive());
        }
    }

    private enum CommandSelectInputKind
    {
        SelectOnly,
        Confirm,
        Cancel,
        EnemySwitch,
        ConfirmAttackTarget,
    }

    private readonly struct CommandSelectInput
    {
        public CommandSelectInputKind Kind { get; }
        public int Slot { get; }

        private CommandSelectInput(CommandSelectInputKind kind, int slot)
        {
            Kind = kind;
            Slot = slot;
        }

        public static CommandSelectInput SelectOnly(int slot)
        {
            InGameSe.Play(InGameSeKey.UiCommandSelect);
            return new CommandSelectInput(CommandSelectInputKind.SelectOnly, slot);
        }

        public static CommandSelectInput Confirm(int slot)
        {
            InGameSe.Play(InGameSeKey.UiCommandConfirm);
            return new CommandSelectInput(CommandSelectInputKind.Confirm, slot);
        }

        public static CommandSelectInput Cancel()
        {
            InGameSe.Play(InGameSeKey.UiCommandBack);
            return new CommandSelectInput(CommandSelectInputKind.Cancel, -1);
        }

        public static CommandSelectInput EnemySwitch(int slot)
        {
            InGameSe.Play(InGameSeKey.UiTargetSwitch);
            return new CommandSelectInput(CommandSelectInputKind.EnemySwitch, slot);
        }

        public static CommandSelectInput ConfirmAttackTarget(int slot)
        {
            InGameSe.Play(InGameSeKey.UiTargetConfirm);
            return new CommandSelectInput(CommandSelectInputKind.ConfirmAttackTarget, slot);
        }
    }
}
