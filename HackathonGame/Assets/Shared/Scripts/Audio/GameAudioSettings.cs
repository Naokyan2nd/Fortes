using R3;
using UnityEngine;

/// <summary>
/// プレイヤーが設定する音量（マスター / BGM / SE）。PlayerPrefs に保存し、シーンをまたいで共有する。
/// マスターは AudioListener.volume に直接反映し、BGM / SE は各サウンド管理側が倍率として参照する。
/// </summary>
public static class GameAudioSettings
{
    private const string MasterVolumeKey = "GameAudioSettings.MasterVolume";
    private const string BgmVolumeKey = "GameAudioSettings.BgmVolume";
    private const string SeVolumeKey = "GameAudioSettings.SeVolume";
    private const float DefaultVolume = 1f;

    private static readonly ReactiveProperty<float> s_masterVolume = new ReactiveProperty<float>(DefaultVolume);
    private static readonly ReactiveProperty<float> s_bgmVolume = new ReactiveProperty<float>(DefaultVolume);
    private static readonly ReactiveProperty<float> s_seVolume = new ReactiveProperty<float>(DefaultVolume);

    /// <summary>マスター音量（0〜1）。</summary>
    public static ReadOnlyReactiveProperty<float> MasterVolume => s_masterVolume;

    /// <summary>BGM 音量倍率（0〜1）。</summary>
    public static ReadOnlyReactiveProperty<float> BgmVolume => s_bgmVolume;

    /// <summary>SE 音量倍率（0〜1）。</summary>
    public static ReadOnlyReactiveProperty<float> SeVolume => s_seVolume;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void LoadSavedSettings()
    {
        // ドメインリロード無効時も保存値から確実に復元する。
        s_masterVolume.Value = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumeKey, DefaultVolume));
        s_bgmVolume.Value = Mathf.Clamp01(PlayerPrefs.GetFloat(BgmVolumeKey, DefaultVolume));
        s_seVolume.Value = Mathf.Clamp01(PlayerPrefs.GetFloat(SeVolumeKey, DefaultVolume));
        AudioListener.volume = s_masterVolume.Value;
    }

    /// <summary>
    /// マスター音量を設定して保存する。
    /// </summary>
    /// <param name="volume">0〜1（範囲外はクランプ）。</param>
    public static void SetMasterVolume(float volume)
    {
        s_masterVolume.Value = Mathf.Clamp01(volume);
        AudioListener.volume = s_masterVolume.Value;
        PlayerPrefs.SetFloat(MasterVolumeKey, s_masterVolume.Value);
    }

    /// <summary>
    /// BGM 音量倍率を設定して保存する。
    /// </summary>
    /// <param name="volume">0〜1（範囲外はクランプ）。</param>
    public static void SetBgmVolume(float volume)
    {
        s_bgmVolume.Value = Mathf.Clamp01(volume);
        PlayerPrefs.SetFloat(BgmVolumeKey, s_bgmVolume.Value);
    }

    /// <summary>
    /// SE 音量倍率を設定して保存する。
    /// </summary>
    /// <param name="volume">0〜1（範囲外はクランプ）。</param>
    public static void SetSeVolume(float volume)
    {
        s_seVolume.Value = Mathf.Clamp01(volume);
        PlayerPrefs.SetFloat(SeVolumeKey, s_seVolume.Value);
    }

    /// <summary>スライダー操作の終了時など、ディスクへ書き出す。</summary>
    public static void Save()
    {
        PlayerPrefs.Save();
    }
}
