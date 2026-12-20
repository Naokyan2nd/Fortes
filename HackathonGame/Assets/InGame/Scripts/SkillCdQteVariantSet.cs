using System;
using UnityEngine;

/// <summary>
/// 特定の CD を装備しているときに使う QTE ジングルバリアント一式（曲と譜面はセットで差し替える）。
/// </summary>
[Serializable]
public sealed class SkillCdQteVariantSet
{
    [SerializeField]
    [Tooltip("この CD を装備中は、スキル既定のバリアントの代わりに下のバリアントを使う。")]
    private ItemData _cd;

    [SerializeField]
    [Tooltip("この CD 用の QTE ジングルバリアント（合成クリップ・スクロール・オフセット・タイミング）。")]
    private SkillQteJingleVariant[] _qteVariants;

    /// <summary>対象の CD。</summary>
    public ItemData Cd => _cd;

    /// <summary>この CD 用のバリアント配列。</summary>
    public SkillQteJingleVariant[] QteVariants => _qteVariants;

    /// <summary>指定 ID の CD 向けセットか。</summary>
    public bool Matches(string cdStableId)
    {
        return _cd != null
            && !string.IsNullOrEmpty(cdStableId)
            && OutfitLoadoutManager.GetStableItemId(_cd) == cdStableId;
    }
}
