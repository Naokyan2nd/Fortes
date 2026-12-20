using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>
/// キャラクターに一言しゃべらせる：ボイス再生・字幕枠の表示・（ライブ立ち絵なら）口パク。
/// ボイスと台詞は同じ並びで登録し、同じ番号で取り出して音声と字幕を一致させる。
/// 同じ台詞リストから続けて選ぶときは、直前と同じ台詞を避ける。
/// </summary>
public class CharacterSpeechPlayer : MonoBehaviour
{
    [Header("Voice")]
    [SerializeField] [Range(0f, 1f)] float voiceVolume = 1f;

    [Header("Subtitle")]
    [Tooltip("拡大・縮小して出し入れする字幕枠。未設定なら字幕テキスト自身。")]
    [SerializeField] RectTransform bubbleRoot;
    [SerializeField] TMP_Text bubbleText;
    [Tooltip("ボイスが無い・短いときの最低表示秒数。")]
    [SerializeField] float bubbleHoldSeconds = 1.4f;

    [Header("Lip Sync")]
    [Tooltip("ボイスの音量（RMS）を口の開き具合に換算する倍率。")]
    [SerializeField] float lipSyncGain = 8f;
    [Tooltip("口が開く側の追従時間（秒）。小さいほど音節にきびきび反応する。")]
    [SerializeField] float lipSyncAttackSeconds = 0.03f;
    [Tooltip("口が閉じる側の追従時間（秒）。")]
    [SerializeField] float lipSyncReleaseSeconds = 0.07f;

    AudioSource _audioSource;
    Sequence _bubbleSequence;
    readonly float[] _lipSyncSamples = new float[256];
    HomeCharacterLiveRig _speakingRig;
    float _mouthOpenness;
    string[] _lastLines;
    AudioClip[] _lastClips;
    int _lastIndex = -1;

    void OnEnable()
    {
        HideBubbleImmediate();
    }

    void OnDisable()
    {
        KillTweens();
        StopLipSync();
    }

    void OnDestroy()
    {
        KillTweens();
    }

    void Update()
    {
        if (_speakingRig == null)
        {
            return;
        }

        if (_audioSource == null || !_audioSource.isPlaying)
        {
            StopLipSync();
            return;
        }

        // 再生中のボイスの音量から口の開きを決める（音量設定で小さくしても口の動きは変えない）
        _audioSource.GetOutputData(_lipSyncSamples, 0);
        float sum = 0f;
        for (int i = 0; i < _lipSyncSamples.Length; i++)
        {
            sum += _lipSyncSamples[i] * _lipSyncSamples[i];
        }

        float rms = Mathf.Sqrt(sum / _lipSyncSamples.Length) / Mathf.Max(0.01f, _audioSource.volume);
        float target = Mathf.Clamp01(rms * lipSyncGain);
        float smoothing = target > _mouthOpenness ? lipSyncAttackSeconds : lipSyncReleaseSeconds;
        _mouthOpenness = Mathf.Lerp(_mouthOpenness, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(0.001f, smoothing)));
        _speakingRig.SetMouthOpenness(_mouthOpenness);
    }

    /// <summary>
    /// 台詞リストから 1 つ選んでしゃべる（直前と同じ台詞は避ける）。
    /// </summary>
    /// <param name="clips">ボイス（台詞と同じ並び）。</param>
    /// <param name="lines">字幕の台詞（ボイスと同じ並び）。</param>
    /// <param name="rig">口パクさせるライブ立ち絵。静止画なら null。</param>
    public void Speak(AudioClip[] clips, string[] lines, HomeCharacterLiveRig rig = null)
    {
        int count = Mathf.Max(clips != null ? clips.Length : 0, lines != null ? lines.Length : 0);
        if (count == 0)
        {
            return;
        }

        int index = Random.Range(0, count);
        bool sameList = ReferenceEquals(lines, _lastLines) && ReferenceEquals(clips, _lastClips);
        if (sameList && count > 1 && index == _lastIndex)
        {
            // 直前以外の番号から選び直す
            index = (index + Random.Range(1, count)) % count;
        }

        _lastLines = lines;
        _lastClips = clips;
        _lastIndex = index;

        AudioClip clip = clips != null && clips.Length > 0 ? clips[index % clips.Length] : null;
        string line = lines != null && lines.Length > 0 ? lines[index % lines.Length] : null;
        PlayVoice(clip, rig);

        if (bubbleText != null && !string.IsNullOrEmpty(line))
        {
            // 喋っている間は字幕を消さない
            ShowBubble(line, clip != null ? Mathf.Max(bubbleHoldSeconds, clip.length) : bubbleHoldSeconds);
        }
    }

    void PlayVoice(AudioClip clip, HomeCharacterLiveRig rig)
    {
        // 別の立ち絵に切り替わっていた場合に備え、口パク対象を付け替える
        if (_speakingRig != null && _speakingRig != rig)
        {
            StopLipSync();
        }

        _speakingRig = rig != null && rig.IsLive ? rig : null;

        float volume = voiceVolume * GameAudioSettings.SeVolume.CurrentValue;
        if (clip == null || volume <= 0f)
        {
            return;
        }

        if (_audioSource == null)
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
        }

        // 連続で話しかけても声が重ならないよう、前のボイスは止めてから鳴らす
        _audioSource.Stop();
        _audioSource.clip = clip;
        _audioSource.volume = volume;
        _audioSource.Play();
    }

    void StopLipSync()
    {
        if (_speakingRig != null)
        {
            _speakingRig.SetMouthOpenness(0f);
        }

        _speakingRig = null;
        _mouthOpenness = 0f;
    }

    void ShowBubble(string line, float holdSeconds)
    {
        Transform bubble = ResolveBubbleRoot();
        bubbleText.text = line;
        bubble.gameObject.SetActive(true);
        bubble.localScale = Vector3.one * 0.6f;

        _bubbleSequence?.Kill();
        _bubbleSequence = DOTween.Sequence()
            .Append(bubble.DOScale(1f, 0.22f).SetEase(Ease.OutBack))
            .AppendInterval(holdSeconds)
            .Append(bubble.DOScale(0f, 0.15f).SetEase(Ease.InBack))
            .OnComplete(() => bubble.gameObject.SetActive(false))
            .SetLink(gameObject);
    }

    void HideBubbleImmediate()
    {
        if (bubbleText == null)
        {
            return;
        }

        ResolveBubbleRoot().gameObject.SetActive(false);
    }

    Transform ResolveBubbleRoot()
    {
        return bubbleRoot != null ? bubbleRoot : bubbleText.transform;
    }

    void KillTweens()
    {
        _bubbleSequence?.Kill();
        _bubbleSequence = null;
    }
}
