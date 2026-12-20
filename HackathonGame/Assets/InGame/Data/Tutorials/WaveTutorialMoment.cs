/// <summary>
/// ウェーブ内チュートリアルポップアップの表示タイミング。
/// </summary>
public enum WaveTutorialMoment
{
    AfterWaveStart,
    BeforeFirstQte,
    OnEnrageRoundStart,
    /// <summary>全体攻撃スキル（残響）のチャージが初めて完了したプレイヤーターン開始時。</summary>
    OnAllTargetSkillReady,
    /// <summary>ウェーブ 2 ラウンド目のプレイヤーターン開始時（回復の紹介など）。</summary>
    OnSecondRound,
}
