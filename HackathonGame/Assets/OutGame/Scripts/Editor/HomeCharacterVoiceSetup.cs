#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// キャラクターのボイス・字幕を設定する。
/// Home：タップ反応（HomeCharacterTapReaction）の台詞と、バトルから戻ったときの勝敗の台詞（HomeReturnGreeting）。
/// しゃべるのは Home だけ（以前のバージョンが ResultScene に追加したものは取り除く）。
/// ボイスは VOICEVOX（冥鳴ひまり）で生成した Assets/OutGame/Audio/HomeVoice/{category}_{n}.wav。
/// 台詞とボイスは同じ番号で対応させる（CharacterSpeechPlayer が同じ番号で取り出す）。
/// </summary>
public static class HomeCharacterVoiceSetup
{
    private const string MenuPath = "OutGame/Setup Home Character Voice";
    private const string HomeScenePath = "Assets/Scenes/HomeScene.unity";
    private const string ResultScenePath = "Assets/Scenes/ResultScene.unity";
    private const string VoiceDir = "Assets/OutGame/Audio/HomeVoice";
    // 字幕枠：チュートリアル吹き出しと同じ枠（紺地＋ピンク→青のグラデ枠）を Home ボタン風に斜めにする
    private const string FrameSpritePath = "Assets/InGame/Sprites/UI/TUTORIAL_.png";
    private const string FontPath = "Assets/Shared/Fonts/ZenAntique-Regular SDF.asset";
    private const string BubbleName = "CharacterSpeechBubble";
    private const string LiveRigResourceDir = "Assets/Resources/HomeCharacterLive";

    private static readonly Vector2 BubbleSize = new Vector2(760f, 128f);
    private static readonly Color FrameColor = new Color(1f, 1f, 1f, 0.94f);
    private const float FrameSkew = 0.25f;

    // 字幕枠の右上を置く点：立ち絵に対する割合（上端から 35% ＝お腹の下、中心から少し左）→ 枠はキャラクターの左下に出る
    private const float BellyFromTop = 0.35f;
    private const float BellyLeftOfCenter = 0.08f;
    // 画面端から最低限あける余白（参照解像度の単位）
    private const float ScreenMargin = 60f;

    public static readonly string[] HeadPatLines =
    {
        "……なに？　頭、なでたいの？",
        "ふふ、くすぐったい。",
        "……ちょっとだけなら、いいよ。",
    };

    public static readonly string[] BodyPokeLines =
    {
        "どうしたの？　ノイズ、浄化しに行く？",
        "準備なら、できてるよ。",
        "今日は、どこまで歩いたの？",
    };

    public static readonly string[] DizzyLines =
    {
        "ちょ、ちょっと……つつきすぎ！",
        "もう……目が回っちゃう。",
        "……それ以上は、怒るよ？",
    };

    public static readonly string[] ShyLines =
    {
        "……っ！　ど、どこ触ってるの。",
        "ちょっと……そこは、だめ。",
        "……もう。そういうの、ほんとにやめて。",
    };

    public static readonly string[] VictoryLines =
    {
        "……終わり。ノイズ、浄化できたよ。",
        "ふぅ……思ったより、楽だったね。",
        "……勝った。ちょっと、休ませて。",
    };

    public static readonly string[] DefeatLines =
    {
        "……ごめん。次は、負けない。",
        "……今日は、ここまでにしよう。",
        "ノイズ、まだ残ってる……また行こう。",
    };

    [MenuItem(MenuPath)]
    public static void Setup()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        ConfigureMouthFrameImports();
        SetupHome();
        RemoveFromResult();
    }

    private static void SetupHome()
    {
        Scene scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        HomeCharacterTapReaction reaction = EnsureTapReaction();
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (reaction == null || font == null)
        {
            Debug.LogError("[HomeCharacterVoiceSetup] Home のキャラクター（Character）またはフォントが見つかりません。");
            return;
        }

        CharacterSpeechPlayer speech = BuildSpeech(reaction.transform, font);

        SerializedObject serialized = new SerializedObject(reaction);
        AssignClips(serialized.FindProperty("headPatClips"), "headpat", HeadPatLines.Length);
        AssignClips(serialized.FindProperty("bodyPokeClips"), "poke", BodyPokeLines.Length);
        AssignClips(serialized.FindProperty("dizzyClips"), "dizzy", DizzyLines.Length);
        AssignClips(serialized.FindProperty("shyClips"), "shy", ShyLines.Length);
        AssignLines(serialized.FindProperty("headPatLines"), HeadPatLines);
        AssignLines(serialized.FindProperty("bodyPokeLines"), BodyPokeLines);
        AssignLines(serialized.FindProperty("dizzyLines"), DizzyLines);
        AssignLines(serialized.FindProperty("shyLines"), ShyLines);
        serialized.FindProperty("speech").objectReferenceValue = speech;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        // バトルから戻ったときの勝敗の一言（同じ字幕枠・口パクを使う）
        if (!reaction.TryGetComponent(out HomeReturnGreeting greeting))
        {
            greeting = Undo.AddComponent<HomeReturnGreeting>(reaction.gameObject);
        }

        SerializedObject serializedGreeting = new SerializedObject(greeting);
        serializedGreeting.FindProperty("speech").objectReferenceValue = speech;
        serializedGreeting.FindProperty("homeSceneManager").objectReferenceValue =
            Object.FindFirstObjectByType<HomeSceneManager>(FindObjectsInactive.Include);
        AssignClips(serializedGreeting.FindProperty("victoryClips"), "victory", VictoryLines.Length);
        AssignClips(serializedGreeting.FindProperty("defeatClips"), "defeat", DefeatLines.Length);
        AssignLines(serializedGreeting.FindProperty("victoryLines"), VictoryLines);
        AssignLines(serializedGreeting.FindProperty("defeatLines"), DefeatLines);
        serializedGreeting.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[HomeCharacterVoiceSetup] Home のキャラクターにボイスと字幕を設定しました。", reaction);
    }

    /// <summary>
    /// 以前のバージョンのこのツールが ResultScene の Character に付けた話し役・勝敗ボイス・字幕枠を取り除く
    /// （勝敗の一言は Home に戻ってからしゃべるため）。このツールが追加したもの以外には触れない。
    /// </summary>
    private static void RemoveFromResult()
    {
        Scene scene = EditorSceneManager.OpenScene(ResultScenePath, OpenSceneMode.Single);
        GameObject character = GameObject.Find("Character");
        if (character == null)
        {
            return;
        }

        bool changed = false;
        Transform bubble = character.transform.parent != null ? character.transform.parent.Find(BubbleName) : null;
        if (bubble != null)
        {
            Undo.DestroyObjectImmediate(bubble.gameObject);
            changed = true;
        }

        if (character.TryGetComponent(out CharacterSpeechPlayer speech))
        {
            Undo.DestroyObjectImmediate(speech);
            changed = true;
        }

        // 削除済みの ResultCharacterVoice（スクリプトが無くなったコンポーネント）
        if (GameObjectUtility.RemoveMonoBehavioursWithMissingScript(character) > 0)
        {
            changed = true;
        }

        if (changed)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[HomeCharacterVoiceSetup] ResultScene から以前追加したボイス・字幕枠を取り除きました。");
        }
    }

    /// <summary>キャラクターに話し役（CharacterSpeechPlayer）を付け、字幕枠を作って結びつける。</summary>
    private static CharacterSpeechPlayer BuildSpeech(Transform characterRoot, TMP_FontAsset font)
    {
        if (!characterRoot.TryGetComponent(out CharacterSpeechPlayer speech))
        {
            speech = Undo.AddComponent<CharacterSpeechPlayer>(characterRoot.gameObject);
        }

        (RectTransform bubbleRoot, TMP_Text bubbleText) = BuildBubble(characterRoot, font);
        SerializedObject serialized = new SerializedObject(speech);
        serialized.FindProperty("bubbleRoot").objectReferenceValue = bubbleRoot;
        serialized.FindProperty("bubbleText").objectReferenceValue = bubbleText;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return speech;
    }

    /// <summary>
    /// タップ反応は HomeSceneManager が実行時に Character へ AddComponent するため、編集時のシーンには無い。
    /// 同じ規則（homeCharacterRoot、無ければ "Character"）で対象を探して先に付けておく
    /// （実行時は GetComponent で既存のものが使われる）。
    /// </summary>
    private static HomeCharacterTapReaction EnsureTapReaction()
    {
        HomeCharacterTapReaction existing = Object.FindFirstObjectByType<HomeCharacterTapReaction>(FindObjectsInactive.Include);
        if (existing != null)
        {
            return existing;
        }

        Transform root = null;
        HomeSceneManager manager = Object.FindFirstObjectByType<HomeSceneManager>(FindObjectsInactive.Include);
        if (manager != null)
        {
            root = new SerializedObject(manager).FindProperty("homeCharacterRoot").objectReferenceValue as Transform;
        }

        if (root == null)
        {
            GameObject character = GameObject.Find("Character");
            root = character != null ? character.transform : null;
        }

        return root != null ? Undo.AddComponent<HomeCharacterTapReaction>(root.gameObject) : null;
    }

    private static void AssignClips(SerializedProperty property, string category, int count)
    {
        List<AudioClip> clips = new List<AudioClip>();
        for (int i = 1; i <= count; i++)
        {
            string path = $"{VoiceDir}/{category}_{i}.wav";
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null)
            {
                Debug.LogError($"[HomeCharacterVoiceSetup] ボイスが見つかりません: {path}");
            }

            clips.Add(clip);
        }

        property.arraySize = clips.Count;
        for (int i = 0; i < clips.Count; i++)
        {
            property.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
        }
    }

    private static void AssignLines(SerializedProperty property, string[] lines)
    {
        property.arraySize = lines.Length;
        for (int i = 0; i < lines.Length; i++)
        {
            property.GetArrayElementAtIndex(i).stringValue = lines[i];
        }
    }

    /// <summary>
    /// キャラクター（Character）の兄弟として、キャラクターの真下に字幕枠を作る。
    /// キャラクターの子にすると、タップ反応が「表示中の立ち絵」と誤認するため外に置く。
    /// </summary>
    private static (RectTransform root, TMP_Text text) BuildBubble(Transform characterRoot, TMP_FontAsset font)
    {
        Transform parent = characterRoot.parent;
        Transform existing = parent.Find(BubbleName);
        if (existing != null)
        {
            Object.DestroyImmediate(existing.gameObject);
        }

        GameObject root = new GameObject(BubbleName, typeof(RectTransform));
        root.transform.SetParent(parent, false);
        root.transform.SetSiblingIndex(characterRoot.GetSiblingIndex() + 1);
        RectTransform rootRect = (RectTransform)root.transform;
        rootRect.anchorMin = rootRect.anchorMax = new Vector2(0.5f, 0.5f);
        // 右上の角をお腹の左下あたりに合わせ、枠をキャラクターの左下に出す（拡大演出もそこを起点にする）
        rootRect.pivot = new Vector2(1f, 1f);
        rootRect.sizeDelta = BubbleSize;
        rootRect.anchoredPosition = ClampInsideScreen(ResolveBellyPoint(characterRoot, parent), parent);

        Image frame = CreateImage(root.transform, "Frame", AssetDatabase.LoadAssetAtPath<Sprite>(FrameSpritePath));
        frame.type = Image.Type.Sliced;
        frame.color = FrameColor;
        frame.gameObject.AddComponent<UISkew>().skewX = FrameSkew;
        RectTransform frameRect = frame.rectTransform;
        frameRect.anchorMin = Vector2.zero;
        frameRect.anchorMax = Vector2.one;
        frameRect.offsetMin = Vector2.zero;
        frameRect.offsetMax = Vector2.zero;

        GameObject textObject = new GameObject("Text", typeof(RectTransform));
        textObject.transform.SetParent(root.transform, false);
        RectTransform textRect = (RectTransform)textObject.transform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(60f, 14f);
        textRect.offsetMax = new Vector2(-60f, -14f);
        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.fontSize = 42f;
        text.fontStyle = FontStyles.Bold;
        text.color = Color.white;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.enableAutoSizing = true;
        text.fontSizeMin = 30f;
        text.fontSizeMax = 42f;
        text.text = HeadPatLines[0];

        foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>(true))
        {
            graphic.raycastTarget = false;
        }

        root.SetActive(false);
        return (rootRect, text);
    }

    /// <summary>表示中の立ち絵（最初のアクティブな Image 子）のお腹の下・少し左の点を、字幕枠の親の座標系で返す。</summary>
    private static Vector2 ResolveBellyPoint(Transform characterRoot, Transform bubbleParent)
    {
        for (int i = 0; i < characterRoot.childCount; i++)
        {
            Transform child = characterRoot.GetChild(i);
            if (child.gameObject.activeSelf && child.TryGetComponent(out Image _) && child is RectTransform variant)
            {
                Rect rect = variant.rect;
                Vector2 local = new Vector2(rect.center.x - rect.width * BellyLeftOfCenter, rect.yMax - rect.height * BellyFromTop);
                return bubbleParent.InverseTransformPoint(variant.TransformPoint(local));
            }
        }

        return bubbleParent.InverseTransformPoint(characterRoot.position);
    }

    /// <summary>
    /// 字幕枠（右上基準）が画面の左端からはみ出さないよう、右上の点を右へずらす。
    /// 横幅は CanvasScaler の参照解像度（横基準でスケールするため実機でも同じ幅）で判定する。
    /// </summary>
    private static Vector2 ClampInsideScreen(Vector2 topRight, Transform parent)
    {
        CanvasScaler scaler = parent.GetComponentInParent<CanvasScaler>();
        if (scaler == null)
        {
            return topRight;
        }

        float halfWidth = scaler.referenceResolution.x * 0.5f;
        float minRight = -halfWidth + ScreenMargin + BubbleSize.x;
        float maxRight = halfWidth - ScreenMargin;
        topRight.x = Mathf.Clamp(topRight.x, minRight, maxRight);
        return topRight;
    }

    /// <summary>
    /// 口パク用の mouth_half / mouth_open を、同じフォルダの mouth.png と同じ取り込み設定にする
    /// （ピクセル密度などが違うと差し替え時に大きさがずれるため）。
    /// </summary>
    private static void ConfigureMouthFrameImports()
    {
        // 照れ反応の頬の赤み（全衣装共通、色はコードで付ける）
        if (AssetImporter.GetAtPath(LiveRigResourceDir + "/blush.png") is TextureImporter blush
            && (blush.textureType != TextureImporterType.Sprite || blush.mipmapEnabled))
        {
            blush.textureType = TextureImporterType.Sprite;
            blush.spriteImportMode = SpriteImportMode.Single;
            blush.mipmapEnabled = false;
            blush.alphaIsTransparency = true;
            blush.SaveAndReimport();
        }

        foreach (string folder in AssetDatabase.GetSubFolders(LiveRigResourceDir))
        {
            if (!(AssetImporter.GetAtPath(folder + "/mouth.png") is TextureImporter source))
            {
                continue;
            }

            TextureImporterSettings settings = new TextureImporterSettings();
            source.ReadTextureSettings(settings);
            foreach (string frame in new[] { "mouth_half", "mouth_open" })
            {
                if (AssetImporter.GetAtPath($"{folder}/{frame}.png") is TextureImporter target)
                {
                    target.SetTextureSettings(settings);
                    target.textureCompression = source.textureCompression;
                    target.SaveAndReimport();
                }
            }
        }
    }

    private static Image CreateImage(Transform parent, string objectName, Sprite sprite)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        return image;
    }
}
#endif
