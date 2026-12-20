/// <summary>
/// 経験値付与前後のレベル進行（Result の経験値バー演出で使う）。
/// </summary>
public readonly struct PlayerLevelGainResult
{
    public int PreviousLevel { get; }
    public int PreviousLevelExp { get; }
    public int NewLevel { get; }
    public int NewLevelExp { get; }
    public int GainedExp { get; }

    public PlayerLevelGainResult(
        int previousLevel,
        int previousLevelExp,
        int newLevel,
        int newLevelExp,
        int gainedExp)
    {
        PreviousLevel = previousLevel;
        PreviousLevelExp = previousLevelExp;
        NewLevel = newLevel;
        NewLevelExp = newLevelExp;
        GainedExp = gainedExp;
    }

    public int LevelsGained => NewLevel - PreviousLevel;

    public bool LeveledUp => NewLevel > PreviousLevel;

    public override string ToString()
    {
        return $"+{GainedExp} EXP: Lv{PreviousLevel} ({PreviousLevelExp}) → Lv{NewLevel} ({NewLevelExp})";
    }
}
