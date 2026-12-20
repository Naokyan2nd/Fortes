#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// InGameTutorial に「案内役（レコ）と主人公の会話」UI を構築し、チュートリアル各ステップへ台詞を書き込む。
/// レコはターンテーブル。顔は回るレコードの上に表情ごとの画像を差し替えて出し、トーンアームはヘッドセットマイク風。
/// 既存の TutorialDialogueCanvas はこのツールの生成物なので、作り直し時は置き換える。
/// </summary>
public static class TutorialDialogueSceneSetup
{
    private const string MenuPath = "InGame/Setup Tutorial Dialogue";
    private const string ScenePath = "Assets/Scenes/InGameTutorial.unity";
    private const string CanvasName = "TutorialDialogueCanvas";
    private const string SpriteRoot = "Assets/InGame/Sprites/TutorialDialogue/";
    private const string StepRoot = "Assets/InGame/Data/Tutorials/Steps/";
    private const string FontAssetPath = "Assets/Shared/Fonts/ZenAntique-Regular SDF.asset";
    private const string FrameSpritePath = "Assets/InGame/Sprites/UI/TUTORIAL_.png";

    // ポーズメニュー（300）より下、バトル UI より上
    private const int CanvasSortingOrder = 250;
    private static readonly Vector2 ReferenceResolution = new Vector2(2256f, 1179f);

    // チュートリアルポップアップ・ポーズメニューと同じ配色
    private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.45f);
    private static readonly Color PanelTint = new Color(0.3467147f, 0.2763439f, 0.4339623f, 0.96f);
    private static readonly Color NamePlateTint = new Color(0.55f, 0.36f, 0.72f, 1f);

    // GuideExpression の並びと同じ順
    private static readonly string[] FaceFiles =
    {
        "GUIDE_face_normal.png",
        "GUIDE_face_happy.png",
        "GUIDE_face_surprised.png",
        "GUIDE_face_worried.png",
        "GUIDE_face_serious.png",
        "GUIDE_face_wink.png",
    };

    private static readonly string[] AllSpriteFiles =
    {
        "GUIDE_tt_body.png",
        "GUIDE_tt_record.png",
        "GUIDE_tt_sheen.png",
        "GUIDE_tt_arm.png",
        "GUIDE_holo_field.png",
        "GUIDE_holo_scan.png",
        "GUIDE_face_normal.png",
        "GUIDE_face_blink.png",
        "GUIDE_face_happy.png",
        "GUIDE_face_surprised.png",
        "GUIDE_face_worried.png",
        "GUIDE_face_serious.png",
        "GUIDE_face_wink.png",
        "GUIDE_next.png",
        "HEROINE_bust.png",
    };

    // ターンテーブル画像（1500x1150、build_turntable_sprites の出力）上の位置。UI では 480x368 で表示する
    private static readonly Vector2 TurntablePixels = new Vector2(1500f, 1150f);
    private const float TurntableToUi = 480f / 1500f;
    private static readonly Vector2 TurntablePosition = new Vector2(790f, -230f);
    private static readonly Vector2 RecordCenterPixels = new Vector2(560f, 530f);
    private const float RecordDiameterPixels = 860f;
    private static readonly Vector2 TonearmPixels = new Vector2(288f, 908f);
    private static readonly Vector2 TonearmPivotPixels = new Vector2(209f, 179f);
    private static readonly Vector2 TonearmJointPixels = new Vector2(1240f, 230f);
    // 全息の顔はレコードの中央に浮かべる。後ろに暗い円形の表示面（シアンの縁）を敷き、背景と混ざらないようにする
    private static readonly Vector2 HologramCenterPixels = new Vector2(560f, 520f);
    private static readonly Vector2 HologramFacePixels = new Vector2(720f, 504f);
    private const float HologramFieldDiameterPixels = 760f;

    // 色ずれの残像（マゼンタ・シアン）と、外側の光
    private static readonly Color HologramEchoMagenta = new Color(1f, 0.35f, 0.95f, 0.45f);
    private static readonly Color HologramEchoCyan = new Color(0.4f, 1f, 1f, 0.45f);
    private static readonly Color HologramGlow = new Color(0.55f, 0.95f, 1f, 0.35f);
    private const float HologramGlowScale = 1.14f;

    // Home の立ち絵（830x1820）と同じ比率。顔が画面上寄りに来るよう、足元は画面外
    private const string HeroineFallbackSpritePath = "Assets/OutGame/Sprites/Character/skin_topB_bottomB.png";
    // 半身像：等倍の立ち絵を、腰（立ち絵の y≈820）がちょうど画面下端に来る高さで左端に置く。
    // 腰から下は画面外になり、中央の説明イラストとも重ならない。
    // 立ち絵は 830 幅の左寄りに描かれている（体の中心は x≈335）ので、その分だけ枠を右にずらす
    private static readonly Vector2 HeroineSize = new Vector2(830f, 1820f);
    private static readonly Vector2 HeroineTopLeftOffset = new Vector2(418f, 1179f - 820f);

    // ステップごとの説明図（ゲームの UI 画像から合成したもの）。ポップアップ側の画像も差し替える
    private const string GuideImageRoot = "Assets/InGame/Sprites/Tutorials/";
    private static readonly Dictionary<string, string> GuideImages = new Dictionary<string, string>
    {
        ["command_target"] = "TUTORIAL_guide_command.png",
        ["qte_all_perfect"] = "TUTORIAL_guide_qte.png",
        ["enrage_tips"] = "TUTORIAL_guide_enrage.png",
        ["hadou_intro"] = "TUTORIAL_guide_hadou.png",
        ["heal_intro"] = "TUTORIAL_guide_heal.png",
    };

    // 案内役の名前（レコードプレーヤーなので「レコ」）
    private const string GuideName = "レコ";

    private const TutorialSpeaker G = TutorialSpeaker.Guide;
    private const TutorialSpeaker H = TutorialSpeaker.Heroine;

    private sealed class Style
    {
        public TMP_FontAsset Font;
        public Sprite Frame;
    }

    [MenuItem(MenuPath)]
    public static void SetupTutorialDialogue()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        ImportSprites();
        ImportGuideImages();
        WriteDialogues();

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        BattleTutorialPresenter presenter = Object.FindFirstObjectByType<BattleTutorialPresenter>(FindObjectsInactive.Include);
        if (presenter == null)
        {
            Debug.LogError("[TutorialDialogueSceneSetup] BattleTutorialPresenter が InGameTutorial に見つかりません。");
            return;
        }

        GameObject existing = GameObject.Find(CanvasName);
        if (existing != null)
        {
            Object.DestroyImmediate(existing);
        }

        TutorialDialogueView view = BuildUi();
        if (view == null)
        {
            return;
        }

        CopyIllustrations(view);

        SerializedObject serializedPresenter = new SerializedObject(presenter);
        serializedPresenter.FindProperty("_dialogueView").objectReferenceValue = view;
        serializedPresenter.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = view.gameObject;
        Debug.Log("[TutorialDialogueSceneSetup] InGameTutorial に会話 UI を構築し、台詞を書き込みました。", view);
    }

    /// <summary>会話 UI 用の画像を Sprite として取り込む。</summary>
    public static void ImportSprites()
    {
        foreach (string file in AllSpriteFiles)
        {
            string path = SpriteRoot + file;
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogError($"[TutorialDialogueSceneSetup] 画像が見つかりません: {path}");
                continue;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
        }
    }

    private static void ImportGuideImages()
    {
        var paths = new List<string>();
        foreach (string file in GuideImages.Values)
        {
            paths.Add(GuideImageRoot + file);
        }

        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D TUTORIAL_focus_", new[] { "Assets/InGame/Sprites/Tutorials/Focus" }))
        {
            paths.Add(AssetDatabase.GUIDToAssetPath(guid));
        }

        foreach (string path in paths)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            else
            {
                Debug.LogError($"[TutorialDialogueSceneSetup] 説明図が見つかりません: {path}");
            }
        }
    }

    private static Sprite LoadSprite(string file)
    {
        return AssetDatabase.LoadAssetAtPath<Sprite>(SpriteRoot + file);
    }

    private static TutorialDialogueView BuildUi()
    {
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

        TutorialDialogueView view = BuildDialogue(canvasObject.transform, DimColor);
        if (view == null)
        {
            Object.DestroyImmediate(canvasObject);
        }

        return view;
    }

    /// <summary>
    /// 親（全画面のキャンバス、または全面に広がる子）の下に会話 UI を作り、配線済みの View を返す。
    /// 呼ぶ前にシーンを開いておくこと（開く前に読み込んだアセット参照は失われる）。
    /// </summary>
    /// <param name="parent">会話 UI を置く親。この GameObject に View を付ける。</param>
    /// <param name="dimColor">台詞送りのタップ受けを兼ねる暗幕の色。</param>
    /// <returns>View。フォント・枠画像が見つからなければ null。</returns>
    public static TutorialDialogueView BuildDialogue(Transform parent, Color dimColor)
    {
        Style style = new Style
        {
            Font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath),
            Frame = AssetDatabase.LoadAssetAtPath<Sprite>(FrameSpritePath),
        };
        if (style.Font == null || style.Frame == null)
        {
            Debug.LogError($"[TutorialDialogueSceneSetup] フォントまたはフレーム画像が見つかりません: {FontAssetPath} / {FrameSpritePath}");
            return null;
        }

        TutorialDialogueView view = parent.gameObject.AddComponent<TutorialDialogueView>();

        GameObject root = CreateStretched(parent, "DialogueRoot");
        CanvasGroup group = root.AddComponent<CanvasGroup>();

        // 全面の暗幕＝台詞送りのタップ受け
        GameObject dim = CreateStretched(root.transform, "Dim");
        Image dimImage = dim.AddComponent<Image>();
        dimImage.color = dimColor;
        PopupDismissArea advanceArea = dim.AddComponent<PopupDismissArea>();

        GameObject safeArea = CreateStretched(root.transform, "SafeArea");
        safeArea.AddComponent<SafeAreaFitter>();
        Transform content = safeArea.transform;

        // 説明イラスト（上部）
        GameObject illustrationRoot = CreateChild(content, "Illustration");
        SetRect(illustrationRoot.transform, new Vector2(0f, 170f), new Vector2(780f, 460f));
        AddFrame(illustrationRoot, style.Frame, PanelTint, 2f);
        GameObject illustration = CreateChild(illustrationRoot.transform, "Image");
        SetStretch(illustration.transform, new Vector2(36f, 36f), new Vector2(-36f, -36f));
        Image illustrationImage = AddImage(illustration, null, Color.white);
        illustrationImage.preserveAspect = true;

        // 主人公（左、台詞枠の後ろ）。全身の立ち絵を大きく置き、下半身は画面外に切る
        GameObject heroine = CreateChild(content, "Heroine");
        RectTransform heroineRect = (RectTransform)heroine.transform;
        heroineRect.anchorMin = heroineRect.anchorMax = new Vector2(0f, 1f);
        heroineRect.pivot = new Vector2(0.5f, 1f);
        heroineRect.anchoredPosition = new Vector2(HeroineTopLeftOffset.x, -HeroineTopLeftOffset.y);
        heroineRect.sizeDelta = HeroineSize;
        Image heroineImage = AddImage(heroine, AssetDatabase.LoadAssetAtPath<Sprite>(HeroineFallbackSpritePath), Color.white);
        heroineImage.preserveAspect = true;

        // 台詞枠（下部）
        GameObject box = CreateChild(content, "MessageBox");
        // 主人公（右端 x≈-450）とレコ（左端 x≈560）の間に収め、どちらにも被らないようにする
        SetRect(box.transform, new Vector2(45f, -415f), new Vector2(970f, 320f));
        AddFrame(box, style.Frame, PanelTint, 2f);

        GameObject namePlate = CreateChild(box.transform, "NamePlate");
        RectTransform namePlateRect = (RectTransform)namePlate.transform;
        namePlateRect.anchorMin = namePlateRect.anchorMax = new Vector2(0f, 1f);
        namePlateRect.pivot = new Vector2(0f, 0.5f);
        namePlateRect.anchoredPosition = new Vector2(60f, 4f);
        namePlateRect.sizeDelta = new Vector2(280f, 76f);
        AddFrame(namePlate, style.Frame, NamePlateTint, 4f);
        TextMeshProUGUI nameText = CreateText(namePlate.transform, "Name", GuideName, style, 40f, FontStyles.Bold, TextAlignmentOptions.Center);
        SetStretch(nameText.transform, Vector2.zero, Vector2.zero);

        TextMeshProUGUI bodyText = CreateText(box.transform, "Body", "", style, 44f, FontStyles.Normal, TextAlignmentOptions.TopLeft);
        SetStretch(bodyText.transform, new Vector2(70f, 40f), new Vector2(-90f, -56f));
        bodyText.lineSpacing = 12f;

        GameObject next = CreateChild(box.transform, "NextIndicator");
        RectTransform nextRect = (RectTransform)next.transform;
        nextRect.anchorMin = nextRect.anchorMax = new Vector2(1f, 0f);
        nextRect.anchoredPosition = new Vector2(-62f, 50f);
        nextRect.sizeDelta = new Vector2(48f, 36f);
        AddImage(next, LoadSprite("GUIDE_next.png"), new Color(1f, 0.8f, 1f, 1f));

        // 案内役ターンテーブル（右、台詞枠の横）。本体 → 回るレコード（顔はその子）→ 回らない光沢 → マイク型アーム
        GameObject guide = CreateChild(content, "Guide");
        SetRect(guide.transform, TurntablePosition, TurntablePixels * TurntableToUi);
        AddImage(CreateStretched(guide.transform, "Body"), LoadSprite("GUIDE_tt_body.png"), Color.white);

        float recordSize = RecordDiameterPixels * TurntableToUi;
        Vector2 recordPosition = TurntablePixelToUi(RecordCenterPixels);
        GameObject record = CreateChild(guide.transform, "Record");
        SetRect(record.transform, recordPosition, new Vector2(recordSize, recordSize));
        AddImage(record, LoadSprite("GUIDE_tt_record.png"), Color.white);
        GameObject sheen = CreateChild(guide.transform, "Sheen");
        SetRect(sheen.transform, recordPosition, new Vector2(recordSize, recordSize));
        AddImage(sheen, LoadSprite("GUIDE_tt_sheen.png"), Color.white);

        // 全息の表示面（暗い円＋シアンの縁）。光は上へではなく、レコードからまっすぐ手前に浮かぶ
        float fieldSize = HologramFieldDiameterPixels * TurntableToUi;
        GameObject field = CreateChild(guide.transform, "HologramField");
        SetRect(field.transform, TurntablePixelToUi(HologramCenterPixels), new Vector2(fieldSize, fieldSize));
        Image beamImage = AddImage(field, LoadSprite("GUIDE_holo_field.png"), Color.white);

        GameObject tonearm = CreateChild(guide.transform, "Tonearm");
        RectTransform tonearmRect = (RectTransform)tonearm.transform;
        tonearmRect.anchorMin = tonearmRect.anchorMax = new Vector2(0.5f, 0.5f);
        tonearmRect.pivot = new Vector2(TonearmPivotPixels.x / TonearmPixels.x, 1f - TonearmPivotPixels.y / TonearmPixels.y);
        tonearmRect.anchoredPosition = TurntablePixelToUi(TonearmJointPixels);
        tonearmRect.sizeDelta = TonearmPixels * TurntableToUi;
        AddImage(tonearm, LoadSprite("GUIDE_tt_arm.png"), Color.white);

        // 全息の顔（回らない）。スキャンラインは顔の形で切り抜く
        GameObject hologram = CreateChild(guide.transform, "Hologram");
        SetRect(hologram.transform, TurntablePixelToUi(HologramCenterPixels), HologramFacePixels * TurntableToUi);
        CanvasGroup hologramGroup = hologram.AddComponent<CanvasGroup>();
        hologramGroup.blocksRaycasts = false;
        hologramGroup.interactable = false;
        Image glow = AddImage(CreateStretched(hologram.transform, "Glow"), LoadSprite(FaceFiles[0]), HologramGlow);
        glow.rectTransform.localScale = Vector3.one * HologramGlowScale;
        Image echoMagenta = AddImage(CreateStretched(hologram.transform, "EchoMagenta"), LoadSprite(FaceFiles[0]), HologramEchoMagenta);
        Image echoCyan = AddImage(CreateStretched(hologram.transform, "EchoCyan"), LoadSprite(FaceFiles[0]), HologramEchoCyan);
        GameObject face = CreateStretched(hologram.transform, "Face");
        Image faceImage = AddImage(face, LoadSprite(FaceFiles[0]), Color.white);
        face.AddComponent<Mask>().showMaskGraphic = true;
        // スキャンラインは 1 周期ぶん縦に長くして、流しても途切れないようにする（画像は 256px に 8px 周期）
        float scanPeriod = HologramFacePixels.y * TurntableToUi * 8f / 256f;
        GameObject scan = CreateStretched(face.transform, "Scanlines");
        ((RectTransform)scan.transform).offsetMin = new Vector2(0f, -scanPeriod);
        AddImage(scan, LoadSprite("GUIDE_holo_scan.png"), Color.white);

        SerializedObject serializedView = new SerializedObject(view);
        serializedView.FindProperty("_root").objectReferenceValue = root;
        serializedView.FindProperty("_canvasGroup").objectReferenceValue = group;
        serializedView.FindProperty("_advanceArea").objectReferenceValue = advanceArea;
        serializedView.FindProperty("_guideRoot").objectReferenceValue = guide.transform;
        serializedView.FindProperty("_guideFace").objectReferenceValue = faceImage;
        serializedView.FindProperty("_leftArm").objectReferenceValue = null;
        serializedView.FindProperty("_rightArm").objectReferenceValue = null;
        serializedView.FindProperty("_record").objectReferenceValue = record.transform;
        serializedView.FindProperty("_tonearm").objectReferenceValue = tonearmRect;
        serializedView.FindProperty("_bobPixels").floatValue = 4f;
        serializedView.FindProperty("_guideName").stringValue = GuideName;
        serializedView.FindProperty("_hologram").objectReferenceValue = hologram.transform;
        serializedView.FindProperty("_hologramGroup").objectReferenceValue = hologramGroup;
        serializedView.FindProperty("_hologramBeam").objectReferenceValue = beamImage;
        serializedView.FindProperty("_hologramScanlines").objectReferenceValue = scan.transform;
        serializedView.FindProperty("_scanlinePeriodPixels").floatValue = scanPeriod;
        SerializedProperty echoes = serializedView.FindProperty("_hologramEchoes");
        echoes.arraySize = 3;
        echoes.GetArrayElementAtIndex(0).objectReferenceValue = glow;
        echoes.GetArrayElementAtIndex(1).objectReferenceValue = echoMagenta;
        echoes.GetArrayElementAtIndex(2).objectReferenceValue = echoCyan;
        SerializedProperty faces = serializedView.FindProperty("_faceSprites");
        faces.arraySize = FaceFiles.Length;
        for (int i = 0; i < FaceFiles.Length; i++)
        {
            faces.GetArrayElementAtIndex(i).objectReferenceValue = LoadSprite(FaceFiles[i]);
        }

        serializedView.FindProperty("_blinkSprite").objectReferenceValue = LoadSprite("GUIDE_face_blink.png");
        serializedView.FindProperty("_heroineImage").objectReferenceValue = heroineImage;
        serializedView.FindProperty("_namePlate").objectReferenceValue = namePlate;
        serializedView.FindProperty("_nameText").objectReferenceValue = nameText;
        serializedView.FindProperty("_bodyText").objectReferenceValue = bodyText;
        serializedView.FindProperty("_nextIndicator").objectReferenceValue = next;
        serializedView.FindProperty("_illustrationRoot").objectReferenceValue = illustrationRoot;
        serializedView.FindProperty("_illustrationImage").objectReferenceValue = illustrationImage;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        root.SetActive(false);
        return view;
    }

    /// <summary>既存ポップアップのステップ別イラストを、会話 UI の上部パネル用にコピーする。</summary>
    private static void CopyIllustrations(TutorialDialogueView view)
    {
        BattleTutorialPopupView popup = Object.FindFirstObjectByType<BattleTutorialPopupView>(FindObjectsInactive.Include);
        if (popup == null)
        {
            Debug.LogWarning("[TutorialDialogueSceneSetup] BattleTutorialPopupView が無いため、説明イラストはコピーしません。");
            return;
        }

        SerializedProperty bindings = new SerializedObject(popup).FindProperty("_stepIllustrationBindings");
        SerializedObject serializedView = new SerializedObject(view);
        SerializedProperty target = serializedView.FindProperty("_stepIllustrations");
        target.arraySize = 0;
        for (int i = 0; i < bindings.arraySize; i++)
        {
            SerializedProperty binding = bindings.GetArrayElementAtIndex(i);
            Image image = binding.FindPropertyRelative("_image").objectReferenceValue as Image;
            string stepId = binding.FindPropertyRelative("_stepId").stringValue;
            if (image != null && GuideImages.TryGetValue(stepId, out string guideFile))
            {
                Sprite guide = AssetDatabase.LoadAssetAtPath<Sprite>(GuideImageRoot + guideFile);
                if (guide != null)
                {
                    image.sprite = guide;
                    image.preserveAspect = true;
                    EditorUtility.SetDirty(image);
                }
            }

            if (image == null || image.sprite == null)
            {
                continue;
            }

            target.arraySize++;
            SerializedProperty element = target.GetArrayElementAtIndex(target.arraySize - 1);
            element.FindPropertyRelative("StepId").stringValue = binding.FindPropertyRelative("_stepId").stringValue;
            element.FindPropertyRelative("Sprite").objectReferenceValue = image.sprite;
        }

        serializedView.ApplyModifiedPropertiesWithoutUndo();
    }

    // 台詞ごとの説明図（1 枚に 1 つの要素、文字なし）。台詞はその図の要素を説明する
    private const string FocusImageRoot = "Assets/InGame/Sprites/Tutorials/Focus/TUTORIAL_focus_";

    private static void WriteDialogues()
    {
        WriteDialogue("TutorialStep_CommandTarget.asset", new[]
        {
            Line(G, GuideExpression.Happy, "さあ、初陣だよ。ボクが流す音楽に乗って戦うんだ。"),
            Line(G, GuideExpression.Normal, "これが攻撃ボタン。1回タップで選んで、もう1回タップで攻撃が決まるよ。", "attack_button"),
            Line(G, GuideExpression.Serious, "攻撃を選んでいる間に敵をタップすると、この印がついて狙いを変えられるんだ。", "target"),
            Line(G, GuideExpression.Wink, "ボタン以外をタップすれば、選び直しもできるからね。"),
            Line(H, GuideExpression.Happy, "……わかった。やってみる。"),
        });
        WriteDialogue("TutorialStep_QteAllPerfect.asset", new[]
        {
            Line(G, GuideExpression.Serious, "攻撃すると、ノーツが左から右へ流れてくる。ボクが流すリズムに合わせてね。", "note_flow"),
            Line(G, GuideExpression.Normal, "ノーツがこの枠に重なった瞬間にタップするんだ。", "judge"),
            Line(G, GuideExpression.Happy, "ぴったりならPerfect！ 倍率がどんどん上がっていくよ。", "perfect"),
            Line(G, GuideExpression.Worried, "でもMissすると、稼いだ倍率が打ち消されちゃう。", "miss"),
            Line(G, GuideExpression.Happy, "全部Perfectで ALL PERFECT！ 攻撃・回復・残響の効果が大きくアップするよ！", "all_perfect"),
            Line(H, GuideExpression.Normal, "……聴き慣れた曲なら、外さない。"),
        });
        WriteDialogue("TutorialStep_EnrageTips.asset", new[]
        {
            Line(G, GuideExpression.Surprised, "大変だ、ノイズが狂暴化した！", "enrage"),
            Line(G, GuideExpression.Worried, "狂暴化したノイズは、3ターンごとに攻撃力が1段階上がっていくよ。", "enrage_up"),
            Line(H, GuideExpression.Worried, "……長引かせると不利、ってこと。"),
            Line(G, GuideExpression.Serious, "そのとおり。素早く浄化しよう。"),
        });
        WriteDialogue("TutorialStep_Hadou.asset", new[]
        {
            Line(G, GuideExpression.Happy, "残響ボタンが光ってる！ 攻撃か回復を2回すると、こうしてチャージされるんだ。", "hadou_button"),
            Line(G, GuideExpression.Normal, "残響は敵全体を攻撃するスキル。ノーツの種類が増えるから覚えてね。", "hadou_button"),
            Line(G, GuideExpression.Serious, "上に矢印がついたノーツは、押したらそのまま指を払って！", "flick"),
            Line(G, GuideExpression.Normal, "帯の先に矢印があるノーツは、押し続けて、最後に払うんだ。", "hold_flick"),
            Line(H, GuideExpression.Normal, "……指一本で、十分。"),
        });
        WriteDialogue("TutorialStep_Heal.asset", new[]
        {
            Line(G, GuideExpression.Worried, "ダメージを受けているね。回復を使ってみよう。"),
            Line(G, GuideExpression.Normal, "これが回復ボタン。2回タップするとHPを回復できるよ。", "heal_button"),
            Line(G, GuideExpression.Serious, "回復のノーツは帯つき。枠に重なったら押して、帯の終わりまで離さないで！", "hold"),
            Line(G, GuideExpression.Worried, "途中で離すと判定が下がっちゃうから気をつけて。", "hold"),
        });
        AssetDatabase.SaveAssets();
    }

    private static (TutorialSpeaker speaker, GuideExpression expression, string text, string image) Line(
        TutorialSpeaker speaker,
        GuideExpression expression,
        string text,
        string image = null)
    {
        return (speaker, expression, text, image);
    }

    private static void WriteDialogue(
        string assetFile,
        (TutorialSpeaker speaker, GuideExpression expression, string text, string image)[] lines)
    {
        BattleTutorialStepSO step = AssetDatabase.LoadAssetAtPath<BattleTutorialStepSO>(StepRoot + assetFile);
        if (step == null)
        {
            Debug.LogError($"[TutorialDialogueSceneSetup] ステップが見つかりません: {StepRoot + assetFile}");
            return;
        }

        SerializedObject serialized = new SerializedObject(step);
        SerializedProperty dialogue = serialized.FindProperty("_dialogue");
        dialogue.arraySize = lines.Length;
        for (int i = 0; i < lines.Length; i++)
        {
            SerializedProperty element = dialogue.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("_speaker").enumValueIndex = (int)lines[i].speaker;
            element.FindPropertyRelative("_expression").enumValueIndex = (int)lines[i].expression;
            element.FindPropertyRelative("_text").stringValue = lines[i].text;
            Sprite illustration = null;
            if (!string.IsNullOrEmpty(lines[i].image))
            {
                illustration = AssetDatabase.LoadAssetAtPath<Sprite>(FocusImageRoot + lines[i].image + ".png");
                if (illustration == null)
                {
                    Debug.LogError($"[TutorialDialogueSceneSetup] 説明図が見つかりません: {FocusImageRoot + lines[i].image}.png");
                }
            }

            element.FindPropertyRelative("_illustration").objectReferenceValue = illustration;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(step);
    }

    // ターンテーブル画像の画素位置（左上原点）を、Guide 中心からの UI 座標に直す
    private static Vector2 TurntablePixelToUi(Vector2 pixel)
    {
        return new Vector2(pixel.x - TurntablePixels.x * 0.5f, TurntablePixels.y * 0.5f - pixel.y) * TurntableToUi;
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
        SetStretch(go.transform, Vector2.zero, Vector2.zero);
        return go;
    }

    private static void SetStretch(Transform transform, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rect = (RectTransform)transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static void SetRect(Transform transform, Vector2 position, Vector2 size)
    {
        RectTransform rect = (RectTransform)transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static Image AddImage(GameObject go, Sprite sprite, Color color)
    {
        Image image = go.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>TUTORIAL_ フレームを九分割で貼る（枠が太すぎないよう倍率で細くする）。</summary>
    private static void AddFrame(GameObject go, Sprite frame, Color tint, float borderShrink)
    {
        Image image = AddImage(go, frame, tint);
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = borderShrink;
    }

    private static TextMeshProUGUI CreateText(
        Transform parent,
        string objectName,
        string text,
        Style style,
        float fontSize,
        FontStyles fontStyle,
        TextAlignmentOptions alignment)
    {
        GameObject go = CreateChild(parent, objectName);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.font = style.Font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = fontStyle;
        tmp.color = Color.white;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;
        return tmp;
    }
}
#endif
