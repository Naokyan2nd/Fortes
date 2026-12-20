using System;
using System.Collections.Generic;
using R3;

/// <summary>図鑑 1 件の収集状態。</summary>
public enum NoiseBookEntryState
{
    /// <summary>まだ出会っていない（? 表示）。</summary>
    Unknown,

    /// <summary>出会ったが倒していない（シルエット表示）。</summary>
    Encountered,

    /// <summary>倒したことがある（すべて表示）。</summary>
    Defeated,
}

/// <summary>図鑑 1 件分の表示データ。</summary>
public readonly struct NoiseBookEntry
{
    public NoiseBookEntry(NoiseBookCatalogSO.Entry catalogEntry, NoiseBookEntryState state, int defeatCount)
    {
        CatalogEntry = catalogEntry;
        State = state;
        DefeatCount = defeatCount;
    }

    public NoiseBookCatalogSO.Entry CatalogEntry { get; }

    public NoiseBookEntryState State { get; }

    public int DefeatCount { get; }
}

/// <summary>
/// ノイズ図鑑の状態（各ノイズの収集状態と選択中の項目）。
/// </summary>
public sealed class NoiseBookModel : IDisposable
{
    private readonly List<NoiseBookEntry> _entries = new List<NoiseBookEntry>();
    private readonly ReactiveProperty<int> _selectedIndex = new ReactiveProperty<int>(0);

    /// <summary>
    /// カタログと収集記録から図鑑を組み立てる。
    /// </summary>
    /// <param name="catalog">図鑑に載せるノイズ一覧。</param>
    public NoiseBookModel(NoiseBookCatalogSO catalog)
    {
        if (catalog == null)
        {
            return;
        }

        foreach (NoiseBookCatalogSO.Entry catalogEntry in catalog.Entries)
        {
            if (catalogEntry == null || catalogEntry.Enemy == null)
            {
                continue;
            }

            string enemyId = catalogEntry.EnemyId;
            int defeatCount = NoiseBookRecord.GetDefeatCount(enemyId);
            NoiseBookEntryState state = defeatCount > 0
                ? NoiseBookEntryState.Defeated
                : NoiseBookRecord.IsEncountered(enemyId)
                    ? NoiseBookEntryState.Encountered
                    : NoiseBookEntryState.Unknown;
            _entries.Add(new NoiseBookEntry(catalogEntry, state, defeatCount));
        }
    }

    public IReadOnlyList<NoiseBookEntry> Entries => _entries;

    /// <summary>選択中の項目インデックス。</summary>
    public ReadOnlyReactiveProperty<int> SelectedIndex => _selectedIndex;

    /// <summary>遭遇済み（シルエット含む）の種類数。</summary>
    public int DiscoveredCount => CountWhere(entry => entry.State != NoiseBookEntryState.Unknown);

    /// <summary>撃破済みの種類数。</summary>
    public int DefeatedCount => CountWhere(entry => entry.State == NoiseBookEntryState.Defeated);

    /// <summary>
    /// 項目を選択する。
    /// </summary>
    /// <param name="index">図鑑の並び順インデックス。範囲外は無視。</param>
    public void Select(int index)
    {
        if (index >= 0 && index < _entries.Count)
        {
            _selectedIndex.Value = index;
        }
    }

    public void Dispose()
    {
        _selectedIndex.Dispose();
    }

    private int CountWhere(Predicate<NoiseBookEntry> predicate)
    {
        int count = 0;
        for (int i = 0; i < _entries.Count; i++)
        {
            if (predicate(_entries[i]))
            {
                count++;
            }
        }

        return count;
    }
}
