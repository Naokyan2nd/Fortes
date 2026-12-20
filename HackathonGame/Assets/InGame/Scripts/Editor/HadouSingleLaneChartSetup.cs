#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 残響の QTE 譜面を 1 レーン（指 1 本）に作り直す。
/// 元の譜面のタイミング（曲の拍）をもとに、タップ・払い・ホールド払いを並べる（最後の技術ノーツはやめ、曲の拍に合わせた普通のノーツにした）。
/// ジングル（再生クリップ名）ごとに譜面を持ち、既定と CD 用の両方のバリアントを書き換える。
/// </summary>
public static class HadouSingleLaneChartSetup
{
    private const string MenuPath = "InGame/Setup Hadou Single Lane Chart";
    private const string HadouAssetPath = "Assets/InGame/Data/Skills/Hadou.asset";
    private const string HadouTutorialStepPath = "Assets/InGame/Data/Tutorials/Steps/TutorialStep_Hadou.asset";

    // 会話が無いときに出るポップアップの説明文（2 レーン前提の旧文言を置き換える）
    private const string HadouTutorialBody =
        "残響は敵全体を攻撃するスキル。攻撃か回復を2回行うとチャージされます。\n"
        + "矢印つきのノーツは押してそのまま払い、帯の先に矢印があれば押し続けて最後に払います。";

    private readonly struct Note
    {
        public readonly float Time;
        public readonly float Hold;
        public readonly QteNoteKind Kind;
        public readonly QteSwipeDirection[] Directions;

        public Note(float time, QteNoteKind kind, float hold = 0f, params QteSwipeDirection[] directions)
        {
            Time = time;
            Kind = kind;
            Hold = hold;
            Directions = directions;
        }
    }

    private const QteNoteKind T = QteNoteKind.Tap;
    private const QteNoteKind F = QteNoteKind.Flick;
    private const QteNoteKind HF = QteNoteKind.HoldFlick;

    // 後半は曲の拍（ジングルの音の立ち上がり）に合わせてタップ・払い・ホールド払いを置く
    private static readonly Dictionary<string, Note[]> Charts = new Dictionary<string, Note[]>
    {
        ["HadouJingle_00"] = new[]
        {
            new Note(1.162f, T),
            new Note(1.497f, F),
            new Note(2.075f, HF, 0.922f),
            new Note(3.344f, F),
            new Note(4.959f, F),
            new Note(5.19f, T),
            new Note(5.65f, F),
            new Note(6.07f, T),
            new Note(6.53f, HF, 0.46f),
        },
        ["HadouJingle_01"] = new[]
        {
            new Note(1.267f, T),
            new Note(1.498f, F),
            new Note(2.306f, HF, 0.55f),
            new Note(2.997f, T),
            new Note(3.229f, T),
            new Note(3.46f, F),
            new Note(4.854f, F),
            new Note(5.19f, T),
            new Note(5.82f, F),
            new Note(6.19f, T),
            new Note(6.53f, HF, 0.46f),
        },
        ["HadouJingle_Better_00"] = new[]
        {
            new Note(1.22f, T),
            new Note(1.621f, HF, 0.5f),
            new Note(2.425f, T),
            new Note(2.819f, F),
            new Note(3.22f, T),
            new Note(3.625f, F),
            new Note(4.014f, T),
            new Note(4.417f, F),
            new Note(4.838f, T),
            new Note(5.23f, F),
            new Note(5.55f, T),
            new Note(5.93f, F),
        },
        ["HadouJingle_Better_01"] = new[]
        {
            new Note(1.338f, T),
            new Note(1.613f, HF, 0.31f),
            new Note(2.414f, F),
            new Note(2.717f, T),
            new Note(3.116f, F),
            new Note(3.617f, T),
            new Note(4.024f, F),
            new Note(4.45f, T),
            new Note(4.72f, F),
            new Note(5.12f, HF, 0.55f),
        },
    };

    [MenuItem(MenuPath)]
    public static void SetupHadouChart()
    {
        SkillDataSO hadou = AssetDatabase.LoadAssetAtPath<SkillDataSO>(HadouAssetPath);
        if (hadou == null)
        {
            Debug.LogError($"[HadouSingleLaneChartSetup] 残響のスキルデータが見つかりません: {HadouAssetPath}");
            return;
        }

        SerializedObject serialized = new SerializedObject(hadou);
        int written = WriteVariants(serialized.FindProperty("_qteVariants"));
        SerializedProperty cdSets = serialized.FindProperty("_cdQteVariantSets");
        for (int i = 0; cdSets != null && i < cdSets.arraySize; i++)
        {
            written += WriteVariants(cdSets.GetArrayElementAtIndex(i).FindPropertyRelative("_qteVariants"));
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(hadou);

        BattleTutorialStepSO step = AssetDatabase.LoadAssetAtPath<BattleTutorialStepSO>(HadouTutorialStepPath);
        if (step != null)
        {
            SerializedObject serializedStep = new SerializedObject(step);
            serializedStep.FindProperty("_body").stringValue = HadouTutorialBody;
            serializedStep.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(step);
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[HadouSingleLaneChartSetup] 残響の譜面を 1 レーンに書き換えました（{written} バリアント）。", hadou);
    }

    private static int WriteVariants(SerializedProperty variants)
    {
        int written = 0;
        for (int i = 0; variants != null && i < variants.arraySize; i++)
        {
            SerializedProperty variant = variants.GetArrayElementAtIndex(i);
            AudioClip clip = variant.FindPropertyRelative("_qteCombinedClip").objectReferenceValue as AudioClip;
            if (clip == null || !Charts.TryGetValue(clip.name, out Note[] chart))
            {
                Debug.LogWarning($"[HadouSingleLaneChartSetup] 譜面が未定義のジングルです: {(clip != null ? clip.name : "(なし)")}");
                continue;
            }

            SerializedProperty timings = variant.FindPropertyRelative("_qteTimings");
            timings.arraySize = chart.Length;
            for (int n = 0; n < chart.Length; n++)
            {
                SerializedProperty point = timings.GetArrayElementAtIndex(n);
                point.FindPropertyRelative("_timingInSeconds").floatValue = chart[n].Time;
                point.FindPropertyRelative("_holdDurationSeconds").floatValue = chart[n].Hold;
                point.FindPropertyRelative("_lane").intValue = 0;
                point.FindPropertyRelative("_kind").enumValueIndex = (int)chart[n].Kind;
                SerializedProperty directions = point.FindPropertyRelative("_swipeDirections");
                QteSwipeDirection[] chartDirections = chart[n].Directions ?? new QteSwipeDirection[0];
                directions.arraySize = chartDirections.Length;
                for (int d = 0; d < chartDirections.Length; d++)
                {
                    directions.GetArrayElementAtIndex(d).enumValueIndex = (int)chartDirections[d];
                }
            }

            written++;
        }

        return written;
    }
}
#endif
