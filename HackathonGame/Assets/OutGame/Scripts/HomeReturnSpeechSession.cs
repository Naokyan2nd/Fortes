/// <summary>
/// バトル結果を Home に戻ったときのキャラクターの一言へ受け渡す（シーン遷移をまたぐ静的バッファ）。
/// ResultScene で記録し、HomeScene で一度だけ取り出す。
/// </summary>
public static class HomeReturnSpeechSession
{
    private static bool s_hasPending;
    private static bool s_isVictory;

    /// <summary>
    /// 直前のバトルの勝敗を記録する。
    /// </summary>
    /// <param name="isVictory">勝利なら true。</param>
    public static void SetPendingOutcome(bool isVictory)
    {
        s_hasPending = true;
        s_isVictory = isVictory;
    }

    /// <summary>
    /// 記録された勝敗を取り出す（取り出したら消える）。
    /// </summary>
    /// <param name="isVictory">勝利なら true。</param>
    /// <returns>記録があれば true。</returns>
    public static bool TryConsume(out bool isVictory)
    {
        isVictory = s_isVictory;
        if (!s_hasPending)
        {
            return false;
        }

        s_hasPending = false;
        return true;
    }
}
