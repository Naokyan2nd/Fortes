using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 残響（全体攻撃）の演出。主人公の周りに地面と平行な暗い波の輪が生まれ、何重にも外へ広がって敵まで届く
/// （「あくのはどう」のような波紋）。暗い紫の帯にピンクとシアンの縁を重ね、ゲームの配色に合わせる。
/// 輪はワールド空間の SpriteRenderer で、奥の半分は主人公の後ろ、手前の半分は主人公の前に描くので、
/// 主人公を取り囲んで見える（主人公を描くカメラ・レイヤー・ソート順に合わせる）。
/// 画面がわずかに暗く沈む演出だけはオーバーレイ Canvas で行う。ヒットストップ中でも動くよう unscaled 時間で再生する。
/// </summary>
public sealed class HadouPulseEffect : MonoBehaviour
{
    private const int TintCanvasSortingOrder = 115;
    private const int TextureSize = 512;

    private const int WaveCount = 6;
    private const float WaveInterval = 0.14f;
    // 先頭の波が一番遠い敵に届くまでの秒数（ゆっくり押し寄せる）
    private const float SecondsToFarthest = 1.05f;
    // 最初の輪の半径（主人公の見た目の幅に対する割合）。最初から主人公を囲む大きさにする
    private const float StartRadiusRatio = 0.75f;
    // 一番遠い敵を越えてから消えるまでの余白（ワールド単位、波の到達距離に対する割合）
    private const float OvershootRatio = 0.25f;
    // 地面と平行な輪を、カメラから見てこのくらい潰れた楕円に見えるよう少しカメラへ傾ける（縦 / 横）
    private const float ApparentSquash = 0.26f;
    // 輪の高さ（主人公の見た目の下端からの割合）
    private const float RingHeightRatio = 0.28f;

    private static readonly Color DarkViolet = new Color(0.16f, 0.03f, 0.28f, 0.85f);
    private static readonly Color Pink = new Color(1f, 0.49f, 0.98f, 1f);
    private static readonly Color Cyan = new Color(0.37f, 0.9f, 0.9f, 1f);
    private static readonly Color ScreenTint = new Color(0.1f, 0f, 0.18f, 0f);

    private static HadouPulseEffect s_instance;
    private static Texture2D[] s_waveTextures;
    private static Sprite[] s_backHalves;
    private static Sprite[] s_frontHalves;

    private Image _tint;

    /// <summary>
    /// 残響を放つ。先頭の波が一番遠い敵に届いた時点で戻る（残りの波はそのまま広がって消える）。
    /// </summary>
    /// <param name="player">主人公の見た目の主な SpriteRenderer（輪の位置・カメラ・前後の重なりの基準）。</param>
    /// <param name="targetWorlds">波が届く敵の位置（ワールド座標）。</param>
    /// <param name="token">キャンセル。</param>
    /// <returns>先頭の波が一番遠い敵に届くまで待つ UniTask。</returns>
    public static async UniTask PlayAsync(SpriteRenderer player, IReadOnlyList<Vector3> targetWorlds, CancellationToken token)
    {
        if (player == null)
        {
            return;
        }

        Camera camera = FindCameraFor(player.gameObject);
        if (camera == null)
        {
            return;
        }

        HadouPulseEffect effect = Ensure();
        float arrivalSeconds = effect.Play(player, camera, targetWorlds);
        await UniTask.Delay(System.TimeSpan.FromSeconds(arrivalSeconds), DelayType.UnscaledDeltaTime, cancellationToken: token);
    }

    private static HadouPulseEffect Ensure()
    {
        if (s_instance != null)
        {
            return s_instance;
        }

        var canvasObject = new GameObject("HadouPulseEffect", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = TintCanvasSortingOrder;
        s_instance = canvasObject.AddComponent<HadouPulseEffect>();

        var tintObject = new GameObject("Tint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        tintObject.transform.SetParent(canvasObject.transform, false);
        Image tint = tintObject.GetComponent<Image>();
        tint.color = ScreenTint;
        tint.raycastTarget = false;
        RectTransform tintRect = tint.rectTransform;
        tintRect.anchorMin = Vector2.zero;
        tintRect.anchorMax = Vector2.one;
        tintRect.offsetMin = Vector2.zero;
        tintRect.offsetMax = Vector2.zero;
        s_instance._tint = tint;
        return s_instance;
    }

    private void OnDestroy()
    {
        DOTween.Kill(this);
        if (s_instance == this)
        {
            s_instance = null;
        }
    }

    /// <returns>先頭の波が一番遠い敵に届くまでの秒数。</returns>
    private float Play(SpriteRenderer player, Camera camera, IReadOnlyList<Vector3> targetWorlds)
    {
        EnsureSprites();

        Bounds bounds = player.bounds;
        Vector3 center = new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * RingHeightRatio, bounds.center.z);
        Quaternion rotation = ComputeRingRotation(camera, center, out Vector3 right);

        // 敵へ向かう横方向の距離のうち、一番遠いもの
        float farthest = bounds.size.x;
        for (int i = 0; i < targetWorlds.Count; i++)
        {
            farthest = Mathf.Max(farthest, Mathf.Abs(Vector3.Dot(targetWorlds[i] - center, right)));
        }

        float startRadius = Mathf.Max(0.1f, bounds.size.x * StartRadiusRatio);
        float speed = Mathf.Max(0.01f, (farthest - startRadius) / SecondsToFarthest);
        float finalRadius = farthest * (1f + OvershootRatio);
        float travelSeconds = (finalRadius - startRadius) / speed;
        float total = (WaveCount - 1) * WaveInterval + travelSeconds;

        // 画面全体がわずかに暗く沈む
        _tint.DOKill();
        _tint.color = ScreenTint;
        Sequence tint = DOTween.Sequence().SetUpdate(true).SetTarget(this);
        tint.Append(_tint.DOFade(0.22f, 0.25f).SetEase(Ease.OutQuad));
        tint.AppendInterval(Mathf.Max(0f, total - 0.75f));
        tint.Append(_tint.DOFade(0f, 0.5f).SetEase(Ease.InQuad));

        ResolveSorting(player, out int sortingLayerId, out int minOrder, out int maxOrder);
        for (int i = 0; i < WaveCount; i++)
        {
            PlayWave(player.gameObject.layer, sortingLayerId, minOrder - 1, maxOrder + 1, player.sharedMaterial,
                center, rotation, i * WaveInterval, startRadius, finalRadius, travelSeconds, i);
        }

        return SecondsToFarthest;
    }

    // 地面と平行な輪を、カメラから見て少し潰れた楕円に見えるよう、カメラ側へ少しだけ起こした向きにする。
    // ローカル X = カメラの右、ローカル Y = 輪の面内でカメラから遠ざかる向き
    private static Quaternion ComputeRingRotation(Camera camera, Vector3 center, out Vector3 right)
    {
        Transform cam = camera.transform;
        right = cam.right;
        Vector3 toRing = (center - cam.position).normalized;
        // 視線に垂直で、カメラの上方向に近い向き
        Vector3 up = Vector3.ProjectOnPlane(cam.up, toRing).normalized;
        // 輪の面内の奥向き：視線とほぼ同じ向きを、見た目の潰れ具合のぶんだけ上へ起こす
        float tilt = Mathf.Asin(Mathf.Clamp01(ApparentSquash));
        Vector3 away = (toRing * Mathf.Cos(tilt) + up * Mathf.Sin(tilt)).normalized;
        away = Vector3.ProjectOnPlane(away, right).normalized;
        Vector3 normal = Vector3.Cross(right, away);
        return Quaternion.LookRotation(normal, away);
    }

    // 主人公の見た目（同じソートレイヤー）の中で一番奥と一番手前のソート順
    private static void ResolveSorting(SpriteRenderer player, out int sortingLayerId, out int minOrder, out int maxOrder)
    {
        sortingLayerId = player.sortingLayerID;
        minOrder = player.sortingOrder;
        maxOrder = player.sortingOrder;
        PlayerView view = player.GetComponentInParent<PlayerView>();
        Transform root = view != null ? view.transform : player.transform;
        foreach (SpriteRenderer renderer in root.GetComponentsInChildren<SpriteRenderer>())
        {
            if (renderer.sortingLayerID != sortingLayerId || !renderer.enabled || renderer.sprite == null)
            {
                continue;
            }

            minOrder = Mathf.Min(minOrder, renderer.sortingOrder);
            maxOrder = Mathf.Max(maxOrder, renderer.sortingOrder);
        }
    }

    // 1 本の波：奥の半分（主人公の後ろ）と手前の半分（主人公の前）を同じように広げて消す
    private void PlayWave(int layer, int sortingLayerId, int backOrder, int frontOrder, Material material,
        Vector3 center, Quaternion rotation, float delay, float startRadius, float finalRadius, float travelSeconds, int index)
    {
        var wave = new GameObject("HadouWave");
        wave.layer = layer;
        Transform waveTransform = wave.transform;
        waveTransform.SetPositionAndRotation(center, rotation);
        waveTransform.localScale = Vector3.one * startRadius;

        int variant = index % s_waveTextures.Length;
        // 後の波ほど少し薄く
        float alpha = Mathf.Lerp(1f, 0.55f, index / (float)Mathf.Max(1, WaveCount - 1));
        SpriteRenderer back = CreateHalf(waveTransform, "Back", s_backHalves[variant], layer, sortingLayerId, backOrder, material);
        SpriteRenderer front = CreateHalf(waveTransform, "Front", s_frontHalves[variant], layer, sortingLayerId, frontOrder, material);

        Sequence seq = DOTween.Sequence().SetUpdate(true).SetTarget(this).SetLink(wave);
        seq.AppendInterval(delay);
        seq.Append(waveTransform.DOScale(finalRadius, travelSeconds).SetEase(Ease.Linear));
        foreach (SpriteRenderer half in new[] { back, front })
        {
            seq.Insert(delay, half.DOFade(alpha, 0.1f));
            seq.Insert(delay + travelSeconds * 0.55f, half.DOFade(0f, travelSeconds * 0.45f).SetEase(Ease.InQuad));
        }

        seq.OnComplete(() => Destroy(wave));
    }

    private static SpriteRenderer CreateHalf(Transform parent, string name, Sprite sprite, int layer, int sortingLayerId,
        int sortingOrder, Material material)
    {
        var go = new GameObject(name);
        go.layer = layer;
        go.transform.SetParent(parent, false);
        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        if (material != null)
        {
            renderer.sharedMaterial = material;
        }

        renderer.sortingLayerID = sortingLayerId;
        renderer.sortingOrder = sortingOrder;
        renderer.color = new Color(1f, 1f, 1f, 0f);
        return renderer;
    }

    // 主人公を映しているカメラ（RenderTexture に描くカメラは除く）
    private static Camera FindCameraFor(GameObject target)
    {
        int layerBit = 1 << target.layer;
        Camera best = null;
        foreach (Camera camera in Camera.allCameras)
        {
            if (camera.targetTexture == null && (camera.cullingMask & layerBit) != 0
                && (best == null || camera.depth > best.depth))
            {
                best = camera;
            }
        }

        return best != null ? best : Camera.main;
    }

    // ---------------------------------------------------------------- 実行時に作る画像

    // 縁の半径（揺らぎ入り）。波ごとに位相を変えて、同じ形が重ならないようにする
    private static float WaveRadius(float angle, float phase)
    {
        return 0.82f + 0.035f * Mathf.Sin(angle * 7f + phase) + 0.02f * Mathf.Sin(angle * 13f + 1.3f + phase * 2f);
    }

    private static void EnsureSprites()
    {
        if (s_waveTextures != null)
        {
            return;
        }

        float[] phases = { 0f, 1.7f, 3.4f };
        s_waveTextures = new Texture2D[phases.Length];
        s_backHalves = new Sprite[phases.Length];
        s_frontHalves = new Sprite[phases.Length];
        float pixelsPerUnit = TextureSize * 0.5f;
        for (int i = 0; i < phases.Length; i++)
        {
            Texture2D texture = MakeWaveTexture(phases[i]);
            s_waveTextures[i] = texture;
            float half = TextureSize * 0.5f;
            // スプライトの 1 単位 = 輪の半径（中心から縁まで 0.82）。親のスケール = 半径（ワールド単位）
            s_backHalves[i] = Sprite.Create(texture, new Rect(0f, half, TextureSize, half), new Vector2(0.5f, 0f), pixelsPerUnit * 0.82f);
            s_frontHalves[i] = Sprite.Create(texture, new Rect(0f, 0f, TextureSize, half), new Vector2(0.5f, 1f), pixelsPerUnit * 0.82f);
        }
    }

    // 暗い帯（外側の縁でくっきり切れ、内側へ薄れる）＋外側のピンクの縁＋内側のシアンの縁
    private static Texture2D MakeWaveTexture(float phase)
    {
        var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        var pixels = new Color32[TextureSize * TextureSize];
        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                float u = (x + 0.5f) / TextureSize * 2f - 1f;
                float v = (y + 0.5f) / TextureSize * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float angle = Mathf.Atan2(v, u);
                float edge = WaveRadius(angle, phase);

                float dark = r > edge
                    ? Mathf.Clamp01(1f - (r - edge) / 0.015f)
                    : Mathf.Pow(Mathf.Clamp01(1f - (edge - r) / 0.2f), 1.6f);
                float outer = Mathf.Clamp01(1f - Mathf.Abs(r - edge) / 0.02f);
                float innerEdge = WaveRadius(angle + 0.4f, phase) - 0.09f;
                float inner = Mathf.Clamp01(1f - Mathf.Abs(r - innerEdge) / 0.013f) * 0.75f;

                // 暗い帯の上に縁の色を重ねる
                Color c = new Color(DarkViolet.r, DarkViolet.g, DarkViolet.b, dark * DarkViolet.a);
                c = Over(c, new Color(Cyan.r, Cyan.g, Cyan.b, inner));
                c = Over(c, new Color(Pink.r, Pink.g, Pink.b, outer));
                pixels[y * TextureSize + x] = c;
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private static Color Over(Color under, Color over)
    {
        float a = over.a + under.a * (1f - over.a);
        if (a <= 0f)
        {
            return new Color(0f, 0f, 0f, 0f);
        }

        Color rgb = (over * over.a + under * under.a * (1f - over.a)) / a;
        return new Color(rgb.r, rgb.g, rgb.b, a);
    }
}
