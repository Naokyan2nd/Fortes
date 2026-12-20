using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using R3;
using UnityEngine;

/// <summary>
/// 敵インスタンスの生成破棄・撃破処理。
/// </summary>
public sealed partial class InGameManager
{
    /// <summary>
    /// 生成済み敵インスタンスを破棄する。
    /// </summary>
    private void DespawnAllEnemyInstances()
    {
        for (int i = 0; i < _spawnedEnemyViews.Length; i++)
        {
            EnemyView view = _spawnedEnemyViews[i];
            if (view != null)
            {
                Destroy(view.gameObject);
                _spawnedEnemyViews[i] = null;
            }
        }
    }

    private void ClearEnemySlots()
    {
        for (int i = 0; i < EnemySlotCount; i++)
        {
            DisposeEnemyDeathSubscription(i);
            _enemySlots[i]?.Dispose();
            _enemySlots[i] = null;
        }
    }

    /// <summary>
    /// HPが0になったときに敵ビュー（子のUI含む）とモデルを破棄する購読を張る。
    /// </summary>
    /// <param name="slot">スロット。</param>
    /// <param name="model">敵モデル。</param>
    private void BindEnemyDeathWatcher(int slot, EnemyModel model)
    {
        DisposeEnemyDeathSubscription(slot);
        if (model == null)
        {
            return;
        }

        _enemyDeathSubscriptions[slot] = model.CurrentHp
            .Where(hp => hp <= 0)
            .Take(1)
            .Subscribe(_ =>
            {
                RecordNoiseBookDefeat(model.Data);
                RemoveDeadEnemyAtSlot(slot);
            });
    }

    /// <summary>
    /// ノイズ図鑑に遭遇を記録する。チュートリアル用の敵は、見た目が同じ図鑑の敵（NoiseBookId）として記録する。
    /// </summary>
    /// <param name="enemyData">出現した敵。</param>
    private void RecordNoiseBookEncounter(EnemyDataSO enemyData)
    {
        if (enemyData != null)
        {
            NoiseBookRecord.MarkEncountered(enemyData.NoiseBookId);
        }
    }

    /// <summary>ノイズ図鑑に撃破を記録する（チュートリアルの敵も、図鑑の同じ見た目の敵として数える）。</summary>
    /// <param name="enemyData">撃破した敵。</param>
    private void RecordNoiseBookDefeat(EnemyDataSO enemyData)
    {
        if (enemyData != null)
        {
            NoiseBookRecord.AddDefeat(enemyData.NoiseBookId);
        }
    }

    /// <summary>
    /// 敵死亡時の購読を解除する。
    /// </summary>
    /// <param name="slot">スロット。</param>
    private void DisposeEnemyDeathSubscription(int slot)
    {
        if (slot < 0 || slot >= EnemySlotCount)
        {
            return;
        }

        IDisposable disposable = _enemyDeathSubscriptions[slot];
        if (disposable != null)
        {
            disposable.Dispose();
            _enemyDeathSubscriptions[slot] = null;
        }
    }

    /// <summary>
    /// 撃破時に敵オブジェクトをDestroyし、スロットを空にする（再生成は次ウェーブのInstantiateに任せる）。
    /// </summary>
    /// <param name="slot">スロット。</param>
    private void RemoveDeadEnemyAtSlot(int slot)
    {
        if (slot < 0 || slot >= EnemySlotCount)
        {
            return;
        }

        if (_enemySlots[slot] == null)
        {
            return;
        }

        if (_deferEnemyRemoval)
        {
            if (!_pendingEnemyRemovalSlots.Contains(slot))
            {
                _pendingEnemyRemovalSlots.Add(slot);
                NotifyEnemyDefeated(slot);
            }

            return;
        }

        NotifyEnemyDefeated(slot);
        DestroyEnemyAtSlot(slot);
    }

    private void NotifyEnemyDefeated(int slot)
    {
        EnemyModel deadModel = _enemySlots[slot];
        if (deadModel == null)
        {
            return;
        }

        string enemyIdLog = deadModel.Data != null ? deadModel.Data.EnemyId : "?";
        if (_lastTargetSlot == slot)
        {
            _lastTargetSlot = -1;
        }

        ClearAllEnemySelection();
        _log?.Log(InGameLogCategory.Enemy, $"撃破 slot={slot} enemyId={enemyIdLog}");
        InGameSe.Play(InGameSeKey.CombatEnemyDefeat);
    }

    private void DestroyEnemyAtSlot(int slot)
    {
        if (slot < 0 || slot >= EnemySlotCount)
        {
            return;
        }

        if (_enemySlots[slot] == null)
        {
            return;
        }

        DisposeEnemyDeathSubscription(slot);

        EnemyView view = _spawnedEnemyViews[slot];
        if (view != null)
        {
            view.PlayDefeatAndDestroy();
            _spawnedEnemyViews[slot] = null;
        }

        EnemyModel deadModel = _enemySlots[slot];
        deadModel.Dispose();
        _enemySlots[slot] = null;
    }

    private void FlushPendingEnemyRemovals()
    {
        for (int i = 0; i < _pendingEnemyRemovalSlots.Count; i++)
        {
            DestroyEnemyAtSlot(_pendingEnemyRemovalSlots[i]);
        }

        _pendingEnemyRemovalSlots.Clear();
    }

    /// <summary>
    /// 全生存敵のターゲット選択マーカーを消す。
    /// </summary>
    private void ClearAllEnemySelection()
    {
        for (int i = 0; i < EnemySlotCount; i++)
        {
            EnemyModel enemyModel = _enemySlots[i];
            if (enemyModel != null)
            {
                enemyModel.SetSelected(false);
            }
        }
    }

    private void ClearPlayerTargetMarker()
    {
        _playerView?.SetTargetMarkerVisible(false);
    }

    /// <summary>
    /// 敵・プレイヤー双方のターゲットマーカーを消す。
    /// </summary>
    private void ClearAllTargetMarkers()
    {
        ClearAllEnemySelection();
        ClearPlayerTargetMarker();
    }
}
