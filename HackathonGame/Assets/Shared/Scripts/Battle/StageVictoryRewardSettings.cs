using System;
using UnityEngine;

/// <summary>
/// ステージ種別ごとにクリア時に付与する報酬量（HomeSceneManager Inspector で調整）。
/// </summary>
[Serializable]
public sealed class StageVictoryRewardSettings
{
    [Header("SuperRare Stage Clear")]
    [SerializeField] private BattleRewardCounts _superRareStageVictory = new(5, 5, 0);

    [Header("Rare Stage Clear")]
    [SerializeField] private BattleRewardCounts _rareStageVictory = new(0, 5, 5);

    [Header("Normal Stage Clear")]
    [SerializeField] private BattleRewardCounts _normalStageVictory = new(0, 0, 5);

    [Header("EXP")]
    [SerializeField] [Min(0)] private int _superRareStageVictoryExp = 300;
    [SerializeField] [Min(0)] private int _rareStageVictoryExp = 150;
    [SerializeField] [Min(0)] private int _normalStageVictoryExp = 60;
    [Tooltip("Granted only on the first tutorial clear.")]
    [SerializeField] [Min(0)] private int _tutorialStageVictoryExp = 40;
    [SerializeField] [Min(0)] private int _defeatExp;

    public BattleRewardCounts SuperRareStageVictory => _superRareStageVictory;
    public BattleRewardCounts RareStageVictory => _rareStageVictory;
    public BattleRewardCounts NormalStageVictory => _normalStageVictory;

    public static StageVictoryRewardSettings CreateDefaults()
    {
        return new StageVictoryRewardSettings();
    }

    public BattleRewardCounts GetVictoryRewardsForStageId(string stageId)
    {
        if (TutorialStageIds.IsTutorialStageId(stageId))
        {
            return default;
        }

        if (stageId == StageBattleStageIds.SuperRareStage)
        {
            return _superRareStageVictory;
        }

        if (stageId == StageBattleStageIds.RareStage)
        {
            return _rareStageVictory;
        }

        return _normalStageVictory;
    }

    public int GetBattleExpForStageId(string stageId, bool isVictory)
    {
        if (!isVictory)
        {
            return Mathf.Max(0, _defeatExp);
        }

        if (TutorialStageIds.IsTutorialStageId(stageId))
        {
            return Mathf.Max(0, _tutorialStageVictoryExp);
        }

        if (stageId == StageBattleStageIds.SuperRareStage)
        {
            return Mathf.Max(0, _superRareStageVictoryExp);
        }

        if (stageId == StageBattleStageIds.RareStage)
        {
            return Mathf.Max(0, _rareStageVictoryExp);
        }

        return Mathf.Max(0, _normalStageVictoryExp);
    }

    public void CopyFrom(StageVictoryRewardSettings other)
    {
        if (other == null)
        {
            return;
        }

        _superRareStageVictory = other._superRareStageVictory;
        _rareStageVictory = other._rareStageVictory;
        _normalStageVictory = other._normalStageVictory;
        _superRareStageVictoryExp = other._superRareStageVictoryExp;
        _rareStageVictoryExp = other._rareStageVictoryExp;
        _normalStageVictoryExp = other._normalStageVictoryExp;
        _tutorialStageVictoryExp = other._tutorialStageVictoryExp;
        _defeatExp = other._defeatExp;
    }
}
