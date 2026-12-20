using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// ノイズ図鑑の収集記録（遭遇済みの敵 ID と、敵 ID ごとの撃破数）。PlayerPrefs に保存する。
/// StageDefeatedNoiseRegistry（その日のスキャン枠の撃破状態・再抽選でリセット）とは別に、永続的に積み上げる。
/// </summary>
public static class NoiseBookRecord
{
    private const string EncounteredKey = "NoiseBook_Encountered";
    private const string DefeatCountsKey = "NoiseBook_DefeatCounts";
    private const char EntrySeparator = '|';
    private const char CountSeparator = ':';

    /// <summary>
    /// 敵 ID を遭遇済みとして記録する。
    /// </summary>
    /// <param name="enemyId">EnemyDataSO.EnemyId。</param>
    public static void MarkEncountered(string enemyId)
    {
        if (!IsValidId(enemyId))
        {
            return;
        }

        HashSet<string> encountered = LoadEncountered();
        if (encountered.Add(enemyId))
        {
            SaveEncountered(encountered);
        }
    }

    /// <summary>
    /// 敵 ID の撃破数を 1 増やす（遭遇済みにもする）。
    /// </summary>
    /// <param name="enemyId">EnemyDataSO.EnemyId。</param>
    public static void AddDefeat(string enemyId)
    {
        if (!IsValidId(enemyId))
        {
            return;
        }

        MarkEncountered(enemyId);
        Dictionary<string, int> counts = LoadDefeatCounts();
        counts.TryGetValue(enemyId, out int count);
        counts[enemyId] = count + 1;
        SaveDefeatCounts(counts);
    }

    /// <summary>遭遇済みか。</summary>
    public static bool IsEncountered(string enemyId)
    {
        return IsValidId(enemyId) && LoadEncountered().Contains(enemyId);
    }

    /// <summary>撃破数（未撃破は 0）。</summary>
    public static int GetDefeatCount(string enemyId)
    {
        if (!IsValidId(enemyId))
        {
            return 0;
        }

        return LoadDefeatCounts().TryGetValue(enemyId, out int count) ? count : 0;
    }

    /// <summary>デバッグ用：記録をすべて消す。</summary>
    public static void ClearAll()
    {
        PlayerPrefs.DeleteKey(EncounteredKey);
        PlayerPrefs.DeleteKey(DefeatCountsKey);
        PlayerPrefs.Save();
    }

    // 区切り文字を含む ID は保存形式を壊すため記録しない
    private static bool IsValidId(string enemyId)
    {
        return !string.IsNullOrEmpty(enemyId)
            && enemyId.IndexOf(EntrySeparator) < 0
            && enemyId.IndexOf(CountSeparator) < 0;
    }

    private static HashSet<string> LoadEncountered()
    {
        HashSet<string> result = new HashSet<string>();
        string raw = PlayerPrefs.GetString(EncounteredKey, string.Empty);
        foreach (string id in raw.Split(EntrySeparator))
        {
            if (!string.IsNullOrEmpty(id))
            {
                result.Add(id);
            }
        }

        return result;
    }

    private static void SaveEncountered(HashSet<string> encountered)
    {
        PlayerPrefs.SetString(EncounteredKey, string.Join(EntrySeparator.ToString(), encountered));
        PlayerPrefs.Save();
    }

    private static Dictionary<string, int> LoadDefeatCounts()
    {
        Dictionary<string, int> result = new Dictionary<string, int>();
        string raw = PlayerPrefs.GetString(DefeatCountsKey, string.Empty);
        foreach (string entry in raw.Split(EntrySeparator))
        {
            int separatorIndex = entry.IndexOf(CountSeparator);
            if (separatorIndex <= 0)
            {
                continue;
            }

            string id = entry.Substring(0, separatorIndex);
            if (int.TryParse(entry.Substring(separatorIndex + 1), out int count) && count > 0)
            {
                result[id] = count;
            }
        }

        return result;
    }

    private static void SaveDefeatCounts(Dictionary<string, int> counts)
    {
        StringBuilder builder = new StringBuilder();
        foreach (KeyValuePair<string, int> pair in counts)
        {
            if (builder.Length > 0)
            {
                builder.Append(EntrySeparator);
            }

            builder.Append(pair.Key).Append(CountSeparator).Append(pair.Value);
        }

        PlayerPrefs.SetString(DefeatCountsKey, builder.ToString());
        PlayerPrefs.Save();
    }
}
