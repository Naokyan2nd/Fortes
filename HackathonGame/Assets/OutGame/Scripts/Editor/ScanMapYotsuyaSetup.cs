#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ScanScene の背景地図（MapBright / MapDark）を、コモレ四谷を中心にした周辺地図に差し替える。
/// 地図は OpenStreetMap のデータから描いたもの（© OpenStreetMap contributors、クレジットに記載）。
/// StageScene が使う元の地図画像はそのまま残す。
/// </summary>
public static class ScanMapYotsuyaSetup
{
    private const string MenuPath = "OutGame/Setup Scan Map (Yotsuya)";
    private const string ScenePath = "Assets/Scenes/ScanScene.unity";
    private const string BrightPath = "Assets/OutGame/Sprites/StageScene/Scan/SCAN_map_yotsuya_bright.png";
    private const string DarkPath = "Assets/OutGame/Sprites/StageScene/Scan/SCAN_map_yotsuya_dark.png";

    [MenuItem(MenuPath)]
    public static void Setup()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        ImportAsSprite(BrightPath);
        ImportAsSprite(DarkPath);

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Sprite bright = AssetDatabase.LoadAssetAtPath<Sprite>(BrightPath);
        Sprite dark = AssetDatabase.LoadAssetAtPath<Sprite>(DarkPath);
        if (bright == null || dark == null)
        {
            Debug.LogError($"[ScanMapYotsuyaSetup] 地図画像が見つかりません: {BrightPath} / {DarkPath}");
            return;
        }

        int replaced = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Image image in root.GetComponentsInChildren<Image>(true))
            {
                Sprite sprite = image.gameObject.name == "MapBright" ? bright
                    : image.gameObject.name == "MapDark" ? dark
                    : null;
                if (sprite == null)
                {
                    continue;
                }

                image.sprite = sprite;
                EditorUtility.SetDirty(image);
                replaced++;
            }
        }

        if (replaced == 0)
        {
            Debug.LogError("[ScanMapYotsuyaSetup] ScanScene に MapBright / MapDark が見つかりません。");
            return;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[ScanMapYotsuyaSetup] ScanScene の地図を四谷の地図に差し替えました（{replaced} 枚）。");
    }

    private static void ImportAsSprite(string path)
    {
        if (AssetImporter.GetAtPath(path) is TextureImporter importer)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 4096;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
    }
}
#endif
