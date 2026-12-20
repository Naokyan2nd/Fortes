using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// 静的 SDF フォントアセットに含まれない文字（追加したチュートリアル文など）が豆腐にならないよう、
/// ZenAntique の TTF から動的フォントアセットを作り、TMP 全体のフォールバックに登録する。
/// 足りないグリフは実行時に動的アトラスへ追加される。
/// </summary>
public static class DynamicJapaneseFontFallback
{
    const string FontResourcePath = "Fonts/ZenAntique-Regular";
    const int SamplingPointSize = 75;
    const int AtlasPadding = 9;
    const int AtlasSize = 1024;

    static TMP_FontAsset s_fallbackFontAsset;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void RegisterFallback()
    {
        if (s_fallbackFontAsset != null)
        {
            return;
        }

        Font sourceFont = Resources.Load<Font>(FontResourcePath);
        if (sourceFont == null)
        {
            Debug.LogWarning($"[DynamicJapaneseFontFallback] Resources/{FontResourcePath} が見つかりません。");
            return;
        }

        s_fallbackFontAsset = TMP_FontAsset.CreateFontAsset(
            sourceFont,
            SamplingPointSize,
            AtlasPadding,
            GlyphRenderMode.SDFAA,
            AtlasSize,
            AtlasSize,
            AtlasPopulationMode.Dynamic,
            true);
        if (s_fallbackFontAsset == null)
        {
            Debug.LogWarning("[DynamicJapaneseFontFallback] 動的フォントアセットを作成できませんでした。");
            return;
        }

        s_fallbackFontAsset.name = "ZenAntique-Regular Dynamic Fallback";

        List<TMP_FontAsset> fallbacks = TMP_Settings.fallbackFontAssets;
        if (fallbacks == null)
        {
            fallbacks = new List<TMP_FontAsset>();
            TMP_Settings.fallbackFontAssets = fallbacks;
        }

        if (!fallbacks.Contains(s_fallbackFontAsset))
        {
            fallbacks.Add(s_fallbackFontAsset);
        }
    }
}
