#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;
using UnityEngine;

/// <summary>
/// 新しい Xcode で Unity の iOS ビルドが通るように Xcode 設定を調整する。
/// - Module Verifier 無効化：UnityFramework のヘッダが検証に通らず "could not build module 'Test'" で失敗するため。
/// - User Script Sandboxing 無効化：GameAssembly の Run Script（IL2CPP）が sandbox で
///   libhostfxr.dylib を読めず il2cpp.a が生成されず、リンクで失敗するため。
/// </summary>
public static class IOSModuleVerifierPostProcessor
{
    const string ModuleVerifierKey = "ENABLE_MODULE_VERIFIER";
    const string UserScriptSandboxingKey = "ENABLE_USER_SCRIPT_SANDBOXING";

    [PostProcessBuild(1000)]
    public static void OnPostProcessBuild(BuildTarget buildTarget, string pathToBuiltProject)
    {
        if (buildTarget != BuildTarget.iOS)
        {
            return;
        }

        string projectPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
        var project = new PBXProject();
        project.ReadFromFile(projectPath);

        string[] targetGuids =
        {
            project.ProjectGuid(),
            project.GetUnityMainTargetGuid(),
            project.GetUnityFrameworkTargetGuid(),
            project.TargetGuidByName("GameAssembly"),
        };

        foreach (string guid in targetGuids)
        {
            if (string.IsNullOrEmpty(guid))
            {
                continue;
            }

            project.SetBuildProperty(guid, ModuleVerifierKey, "NO");
            project.SetBuildProperty(guid, UserScriptSandboxingKey, "NO");
        }

        project.WriteToFile(projectPath);
        Debug.Log("IOSModuleVerifierPostProcessor: set ENABLE_MODULE_VERIFIER=NO, ENABLE_USER_SCRIPT_SANDBOXING=NO");
    }
}
#endif
