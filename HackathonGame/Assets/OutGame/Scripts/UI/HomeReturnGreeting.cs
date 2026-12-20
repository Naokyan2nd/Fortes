using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// バトルから Home に戻ったとき、勝敗に応じてキャラクターに一言しゃべらせる（ボイス＋字幕＋口パク）。
/// 入場演出・今日の距離ポップアップ・紹介が終わって Home を操作できるようになってからしゃべる。
/// </summary>
public class HomeReturnGreeting : MonoBehaviour
{
    [SerializeField] CharacterSpeechPlayer speech;
    [SerializeField] HomeSceneManager homeSceneManager;

    [Header("Victory（ボイスと台詞は同じ並び）")]
    [SerializeField] AudioClip[] victoryClips;
    [SerializeField] string[] victoryLines;

    [Header("Defeat（ボイスと台詞は同じ並び）")]
    [SerializeField] AudioClip[] defeatClips;
    [SerializeField] string[] defeatLines;

    [Header("Timing")]
    [Tooltip("Home に入ってから最低限待つ秒数（入場演出・ポップアップの判定が始まるのを待つ）。")]
    [SerializeField] [Min(0f)] float minimumWaitSeconds = 1.2f;
    [Tooltip("Home が操作できるようになってから、しゃべり出すまでの間（秒）。")]
    [SerializeField] [Min(0f)] float delayAfterReadySeconds = 0.4f;

    void Awake()
    {
        if (speech == null)
        {
            Debug.LogError("[HomeReturnGreeting] speech が未設定です。", this);
        }
    }

    void Start()
    {
        if (speech != null && HomeReturnSpeechSession.TryConsume(out bool isVictory))
        {
            StartCoroutine(SpeakWhenHomeIsReady(isVictory));
        }
    }

    IEnumerator SpeakWhenHomeIsReady(bool isVictory)
    {
        yield return new WaitForSecondsRealtime(minimumWaitSeconds);
        while (homeSceneManager != null && homeSceneManager.IsHomeInputBlocked)
        {
            yield return null;
        }

        yield return new WaitForSecondsRealtime(delayAfterReadySeconds);
        HomeCharacterLiveRig rig = FindActiveLiveRig();
        if (isVictory)
        {
            speech.Speak(victoryClips, victoryLines, rig);
        }
        else
        {
            speech.Speak(defeatClips, defeatLines, rig);
        }
    }

    /// <summary>表示中の立ち絵（最初のアクティブな Image 子）のライブ立ち絵。口パク用。</summary>
    HomeCharacterLiveRig FindActiveLiveRig()
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.gameObject.activeSelf && child.TryGetComponent(out Image _))
            {
                return child.GetComponent<HomeCharacterLiveRig>();
            }
        }

        return null;
    }
}
