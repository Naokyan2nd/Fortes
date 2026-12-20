#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// HomeScene に初回紹介の会話（主人公とレコ）を構築し、HomeSceneManager に配線する。
/// 台詞枠・レコ・主人公はチュートリアルの会話 UI と同じものを使う。
/// 既存の HomeIntroDialogueCanvas はこのツールの生成物なので、作り直し時は置き換える。
/// </summary>
public static class HomeIntroDialogueSetup
{
    private const string MenuPath = "OutGame/Setup Home Intro Dialogue";
    private const string ScenePath = "Assets/Scenes/HomeScene.unity";
    private const string CanvasName = "HomeIntroDialogueCanvas";
    private const string FontAssetPath = "Assets/Shared/Fonts/ZenAntique-Regular SDF.asset";
    private const string FrameSpritePath = "Assets/InGame/Sprites/UI/TUTORIAL_.png";

    // Home の通常画面（0）・メニュー（400）より上
    private const int CanvasSortingOrder = 500;
    private static readonly Vector2 ReferenceResolution = new Vector2(2256f, 1179f);

    // 後ろの Home が見えるよう、薄めの暗幕にする
    private static readonly Color DialogueDimColor = new Color(0f, 0f, 0f, 0.35f);
    private static readonly Color SkipTint = new Color(0.3467147f, 0.2763439f, 0.4339623f, 0.9f);

    [MenuItem(MenuPath)]
    public static void SetupHomeIntroDialogue()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        Build();
    }

    /// <summary>バッチモード（-executeMethod）用。保存確認を出さずに構築する。</summary>
    public static void SetupFromCommandLine()
    {
        Build();
    }

    private static void Build()
    {
        TutorialDialogueSceneSetup.ImportSprites();

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        // シーンを開いた後に読み込む（開く前の参照は失われる）
        Sprite frame = AssetDatabase.LoadAssetAtPath<Sprite>(FrameSpritePath);
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (frame == null || font == null)
        {
            Debug.LogError("[HomeIntroDialogueSetup] 枠画像・フォントのいずれかが見つかりません。");
            return;
        }

        HomeSceneManager homeManager = Object.FindFirstObjectByType<HomeSceneManager>(FindObjectsInactive.Include);
        if (homeManager == null)
        {
            Debug.LogError("[HomeIntroDialogueSetup] HomeSceneManager が HomeScene に見つかりません。");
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
        HomeIntroDialogueView view = canvasObject.AddComponent<HomeIntroDialogueView>();

        GameObject dialogueObject = CreateStretched(canvasObject.transform, "Dialogue");
        TutorialDialogueView dialogue = TutorialDialogueSceneSetup.BuildDialogue(dialogueObject.transform, DialogueDimColor);
        if (dialogue == null)
        {
            Object.DestroyImmediate(canvasObject);
            return;
        }

        // スキップ（会話のタップ受けより手前）。ノッチ・角丸に隠れないよう Safe Area の右上に置く
        GameObject skipArea = CreateStretched(canvasObject.transform, "SkipSafeArea");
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
        serializedView.FindProperty("_dialogue").objectReferenceValue = dialogue;
        serializedView.FindProperty("_skipButton").objectReferenceValue = skipButton;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        SerializedObject serializedManager = new SerializedObject(homeManager);
        serializedManager.FindProperty("homeIntroDialogue").objectReferenceValue = view;
        serializedManager.ApplyModifiedPropertiesWithoutUndo();

        skip.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = canvasObject;
        Debug.Log("[HomeIntroDialogueSetup] HomeScene に初回紹介の会話を構築しました。", canvasObject);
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
