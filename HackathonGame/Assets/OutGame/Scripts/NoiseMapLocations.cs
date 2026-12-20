using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// その日のノイズ（スキャン結果の各枠）が四谷の地図のどこに出たか。
/// 枠の並び（StageNoiseRosterState）から決まるので、Scan と Stage で同じ場所になり、再抽選すると場所も変わる。
/// 位置は地図画像に対する割合（左上 0,0 〜 右下 1,1）。
/// </summary>
public static class NoiseMapLocations
{
    // 奥のもや（上側）にかからず、StageScene で地図を寄せてピンを決まった位置に置ける範囲
    // （StageMapHologramView の拡大率・ピン位置と合わせてある）
    private static readonly Vector2 MinUv = new Vector2(0.2f, 0.43f);
    private static readonly Vector2 MaxUv = new Vector2(0.67f, 0.88f);
    private const float MinSpacing = 0.12f;
    private const int AttemptsPerSlot = 40;

    private static string s_rosterKey;
    private static readonly Dictionary<string, Vector2> s_locations = new Dictionary<string, Vector2>();

    /// <summary>枠名（SuperRare / Rare / Normal_002 …）の地図上の位置。ロスターに無ければ地図の中央。</summary>
    public static Vector2 GetUv(string slotName)
    {
        EnsureBuilt();
        return slotName != null && s_locations.TryGetValue(slotName, out Vector2 uv) ? uv : new Vector2(0.5f, 0.55f);
    }

    /// <summary>リビール順 index の枠の位置。</summary>
    public static Vector2 GetUvAt(int rosterIndex)
    {
        IReadOnlyList<string> names = StageNoiseRosterState.GetSlotNames();
        return rosterIndex >= 0 && rosterIndex < names.Count ? GetUv(names[rosterIndex]) : new Vector2(0.5f, 0.55f);
    }

    private static void EnsureBuilt()
    {
        IReadOnlyList<string> names = StageNoiseRosterState.GetSlotNames();
        string key = string.Join("|", names);
        if (key == s_rosterKey)
        {
            return;
        }

        s_rosterKey = key;
        s_locations.Clear();
        // 同じロスターなら毎回同じ場所になるよう、ロスターから乱数の種を作る
        var random = new System.Random(StableHash(key));
        var placed = new List<Vector2>(names.Count);
        foreach (string name in names)
        {
            Vector2 best = Vector2.zero;
            float bestClearance = -1f;
            for (int attempt = 0; attempt < AttemptsPerSlot; attempt++)
            {
                var candidate = new Vector2(
                    Mathf.Lerp(MinUv.x, MaxUv.x, (float)random.NextDouble()),
                    Mathf.Lerp(MinUv.y, MaxUv.y, (float)random.NextDouble()));
                float clearance = float.MaxValue;
                foreach (Vector2 p in placed)
                {
                    clearance = Mathf.Min(clearance, Vector2.Distance(candidate, p));
                }

                if (clearance > bestClearance)
                {
                    best = candidate;
                    bestClearance = clearance;
                }

                if (clearance >= MinSpacing)
                {
                    break;
                }
            }

            if (bestClearance < 0f)
            {
                // すべて建物の上に当たった（ほぼ無い）ときは範囲の左下へ
                best = new Vector2(MinUv.x, MaxUv.y);
            }

            placed.Add(best);
            s_locations[name] = best;
        }
    }

    // string.GetHashCode は実行ごとに変わり得るので、自前の安定したハッシュを使う
    private static int StableHash(string text)
    {
        unchecked
        {
            int hash = 23;
            foreach (char c in text)
            {
                hash = hash * 31 + c;
            }

            return hash;
        }
    }
}
