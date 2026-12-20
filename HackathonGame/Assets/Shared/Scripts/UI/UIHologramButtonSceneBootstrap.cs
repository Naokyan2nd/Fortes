using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// シーンを読み込んだら、そのシーンのボタンすべてに <see cref="UIHologramButton"/> を付ける。
/// Start で生成されるボタンもあるので、1 フレーム後にもう一度見る。
/// 衣装画面は落ち着いた見た目にしたいので対象外。
/// </summary>
public static class UIHologramButtonSceneBootstrap
{
    private static readonly HashSet<string> ExcludedSceneNames = new HashSet<string>
    {
        SceneNames.Outfit,
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyToScene(scene);

        var hostObject = new GameObject(nameof(UIHologramButtonSceneBootstrap) + "_LateRefresh");
        hostObject.hideFlags = HideFlags.HideAndDontSave;
        hostObject.AddComponent<LateRefreshHost>().Begin(scene);
    }

    private static void ApplyToScene(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded || ExcludedSceneNames.Contains(scene.name))
        {
            return;
        }

        Button[] buttons = Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            if (button != null && button.gameObject.scene == scene)
            {
                UIHologramButton.TryAttach(button);
            }
        }
    }

    private sealed class LateRefreshHost : MonoBehaviour
    {
        private Scene _scene;

        public void Begin(Scene scene)
        {
            _scene = scene;
            StartCoroutine(RefreshNextFrame());
        }

        private IEnumerator RefreshNextFrame()
        {
            yield return null;
            ApplyToScene(_scene);
            Destroy(gameObject);
        }
    }
}
