using UnityEngine;

/// <summary>
/// 会話をタップで次の台詞へ送ったときの音（チュートリアルの UiTutorialNext と同じ音）。
/// アウトゲームのシーンでは SoundManager を作らずに鳴らす（作るとバトルの BGM 設定を引き継いでしまうため）。
/// 音は Resources/DialogueNext（InGame/Audio/SE/決定ボタンを押す9 の写し）。
/// </summary>
public static class DialogueNextSound
{
    private const string ResourcesClipPath = "DialogueNext";

    private static AudioClip s_clip;
    private static AudioSource s_source;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_clip = null;
        s_source = null;
    }

    /// <summary>次の台詞へ送る音を鳴らす。</summary>
    public static void Play()
    {
        // バトル中はシーンの SoundManager（SE カタログの音量込み）で鳴らす
        if (Object.FindFirstObjectByType<SoundManager>() != null)
        {
            InGameSe.Play(InGameSeKey.UiTutorialNext);
            return;
        }

        EnsureAudio();
        if (s_clip == null || s_source == null)
        {
            return;
        }

        float volume = Mathf.Clamp01(GameAudioSettings.SeVolume.CurrentValue);
        if (volume > 0f)
        {
            s_source.PlayOneShot(s_clip, volume);
        }
    }

    private static void EnsureAudio()
    {
        if (s_source == null)
        {
            var host = new GameObject(nameof(DialogueNextSound));
            Object.DontDestroyOnLoad(host);
            s_source = host.AddComponent<AudioSource>();
            s_source.playOnAwake = false;
            s_source.loop = false;
            s_source.spatialBlend = 0f;
        }

        if (s_clip == null)
        {
            s_clip = Resources.Load<AudioClip>(ResourcesClipPath);
        }
    }
}
