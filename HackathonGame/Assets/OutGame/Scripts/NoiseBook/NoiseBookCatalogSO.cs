using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>ノイズのレア度（Stage の Normal / Rare / SuperRare と対応）。</summary>
public enum NoiseRarity
{
    Normal,
    Rare,
    SuperRare,
}

/// <summary>
/// ノイズ図鑑に載せる敵の一覧と表示用テキスト。並び順がそのまま図鑑の並び順になる。
/// </summary>
[CreateAssetMenu(fileName = "NoiseBookCatalog", menuName = "OutGame/Noise Book Catalog")]
public sealed class NoiseBookCatalogSO : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        [SerializeField]
        private EnemyDataSO _enemy;

        [SerializeField]
        private string _displayName;

        [SerializeField]
        private NoiseRarity _rarity;

        [SerializeField]
        [TextArea(2, 5)]
        private string _description;

        [SerializeField]
        private Sprite _portrait;

        public EnemyDataSO Enemy => _enemy;

        public string EnemyId => _enemy != null ? _enemy.EnemyId : null;

        public string DisplayName => _displayName;

        public NoiseRarity Rarity => _rarity;

        public string Description => _description;

        public Sprite Portrait => _portrait;
    }

    [SerializeField]
    private Entry[] _entries;

    public IReadOnlyList<Entry> Entries => _entries ?? Array.Empty<Entry>();
}
