#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// TitleScene に初回プロローグ（裏東京が赤く染まり、レコードプレーヤーがレコとして起動する）を構築し、TitleSceneManager に配線する。
/// 台詞枠・スマホ・主人公はチュートリアルの会話 UI と同じものを使う。
/// 既存の PrologueCanvas はこのツールの生成物なので、作り直し時は置き換える。
/// </summary>
public static class PrologueCutsceneSetup
{
    private const string MenuPath = "OutGame/Setup Prologue Cutscene";
    private const string ScenePath = "Assets/Scenes/TitleScene.unity";
    private const string CanvasName = "PrologueCanvas";
    private const string TitleSpriteRoot = "Assets/OutGame/Sprites/TitleScene/";
    private const string NoiseSpriteRoot = "Assets/OutGame/Sprites/NoiseBook/";
    private const string GlitchSePath = "Assets/OutGame/Audio/prologue_glitch_se.wav";
    private const string FontAssetPath = "Assets/Shared/Fonts/ZenAntique-Regular SDF.asset";
    private const string FrameSpritePath = "Assets/InGame/Sprites/UI/TUTORIAL_.png";

    // タイトルの通常画面（0）より上、開始演出（3000）より下
    private const int CanvasSortingOrder = 50;
    private static readonly Vector2 ReferenceResolution = new Vector2(2256f, 1179f);

    // 背景を見せたいので、チュートリアルより薄い暗幕にする
    private static readonly Color DialogueDimColor = new Color(0f, 0f, 0f, 0.18f);
    private static readonly Color SkipTint = new Color(0.3467147f, 0.2763439f, 0.4339623f, 0.9f);

    [MenuItem(MenuPath)]
    public static void SetupPrologue()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        TutorialDialogueSceneSetup.ImportSprites();

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        // シーンを開いた後に読み込む（開く前の参照は失われる）
        Sprite normalBackground = AssetDatabase.LoadAssetAtPath<Sprite>(TitleSpriteRoot + "NormalBackground.jpeg");
        Sprite errorBackground = AssetDatabase.LoadAssetAtPath<Sprite>(TitleSpriteRoot + "ErrorBackground.jpeg");
        Sprite frame = AssetDatabase.LoadAssetAtPath<Sprite>(FrameSpritePath);
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (normalBackground == null || errorBackground == null || frame == null || font == null)
        {
            Debug.LogError("[PrologueCutsceneSetup] 背景・枠画像・フォントのいずれかが見つかりません。");
            return;
        }

        TitleSceneManager titleManager = Object.FindFirstObjectByType<TitleSceneManager>(FindObjectsInactive.Include);
        if (titleManager == null)
        {
            Debug.LogError("[PrologueCutsceneSetup] TitleSceneManager が TitleScene に見つかりません。");
            return;
        }

        GameObject existing = GameObject.Find(CanvasName);
        if (existing != null)
        {
            Object.DestroyImmediate(existing);
        }

        GameObject canvasObject = new GameObject(
            CanvasName,
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasSortingOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        // 基準解像度が必ず画面内に収まるようにする（16:9 の SE でも 19.5:9 でも欠けない）
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        PrologueCutsceneView view = canvasObject.AddComponent<PrologueCutsceneView>();

        GameObject root = CreateStretched(canvasObject.transform, "PrologueRoot");
        AddImage(CreateStretched(root.transform, "Black"), null, Color.black);

        // 背景・ノイズ・エフェクト（揺れる層。黒からフェードインする）
        GameObject stage = CreateStretched(root.transform, "Stage");
        CanvasGroup group = stage.AddComponent<CanvasGroup>();
        GameObject background = CreateStretched(stage.transform, "Background");
        CreateCover(background.transform, "Normal", normalBackground);
        Image errorImage = CreateCover(background.transform, "Error", errorBackground);
        errorImage.color = new Color(1f, 1f, 1f, 0f);

        CyberDustGraphic dust = CreateStretched(stage.transform, "Dust").AddComponent<CyberDustGraphic>();
        dust.raycastTarget = false;

        GameObject noiseRoot = CreateStretched(stage.transform, "Noises");
        RectTransform[] noises =
        {
            CreateNoise(noiseRoot.transform, "NOISEBOOK_noise_white.png", new Vector2(-180f, 290f), 340f),
            CreateNoise(noiseRoot.transform, "NOISEBOOK_noise_black.png", new Vector2(200f, 380f), 250f),
            CreateNoise(noiseRoot.transform, "NOISEBOOK_noise_green.png", new Vector2(80f, 90f), 200f),
        };

        GlitchBarsGraphic glitch = CreateStretched(stage.transform, "Glitch").AddComponent<GlitchBarsGraphic>();
        glitch.raycastTarget = false;
        Image redFlash = AddImage(CreateStretched(stage.transform, "RedFlash"), null, new Color(1f, 0.1f, 0.15f, 0f));

        // 会話（チュートリアルと同じ UI）
        GameObject dialogueObject = CreateStretched(root.transform, "Dialogue");
        TutorialDialogueView dialogue = TutorialDialogueSceneSetup.BuildDialogue(dialogueObject.transform, DialogueDimColor);
        if (dialogue == null)
        {
            Object.DestroyImmediate(canvasObject);
            return;
        }

        // スキップ（会話のタップ受けより手前）
        // ノッチ・角丸に隠れないよう Safe Area の右上に置く
        GameObject skipArea = CreateStretched(root.transform, "SkipSafeArea");
        skipArea.AddComponent<SafeAreaFitter>();
        GameObject skip = CreateChild(skipArea.transform, "SkipButton");
        RectTransform skipRect = (RectTransform)skip.transform;
        skipRect.anchorMin = skipRect.anchorMax = new Vector2(1f, 1f);
        skipRect.anchoredPosition = new Vector2(-150f, -70f);
        skipRect.sizeDelta = new Vector2(240f, 84f);
        Image skipImage = AddImage(skip, frame, SkipTint);
        skipImage.type = Image.Type.Sliced;
        skipImage.pixelsPerUnitMultiplier = 4f;
        skipImage.raycastTarget = true;
        Button skipButton = skip.AddComponent<Button>();
        skipButton.targetGraphic = skipImage;
        GameObject skipLabel = CreateStretched(skip.transform, "Label");
        TextMeshProUGUI skipText = skipLabel.AddComponent<TextMeshProUGUI>();
        skipText.font = font;
        skipText.text = "SKIP";
        skipText.fontSize = 40f;
        skipText.fontStyle = FontStyles.Bold;
        skipText.alignment = TextAlignmentOptions.Center;
        skipText.color = Color.white;
        skipText.raycastTarget = false;

        SerializedObject serializedView = new SerializedObject(view);
        serializedView.FindProperty("_root").objectReferenceValue = root;
        serializedView.FindProperty("_canvasGroup").objectReferenceValue = group;
        serializedView.FindProperty("_stage").objectReferenceValue = stage.transform;
        serializedView.FindProperty("_background").objectReferenceValue = background.transform;
        serializedView.FindProperty("_errorBackground").objectReferenceValue = errorImage;
        serializedView.FindProperty("_redFlash").objectReferenceValue = redFlash;
        serializedView.FindProperty("_dust").objectReferenceValue = dust;
        serializedView.FindProperty("_glitch").objectReferenceValue = glitch;
        SerializedProperty noiseProperty = serializedView.FindProperty("_noises");
        noiseProperty.arraySize = noises.Length;
        for (int i = 0; i < noises.Length; i++)
        {
            noiseProperty.GetArrayElementAtIndex(i).objectReferenceValue = noises[i];
        }

        serializedView.FindProperty("_dialogue").objectReferenceValue = dialogue;
        serializedView.FindProperty("_skipButton").objectReferenceValue = skipButton;
        serializedView.FindProperty("_glitchSe").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(GlitchSePath);
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        SerializedObject serializedManager = new SerializedObject(titleManager);
        serializedManager.FindProperty("prologue").objectReferenceValue = view;
        serializedManager.ApplyModifiedPropertiesWithoutUndo();

        root.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = canvasObject;
        Debug.Log("[PrologueCutsceneSetup] TitleScene にプロローグを構築しました。", canvasObject);
    }

    private static RectTransform CreateNoise(Transform parent, string file, Vector2 position, float width)
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(NoiseSpriteRoot + file);
        GameObject go = CreateChild(parent, file.Replace(".png", string.Empty));
        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        float aspect = sprite != null ? sprite.rect.height / sprite.rect.width : 1f;
        rect.sizeDelta = new Vector2(width, width * aspect);
        AddImage(go, sprite, Color.white);
        return rect;
    }

    /// <summary>画面を覆うように（はみ出しは切る）背景を置く。</summary>
    private static Image CreateCover(Transform parent, string objectName, Sprite sprite)
    {
        GameObject go = CreateChild(parent, objectName);
        Image image = AddImage(go, sprite, Color.white);
        AspectRatioFitter fitter = go.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fitter.aspectRatio = sprite.rect.width / sprite.rect.height;
        return image;
    }

    private static GameObject CreateChild(Transform parent, string objectName)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    private static GameObject CreateStretched(Transform parent, string objectName)
    {
        GameObject go = CreateChild(parent, objectName);
        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return go;
    }

    private static Image AddImage(GameObject go, Sprite sprite, Color color)
    {
        Image image = go.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }
}
#endif
