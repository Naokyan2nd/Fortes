using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// タイトルの待機画面で、ときどきレコ（ターンテーブル）がノイズに追いかけられて左から右へ駆け抜ける。
/// 画像は Resources/TitleChase から読み込み、実行時に Image を作る（シーン側の配線は要らない）。
/// </summary>
public sealed class TitleChaseGag : MonoBehaviour
{
    private const string ResourceFolder = "TitleChase/";

    [SerializeField] private Vector2 intervalRange = new Vector2(12f, 20f);
    [SerializeField] private float firstDelay = 6f;
    [SerializeField] private float runSeconds = 4.2f;
    [Tooltip("走る高さ（親のローカル Y）。")]
    [SerializeField] private float laneY = -400f;
    [SerializeField] private float naviWidth = 250f;
    [SerializeField] private float hopHeight = 46f;
    [SerializeField] private float hopsPerSecond = 3.4f;

    private RectTransform _layer;
    private Sprite[] _naviFrames;
    private Sprite[] _noiseSprites;
    private Coroutine _loop;
    private Material _material;

    /// <summary>
    /// 追いかけっこの層を作り、繰り返し再生を始める。画像が無ければ何もしない。
    /// </summary>
    /// <param name="parent">走る範囲（タイトル画面の Canvas など）。</param>
    /// <param name="siblingIndex">表示順（ロゴより手前・タップ促しより奥など）。</param>
    /// <param name="material">タイトルが赤くなるときに一緒に赤くする材質（無ければ null）。</param>
    public void Begin(RectTransform parent, int siblingIndex, Material material = null)
    {
        _material = material;
        _naviFrames = new[] { LoadSprite("chase_navi_0"), LoadSprite("chase_navi_1") };
        _noiseSprites = new[] { LoadSprite("chase_noise_black"), LoadSprite("chase_noise_white"), LoadSprite("chase_noise_green") };
        if (parent == null || _naviFrames[0] == null || _noiseSprites[0] == null)
        {
            return;
        }

        var layerObject = new GameObject("TitleChase", typeof(RectTransform));
        layerObject.layer = parent.gameObject.layer;
        _layer = (RectTransform)layerObject.transform;
        _layer.SetParent(parent, false);
        _layer.anchorMin = Vector2.zero;
        _layer.anchorMax = Vector2.one;
        _layer.offsetMin = Vector2.zero;
        _layer.offsetMax = Vector2.zero;
        _layer.SetSiblingIndex(Mathf.Clamp(siblingIndex, 0, parent.childCount - 1));
        _loop = StartCoroutine(Loop());
    }

    /// <summary>止める（ゲーム開始の演出に入ったときなど）。</summary>
    public void Stop()
    {
        if (_loop != null)
        {
            StopCoroutine(_loop);
            _loop = null;
        }

        if (_layer != null)
        {
            Destroy(_layer.gameObject);
            _layer = null;
        }
    }

    private void OnDestroy()
    {
        Stop();
    }

    private IEnumerator Loop()
    {
        yield return new WaitForSeconds(firstDelay);
        while (true)
        {
            yield return Run();
            yield return new WaitForSeconds(Random.Range(intervalRange.x, intervalRange.y));
        }
    }

    private IEnumerator Run()
    {
        float halfWidth = _layer.rect.width * 0.5f;
        float startX = -halfWidth - naviWidth;
        float endX = halfWidth + naviWidth * 3.2f;

        Image navi = CreateImage("Navi", _naviFrames[0], naviWidth);
        int noiseCount = _noiseSprites.Length;
        var noises = new Image[noiseCount];
        var noiseLag = new float[noiseCount];
        var noiseLift = new float[noiseCount];
        for (int i = 0; i < noiseCount; i++)
        {
            noises[i] = CreateImage("Noise", _noiseSprites[i], naviWidth * Random.Range(0.62f, 0.8f));
            noiseLag[i] = naviWidth * (1.15f + i * 0.75f) + Random.Range(-30f, 30f);
            noiseLift[i] = Random.Range(10f, 120f);
        }

        float elapsed = 0f;
        float duration = Mathf.Max(0.5f, runSeconds);
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float x = Mathf.Lerp(startX, endX, t);

            // レコ：慌ててぴょこぴょこ跳ね、表情を切り替えながら逃げる
            float hop = Mathf.Abs(Mathf.Sin(elapsed * hopsPerSecond * Mathf.PI));
            RectTransform naviRect = navi.rectTransform;
            naviRect.anchoredPosition = new Vector2(x, laneY + hop * hopHeight);
            naviRect.localRotation = Quaternion.Euler(0f, 0f, -6f + Mathf.Sin(elapsed * hopsPerSecond * Mathf.PI * 2f) * 5f);
            naviRect.localScale = new Vector3(1f + (1f - hop) * 0.06f, 1f - (1f - hop) * 0.08f, 1f);
            navi.sprite = _naviFrames[(int)(elapsed * 5f) % _naviFrames.Length];

            // ノイズ：少し遅れて、ゆらゆら漂いながら飛びかかってくる
            for (int i = 0; i < noiseCount; i++)
            {
                float lunge = Mathf.Max(0f, Mathf.Sin(elapsed * 2.6f + i * 1.7f)) * 70f;
                RectTransform noiseRect = noises[i].rectTransform;
                noiseRect.anchoredPosition = new Vector2(
                    x - noiseLag[i] + lunge,
                    laneY + noiseLift[i] + Mathf.Sin(elapsed * 4.2f + i * 2.1f) * 26f);
                noiseRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(elapsed * 3f + i) * 14f);
            }

            yield return null;
        }

        Destroy(navi.gameObject);
        foreach (Image noise in noises)
        {
            Destroy(noise.gameObject);
        }
    }

    private Image CreateImage(string objectName, Sprite sprite, float width)
    {
        var go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.layer = _layer.gameObject.layer;
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(_layer, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        float aspect = sprite.rect.height / Mathf.Max(1f, sprite.rect.width);
        rect.sizeDelta = new Vector2(width, width * aspect);
        rect.anchoredPosition = new Vector2(-10000f, laneY);
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.material = _material;
        image.raycastTarget = false;
        return image;
    }

    // Resources の画像は取り込み設定に関わらず使えるよう、テクスチャから Sprite を作る
    private static Sprite LoadSprite(string name)
    {
        Texture2D texture = Resources.Load<Texture2D>(ResourceFolder + name);
        if (texture == null)
        {
            Debug.LogWarning($"[TitleChaseGag] Resources/{ResourceFolder}{name} が見つかりません。");
            return null;
        }

        return Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
    }
}
