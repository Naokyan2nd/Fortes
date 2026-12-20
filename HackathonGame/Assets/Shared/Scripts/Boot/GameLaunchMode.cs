using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>ゲームの起動モード。</summary>
public enum GameLaunchModeKind
{
    /// <summary>通常：データを引き継いで遊ぶ。</summary>
    Normal = 0,
}

/// <summary>
/// 起動モードの保存と、データを消して最初からやり直す処理。
/// 隠しメニューからは、アプリを閉じずに「再起動」（データを読み直してタイトルから）できる。
/// 音量の設定と起動モード自体は消さない。
/// </summary>
public static class GameLaunchMode
{
    private const string PrefsKey = "GameLaunchMode";
    private static readonly string[] PreservedFloatKeys =
    {
        "GameAudioSettings.MasterVolume",
        "GameAudioSettings.BgmVolume",
        "GameAudioSettings.SeVolume",
    };

    // 再起動のときに作り直す、セーブデータを読み込んで保持している常駐マネージャー
    private static readonly Type[] PersistentManagerTypes =
    {
        typeof(InventoryManager),
        typeof(OutfitLoadoutManager),
        typeof(PlayerLevelManager),
        typeof(PlayerBattleRewardManager),
        typeof(EquippedCdBgmManager),
        typeof(LocationManager),
    };

    // 再起動のときにもう一度呼ぶ、プレイ中だけの static 状態を初期化する処理を持つ型
    private static readonly Type[] SessionStateTypes =
    {
        typeof(StageNoiseRosterState),
        typeof(OutGameScanNoiseRevealCount),
        typeof(HomeSceneManager),
        typeof(LocationManager),
    };

    /// <summary>今の起動モード。</summary>
    public static GameLaunchModeKind Current => GameLaunchModeKind.Normal;

    /// <summary>画面に出すモード名。</summary>
    public static string DisplayName(GameLaunchModeKind mode)
    {
        return "通常";
    }

    /// <summary>
    /// アプリを閉じずにタイトルからやり直す。
    /// セーブデータを消して最初から始める（音量の設定は残す）。
    /// </summary>
    public static void Restart(GameLaunchModeKind mode)
    {
        PlayerPrefs.SetInt(PrefsKey, (int)mode);
        PlayerPrefs.Save();
        WipeSaveData();

        // 常駐マネージャーを捨てて作り直す（新しいものが今のセーブデータを読み込む）。
        // static の初期化（Instance を空にするものもある）より先に捨てる
        foreach (Type type in PersistentManagerTypes)
        {
            if (type.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is Component instance
                && instance != null)
            {
                UnityEngine.Object.DestroyImmediate(instance.gameObject);
            }
        }

        BattleResultSession.ClearPending();
        BattleStageSession.ClearPending();
        BattleStageSession.ClearCommittedBattleNoise();
        InvokeRuntimeInitializers(SessionStateTypes, RuntimeInitializeLoadType.SubsystemRegistration);
        InvokeRuntimeInitializers(PersistentManagerTypes, RuntimeInitializeLoadType.BeforeSceneLoad);
        SceneManager.LoadScene(SceneNames.Title, LoadSceneMode.Single);
    }

    /// <summary>セーブデータ（PlayerPrefs と移動の記録）を消す。音量と起動モードは残す。</summary>
    public static void WipeSaveData()
    {
        int mode = PlayerPrefs.GetInt(PrefsKey, (int)GameLaunchModeKind.Normal);
        var preserved = new List<(string key, float value)>();
        foreach (string key in PreservedFloatKeys)
        {
            if (PlayerPrefs.HasKey(key))
            {
                preserved.Add((key, PlayerPrefs.GetFloat(key)));
            }
        }

        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt(PrefsKey, mode);
        foreach ((string key, float value) in preserved)
        {
            PlayerPrefs.SetFloat(key, value);
        }

        PlayerPrefs.Save();
        try
        {
            LocationManager.DeletePositionLogFile();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[GameLaunchMode] 移動の記録を消せませんでした: {e.Message}");
        }
    }

    private static void InvokeRuntimeInitializers(IEnumerable<Type> types, RuntimeInitializeLoadType loadType)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (Type type in types)
        {
            foreach (MethodInfo method in type.GetMethods(flags))
            {
                var attribute = method.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>();
                if (attribute != null && attribute.loadType == loadType && method.GetParameters().Length == 0)
                {
                    method.Invoke(null, null);
                }
            }
        }
    }
}
