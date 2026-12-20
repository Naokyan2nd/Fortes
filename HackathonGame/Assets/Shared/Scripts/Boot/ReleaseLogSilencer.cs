using UnityEngine;

/// <summary>
/// リリースビルド（Development Build ではない実機ビルド）では、通常のログ（Debug.Log）を出さない。
/// 戦闘中はノーツの判定ごとにログを書くので、実機ではそのたびにスタックトレースの取得と文字列の作成が走り、
/// 音ゲー部分でフレームが一瞬止まる原因になる。警告とエラーは残す。
/// エディターと Development Build ではいつもどおり全部出す。
/// </summary>
public static class ReleaseLogSilencer
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Apply()
    {
        if (Debug.isDebugBuild)
        {
            return;
        }

        Debug.unityLogger.filterLogType = LogType.Warning;
        Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
        Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
    }
}
