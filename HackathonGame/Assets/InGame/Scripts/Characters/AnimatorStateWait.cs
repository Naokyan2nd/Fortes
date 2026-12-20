using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Animator ステートの再生完了待ち。遷移しない・ループする等でバトルが止まらないようタイムアウト付き。
/// </summary>
public static class AnimatorStateWait
{
    public const float DefaultEnterTimeoutSeconds = 1f;
    public const float DefaultMaxDurationSeconds = 6f;

    public static async UniTask WaitForStateCompleteAsync(
        Animator animator,
        int layer,
        string stateName,
        CancellationToken token,
        float enterTimeoutSeconds = DefaultEnterTimeoutSeconds,
        float maxDurationSeconds = DefaultMaxDurationSeconds)
    {
        if (!IsPlayable(animator))
        {
            return;
        }

        float startTime = Time.unscaledTime;
        float enterDeadline = startTime + Mathf.Max(0f, enterTimeoutSeconds);
        await UniTask.WaitUntil(
            () => !IsPlayable(animator) || IsEnteringOrIn(animator, layer, stateName) || Time.unscaledTime >= enterDeadline,
            cancellationToken: token);

        if (!IsPlayable(animator))
        {
            return;
        }

        if (!IsEnteringOrIn(animator, layer, stateName))
        {
            Debug.LogWarning(
                $"[AnimatorStateWait] '{stateName}' に {enterTimeoutSeconds:0.##} 秒以内に遷移しませんでした（{animator.name}）。",
                animator);
            return;
        }

        float endDeadline = startTime + Mathf.Max(enterTimeoutSeconds, maxDurationSeconds);
        await UniTask.WaitUntil(
            () => !IsPlayable(animator) || HasFinishedOrLeft(animator, layer, stateName) || Time.unscaledTime >= endDeadline,
            cancellationToken: token);

        if (IsPlayable(animator) && !HasFinishedOrLeft(animator, layer, stateName))
        {
            Debug.LogWarning(
                $"[AnimatorStateWait] '{stateName}' が {maxDurationSeconds:0.##} 秒以内に終了しませんでした（{animator.name}）。",
                animator);
        }
    }

    static bool IsPlayable(Animator animator)
    {
        return animator != null && animator.isActiveAndEnabled;
    }

    static bool IsEnteringOrIn(Animator animator, int layer, string stateName)
    {
        if (animator.GetCurrentAnimatorStateInfo(layer).IsName(stateName))
        {
            return true;
        }

        return animator.IsInTransition(layer) && animator.GetNextAnimatorStateInfo(layer).IsName(stateName);
    }

    static bool HasFinishedOrLeft(Animator animator, int layer, string stateName)
    {
        AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(layer);
        if (current.IsName(stateName))
        {
            return current.normalizedTime >= 1f;
        }

        bool stillEntering = animator.IsInTransition(layer)
            && animator.GetNextAnimatorStateInfo(layer).IsName(stateName);
        return !stillEntering;
    }
}
