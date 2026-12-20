#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 全 iPhone（16:9 の SE から 19.5:9 の Pro Max まで）向けに、各シーンの画面の当て方を揃える。
/// ・Canvas の拡縮を Expand（基準解像度が必ず画面内に収まる）にする。今の 19.5:9 端末では見え方は変わらない。
///   QTE・バトル結果の Canvas は手で調整された見え方を変えないよう対象外。
/// ・全画面の背景・暗幕に CoverScreenRect を付け、画面の余りまで覆うようにする（子を持つ画像は対象外）。
/// ・バトルのカメラに CameraAspectFitter を付け、横幅の狭い端末で左右が切れないようにする。
/// 何度実行しても同じ結果になる。
/// </summary>
public static class IPhoneScreenAdaptationSetup
{
    private const string MenuPath = "Tools/Apply iPhone Screen Adaptation";

    private static readonly string[] ScenePaths =
    {
        "Assets/Scenes/TitleScene.unity",
        "Assets/Scenes/HomeScene.unity",
        "Assets/Scenes/StageScene.unity",
        "Assets/Scenes/ScanScene.unity",
        "Assets/Scenes/OutfitScene.unity",
        "Assets/Scenes/CraftScene.unity",
        "Assets/Scenes/NoiseBookScene.unity",
        "Assets/Scenes/ResultScene.unity",
        "Assets/Scenes/MainScene.unity",
        "Assets/Scenes/InGameTutorial.unity",
    };

    private static readonly string[] BattleScenePaths =
    {
        "Assets/Scenes/MainScene.unity",
        "Assets/Scenes/InGameTutorial.unity",
    };

    // 見え方を手で合わせてある Canvas（拡縮を変えると今の端末での見た目が変わる）
    private static readonly HashSet<string> KeepScalerCanvases = new HashSet<string> { "QTECanvas", "ResultCanvas" };

    // 基準解像度に対してこれ以上の大きさなら全画面の背景とみなす
    private const float FullScreenRatio = 0.9f;

    [MenuItem(MenuPath)]
    public static void Apply()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        var report = new StringBuilder("[IPhoneScreenAdaptationSetup]\n");
        foreach (string path in ScenePaths)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            int scalers = 0;
            int backgrounds = 0;
            int cameras = 0;
            var skipped = new List<string>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (CanvasScaler scaler in root.GetComponentsInChildren<CanvasScaler>(true))
                {
                    if (ApplyScaler(scaler))
                    {
                        scalers++;
                    }

                    Canvas canvas = scaler.GetComponent<Canvas>();
                    if (canvas != null && canvas.renderMode != RenderMode.WorldSpace)
                    {
                        backgrounds += CoverBackgrounds(scaler, skipped);
                    }
                }

                if (System.Array.IndexOf(BattleScenePaths, path) >= 0)
                {
                    foreach (Camera camera in root.GetComponentsInChildren<Camera>(true))
                    {
                        if (!camera.TryGetComponent(out CameraAspectFitter _))
                        {
                            camera.gameObject.AddComponent<CameraAspectFitter>();
                            cameras++;
                        }
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            report.AppendLine($"{scene.name}: Canvas {scalers} / 背景 {backgrounds} / カメラ {cameras}"
                + (skipped.Count > 0 ? $"（子を持つため背景の拡大を見送り: {string.Join(", ", skipped)}）" : string.Empty));
        }

        Debug.Log(report.ToString());
    }

    private static bool ApplyScaler(CanvasScaler scaler)
    {
        if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize
            || KeepScalerCanvases.Contains(scaler.gameObject.name)
            || scaler.screenMatchMode == CanvasScaler.ScreenMatchMode.Expand)
        {
            return false;
        }

        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        EditorUtility.SetDirty(scaler);
        return true;
    }

    /// <summary>
    /// Canvas 内の全画面の背景・暗幕に CoverScreenRect を付け、画面の余りまで覆うようにする。
    /// 子を持つ画像（子の配置がその大きさに依存するもの）は対象外。
    /// </summary>
    private static int CoverBackgrounds(CanvasScaler scaler, List<string> skipped)
    {
        Vector2 reference = scaler.referenceResolution;
        int count = 0;
        foreach (Image image in scaler.GetComponentsInChildren<Image>(true))
        {
            RectTransform rect = image.rectTransform;
            bool stretched = rect.anchorMin == Vector2.zero && rect.anchorMax == Vector2.one;
            bool fullScreen = !stretched
                && rect.anchorMin == rect.anchorMax
                && rect.sizeDelta.x >= reference.x * FullScreenRatio
                && rect.sizeDelta.y >= reference.y * FullScreenRatio;
            if (!fullScreen || image.GetComponentInParent<Canvas>() != scaler.GetComponent<Canvas>())
            {
                continue;
            }

            if (rect.childCount > 0 || IsArtworkBaseOfComposition(rect, scaler))
            {
                skipped.Add(image.name);
                continue;
            }

            if (!image.TryGetComponent(out CoverScreenRect _))
            {
                image.gameObject.AddComponent<CoverScreenRect>();
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// ポップアップ内の一枚絵のように、後ろの兄弟（人物・影など）が絵の上に位置を合わせて重ねてある画像か。
    /// 拡大すると重ねた絵とずれるので対象外にする（Canvas 直下の画面背景は対象のまま）。
    /// </summary>
    private static bool IsArtworkBaseOfComposition(RectTransform rect, CanvasScaler scaler)
    {
        Transform parent = rect.parent;
        if (parent == null || parent == scaler.transform)
        {
            return false;
        }

        for (int i = rect.GetSiblingIndex() + 1; i < parent.childCount; i++)
        {
            if (parent.GetChild(i).GetComponent<Graphic>() != null)
            {
                return true;
            }
        }

        return false;
    }
}
#endif
