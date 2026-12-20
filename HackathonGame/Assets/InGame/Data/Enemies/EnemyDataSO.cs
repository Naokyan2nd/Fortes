using UnityEngine;

/// <summary>
/// 敵1種類分のパラメータ。
/// </summary>
[CreateAssetMenu(fileName = "EnemyData", menuName = "InGame/Enemy Data")]
public sealed class EnemyDataSO : ScriptableObject
{
    [SerializeField]
    private string _enemyId;

    [SerializeField]
    private int _maxHp = 30;

    [SerializeField]
    private int _speed = 3;

    [SerializeField]
    private int _attackPower = 5;

    [SerializeField]
    private Sprite _sprite;

    [SerializeField]
    private EnemyView _viewPrefab;

    [SerializeField]
    [Tooltip("図鑑ではこの敵として記録する（チュートリアル用の敵など、見た目が同じ図鑑の敵に数えたいとき）。未設定なら自分自身。")]
    private EnemyDataSO _noiseBookEntry;

    [SerializeField]
    [Min(0f)]
    [Tooltip("0 より大きいと、プレハブのアニメーションの代わりに Sprite をこの高さ（ワールド単位）の静止画で出す。")]
    private float _staticSpriteHeight;

    /// <summary>敵ID。</summary>
    public string EnemyId => _enemyId;

    /// <summary>ノイズ図鑑に記録するときの敵 ID。</summary>
    public string NoiseBookId => _noiseBookEntry != null ? _noiseBookEntry.EnemyId : _enemyId;

    /// <summary>最大HP。</summary>
    public int MaxHp => _maxHp;

    /// <summary>行動順用Speed。</summary>
    public int Speed => _speed;

    /// <summary>プレイヤーへの攻撃力（固定ダメージ）。</summary>
    public int AttackPower => _attackPower;

    /// <summary>表示用スプライト（設定時は生成後にプレハブ上書き）。</summary>
    public Sprite Sprite => _sprite;

    /// <summary>スポーン用プレハブ（EnemyView 必須）。</summary>
    public EnemyView ViewPrefab => _viewPrefab;

    /// <summary>静止画で出すときの高さ（0 ならプレハブの見た目のまま）。</summary>
    public float StaticSpriteHeight => _staticSpriteHeight;

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (_viewPrefab == null)
        {
            Debug.LogWarning($"[EnemyDataSO] ViewPrefab が未設定です: {name}", this);
        }
    }
#endif
}
