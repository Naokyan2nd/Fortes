using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// その日のスキャン結果（各枠のレア度）をランダムに決めて保持する。
/// 枠名はレア度ごとに "SuperRare" / "SuperRare_001" / "Rare" / "Normal_002" … の形式で、
/// StageDefeatedNoiseRegistry・StageStatusFocusSync などが名前からレア度を判定できる。
/// </summary>
public static class StageNoiseRosterState
{
    const string PrefsKey = "OutGame_StageNoiseRoster";
    const char Separator = '|';

    /// <summary>1 枠ごとの SuperRare 抽選確率。</summary>
    public const float SuperRareChance = 0.08f;

    /// <summary>1 枠ごとの Rare 抽選確率（残りは Normal）。</summary>
    public const float RareChance = 0.22f;

    static List<string> s_slotNames;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStaticStateOnPlaySessionStart()
    {
        s_slotNames = null;
    }

    public static bool HasRoster => PlayerPrefs.HasKey(PrefsKey);

    /// <summary>リビール順の枠名（StageNoiseRoster.MaxSlots 件）。未生成なら生成する。</summary>
    public static IReadOnlyList<string> GetSlotNames()
    {
        EnsureLoaded();
        return s_slotNames;
    }

    /// <summary>枠名のリビール順インデックス（0 始まり）。ロスター外なら -1。</summary>
    public static int IndexOf(string noiseChildName)
    {
        if (string.IsNullOrEmpty(noiseChildName))
        {
            return -1;
        }

        EnsureLoaded();
        return s_slotNames.IndexOf(noiseChildName);
    }

    static readonly string[] RarityKeys = { "SuperRare", "Rare", "Normal" };

    /// <summary>
    /// 新しいスキャン結果を抽選する。枠名が変わるため撃破記録もリセットする。
    /// 先頭 3 枠（最初に解放される枠）には SuperRare / Rare / Normal を 1 つずつ順不同で入れ、
    /// 3 枠以上解放されていれば必ず全レア度が揃うようにする。残りの枠は確率で抽選する。
    /// </summary>
    public static void Reroll()
    {
        var rarities = new List<string>(StageNoiseRoster.MaxSlots);
        rarities.AddRange(RarityKeys);
        for (int i = rarities.Count - 1; i > 0; i--)
        {
            int swapIndex = Random.Range(0, i + 1);
            (rarities[i], rarities[swapIndex]) = (rarities[swapIndex], rarities[i]);
        }

        while (rarities.Count < StageNoiseRoster.MaxSlots)
        {
            float roll = Random.value;
            if (roll < SuperRareChance)
            {
                rarities.Add("SuperRare");
            }
            else if (roll < SuperRareChance + RareChance)
            {
                rarities.Add("Rare");
            }
            else
            {
                rarities.Add("Normal");
            }
        }

        var occurrences = new Dictionary<string, int>();
        var names = new List<string>(rarities.Count);
        for (int i = 0; i < rarities.Count; i++)
        {
            occurrences.TryGetValue(rarities[i], out int occurrence);
            names.Add(BuildSlotName(rarities[i], occurrence));
            occurrences[rarities[i]] = occurrence + 1;
        }

        s_slotNames = names;
        PlayerPrefs.SetString(PrefsKey, string.Join(Separator, names));
        PlayerPrefs.Save();
        StageDefeatedNoiseRegistry.ClearAll();
    }

    static string BuildSlotName(string rarityKey, int occurrence)
    {
        return occurrence == 0 ? rarityKey : $"{rarityKey}_{occurrence:000}";
    }

    static void EnsureLoaded()
    {
        if (s_slotNames != null)
        {
            return;
        }

        string raw = PlayerPrefs.GetString(PrefsKey, string.Empty);
        if (!string.IsNullOrEmpty(raw))
        {
            string[] parts = raw.Split(Separator);
            if (parts.Length == StageNoiseRoster.MaxSlots)
            {
                s_slotNames = new List<string>(parts);
                return;
            }
        }

        Reroll();
    }
}

/// <summary>
/// Noises 系コンテナ（ScanScene の Unscanned/ScannedNoises、StageScene の Noises）の子を
/// StageNoiseRosterState の順・レア度に合わせて並べ替える。足りないレア度は同種の子を複製する。
/// 表示順はレア度順（SuperRare → Rare → Normal）。各枠の位置はシーン上の元の並び（1 番目の子の位置 = 1 枠目）を使う。
/// </summary>
public static class StageNoiseRosterLayout
{
    /// <param name="revealedCount">
    /// 先頭から表示される枠数（ScanScene のように先頭 N 件だけ表示するコンテナ用）。
    /// ロスター順で先頭 revealedCount 件を先に、その中をレア度順に並べる。省略時は全体をレア度順に並べる。
    /// </param>
    public static void Apply(Transform container, int revealedCount = int.MaxValue)
    {
        if (container == null)
        {
            return;
        }

        var children = new List<RectTransform>();
        for (int i = 0; i < container.childCount; i++)
        {
            if (container.GetChild(i) is RectTransform rect)
            {
                children.Add(rect);
            }
        }

        if (children.Count == 0)
        {
            return;
        }

        var slotPositions = new List<Vector2>(children.Count);
        var templatesByKey = new Dictionary<string, RectTransform>();
        for (int i = 0; i < children.Count; i++)
        {
            slotPositions.Add(children[i].anchoredPosition);
            string key = StageStatusFocusSync.ResolveStatusKeyFromNoiseName(children[i].name);
            if (key != null && !templatesByKey.ContainsKey(key))
            {
                templatesByKey[key] = children[i];
            }
        }

        IReadOnlyList<string> slotNames = StageNoiseRosterState.GetSlotNames();
        int slotCount = Mathf.Min(slotNames.Count, slotPositions.Count);
        var assigned = new RectTransform[slotCount];
        var used = new HashSet<RectTransform>();

        // 1) 名前が一致する子はそのまま使う。
        for (int i = 0; i < slotCount; i++)
        {
            for (int c = 0; c < children.Count; c++)
            {
                if (!used.Contains(children[c]) && children[c].name == slotNames[i])
                {
                    assigned[i] = children[c];
                    used.Add(children[c]);
                    break;
                }
            }
        }

        // 2) 残りは同じレア度の未使用の子、なければ複製で埋める。
        for (int i = 0; i < slotCount; i++)
        {
            if (assigned[i] != null)
            {
                continue;
            }

            string key = StageStatusFocusSync.ResolveStatusKeyFromNoiseName(slotNames[i]);
            RectTransform pick = null;
            for (int c = 0; c < children.Count; c++)
            {
                if (!used.Contains(children[c])
                    && StageStatusFocusSync.ResolveStatusKeyFromNoiseName(children[c].name) == key)
                {
                    pick = children[c];
                    break;
                }
            }

            if (pick == null && key != null && templatesByKey.TryGetValue(key, out RectTransform template))
            {
                pick = Object.Instantiate(template, container, false);
            }

            if (pick == null)
            {
                Debug.LogWarning($"[StageNoiseRosterLayout] '{container.name}' に '{key}' のテンプレートがありません。");
                continue;
            }

            pick.name = slotNames[i];
            assigned[i] = pick;
            used.Add(pick);
        }

        var order = new List<int>(slotCount);
        for (int i = 0; i < slotCount; i++)
        {
            if (assigned[i] != null)
            {
                order.Add(i);
            }
        }

        order.Sort((a, b) =>
        {
            int revealedCompare = (a < revealedCount ? 0 : 1).CompareTo(b < revealedCount ? 0 : 1);
            if (revealedCompare != 0)
            {
                return revealedCompare;
            }

            int rarityCompare = GetRarityRank(slotNames[a]).CompareTo(GetRarityRank(slotNames[b]));
            return rarityCompare != 0 ? rarityCompare : a.CompareTo(b);
        });

        for (int sibling = 0; sibling < order.Count; sibling++)
        {
            RectTransform rect = assigned[order[sibling]];
            rect.SetSiblingIndex(sibling);
            rect.anchoredPosition = slotPositions[sibling];
        }

        DestroyUnused(children, used);
    }

    static int GetRarityRank(string noiseChildName)
    {
        return StageStatusFocusSync.ResolveStatusKeyFromNoiseName(noiseChildName) switch
        {
            "SuperRare" => 0,
            "Rare" => 1,
            _ => 2,
        };
    }

    static void DestroyUnused(List<RectTransform> children, HashSet<RectTransform> used)
    {
        // 余った子は他スクリプトの Awake で拾われないよう即座に外してから破棄する。
        for (int c = 0; c < children.Count; c++)
        {
            if (used.Contains(children[c]))
            {
                continue;
            }

            children[c].gameObject.SetActive(false);
            children[c].SetParent(null, false);
            Object.Destroy(children[c].gameObject);
        }
    }
}
