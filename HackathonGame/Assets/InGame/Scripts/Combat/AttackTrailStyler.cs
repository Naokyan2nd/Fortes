using UnityEngine;

/// <summary>
/// 攻撃の光波（SoundTrail）の見た目を強化する。プレハブには手を入れず、実行時に付け足す。
/// ・元の光波をゲームの配色（白 → ピンク → シアン）に塗り替える。
/// ・ピンクとシアンの細い光の帯 2 本を、光波の周りに二重らせんで巻き付ける。
/// プールから借りたときに <see cref="Begin"/> を呼ぶと、前回の軌跡を消して新しく飛ばせる。
/// </summary>
public sealed class AttackTrailStyler : MonoBehaviour
{
    private const string MaterialFolder = "AttackTrail/";
    private const float RibbonRadius = 0.45f;
    private const float RibbonWidth = 0.32f;
    private const float RibbonTime = 0.32f;
    private const float RibbonTurnsPerSecond = 3.2f;

    private static readonly Color Pink = new Color(1f, 0.49f, 0.98f, 1f);
    private static readonly Color Cyan = new Color(0.37f, 0.9f, 0.9f, 1f);

    private static Material s_electric;
    private static Material s_cosmos;

    private TrailRenderer[] _trails;
    private Transform[] _ribbons;
    private float _phase;
    private float _startTime;

    /// <summary>光波に強化を付けて（初回のみ）、軌跡を消してから飛ばし始める。</summary>
    public static AttackTrailStyler Attach(GameObject trail)
    {
        if (trail == null)
        {
            return null;
        }

        if (!trail.TryGetComponent(out AttackTrailStyler styler))
        {
            styler = trail.AddComponent<AttackTrailStyler>();
            styler.Build();
        }

        styler.Begin();
        return styler;
    }

    /// <summary>前回の軌跡を消し、らせんの位相をばらつかせる。</summary>
    public void Begin()
    {
        _phase = Random.Range(0f, Mathf.PI * 2f);
        _startTime = Time.time;
        UpdateRibbons();
        foreach (TrailRenderer trail in GetComponentsInChildren<TrailRenderer>(true))
        {
            trail.Clear();
        }
    }

    private void LateUpdate()
    {
        UpdateRibbons();
    }

    // 進行方向（ローカル X）に対して上下に揺れる 2 本 → 移動すると二重らせんに見える
    private void UpdateRibbons()
    {
        if (_ribbons == null)
        {
            return;
        }

        float angle = _phase + (Time.time - _startTime) * RibbonTurnsPerSecond * Mathf.PI * 2f;
        for (int i = 0; i < _ribbons.Length; i++)
        {
            float a = angle + i * Mathf.PI;
            _ribbons[i].localPosition = new Vector3(0f, Mathf.Sin(a) * RibbonRadius, Mathf.Cos(a) * 0.01f);
        }
    }

    private void Build()
    {
        _trails = GetComponentsInChildren<TrailRenderer>(true);
        TrailRenderer main = null;
        foreach (TrailRenderer trail in _trails)
        {
            // 歪み用の帯はそのまま、音波の帯だけ塗り替える
            if (trail.gameObject.name.Contains("Distortion"))
            {
                continue;
            }

            main = trail;
            trail.colorGradient = MakeGradient(Color.white, Pink, Cyan, 1f);
            trail.widthMultiplier *= 1.15f;
        }

        if (s_electric == null)
        {
            s_electric = Resources.Load<Material>(MaterialFolder + "AttackTrail_Electric");
            s_cosmos = Resources.Load<Material>(MaterialFolder + "AttackTrail_Cosmos");
        }

        Material fallback = main != null ? main.sharedMaterial : null;
        _ribbons = new[]
        {
            CreateRibbon("RibbonPink", s_cosmos != null ? s_cosmos : fallback, Pink, main),
            CreateRibbon("RibbonCyan", s_electric != null ? s_electric : fallback, Cyan, main),
        };
    }

    private Transform CreateRibbon(string objectName, Material material, Color color, TrailRenderer reference)
    {
        var go = new GameObject(objectName);
        go.layer = gameObject.layer;
        go.transform.SetParent(transform, false);
        TrailRenderer trail = go.AddComponent<TrailRenderer>();
        trail.sharedMaterial = material;
        trail.time = RibbonTime;
        trail.minVertexDistance = 0.05f;
        trail.widthMultiplier = RibbonWidth;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
        trail.colorGradient = MakeGradient(Color.white, color, color, 0.9f);
        trail.numCapVertices = 4;
        trail.alignment = LineAlignment.View;
        if (reference != null)
        {
            trail.sortingLayerID = reference.sortingLayerID;
            trail.sortingOrder = reference.sortingOrder + 1;
        }

        return go.transform;
    }

    private static Gradient MakeGradient(Color head, Color middle, Color tail, float alpha)
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(head, 0f), new GradientColorKey(middle, 0.25f), new GradientColorKey(tail, 1f) },
            new[] { new GradientAlphaKey(alpha, 0f), new GradientAlphaKey(alpha * 0.85f, 0.5f), new GradientAlphaKey(0f, 1f) });
        return gradient;
    }
}
