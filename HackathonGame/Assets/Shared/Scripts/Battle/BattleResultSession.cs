/// <summary>
/// MainScene バトル結果 → ResultScene の受け渡し。
/// </summary>
public static class BattleResultSession
{
    static bool _hasPending;
    static bool _isVictory;
    static string _stageId;
    static bool _hasExpGain;
    static PlayerLevelGainResult _expGain;

    public static void SetPending(bool isVictory, string stageId)
    {
        _hasPending = true;
        _isVictory = isVictory;
        _stageId = stageId;
    }

    /// <summary>バトル中に付与した経験値（Result でバー演出に使う）。</summary>
    public static void SetExpGain(PlayerLevelGainResult expGain)
    {
        _hasExpGain = true;
        _expGain = expGain;
    }

    public static void ClearPending()
    {
        _hasPending = false;
        _stageId = null;
        _hasExpGain = false;
        _expGain = default;
    }

    public static bool TryConsume(out bool isVictory, out string stageId)
    {
        if (!_hasPending)
        {
            isVictory = false;
            stageId = null;
            return false;
        }

        isVictory = _isVictory;
        stageId = _stageId;
        _hasPending = false;
        _stageId = null;
        return true;
    }

    public static bool TryConsumeExpGain(out PlayerLevelGainResult expGain)
    {
        expGain = _expGain;
        bool hadExpGain = _hasExpGain;
        _hasExpGain = false;
        _expGain = default;
        return hadExpGain;
    }
}
