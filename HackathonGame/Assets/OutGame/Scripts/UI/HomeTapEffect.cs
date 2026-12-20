using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Home screen: a ripple + sparkle burst wherever the screen is pressed, and the live character's eyes look at it.
/// Draws on its own overlay canvas (no raycaster), so it never blocks UI input.
/// </summary>
[DisallowMultipleComponent]
public class HomeTapEffect : MonoBehaviour
{
    [SerializeField] Color tint = new Color(0.78f, 0.93f, 1f, 1f);
    [SerializeField] float duration = 0.5f;
    [SerializeField] float ringStartSize = 40f;
    [SerializeField] float ringEndSize = 180f;
    [SerializeField] float flashSize = 90f;
    [SerializeField] int sparkCount = 6;
    [SerializeField] float sparkSize = 34f;
    [SerializeField] Vector2 sparkDistanceRange = new Vector2(60f, 115f);
    [SerializeField] int sortingOrder = 1000;
    [SerializeField] bool characterLooksAtTap = true;

    const int PoolSize = 8;
    const int TextureSize = 128;

    class Burst
    {
        public RectTransform Root;
        public Image Ring;
        public Image InnerRing;
        public Image Flash;
        public Image[] Sparks;
        public Vector2[] SparkDirections;
        public float[] SparkDistances;
        public float[] SparkSpins;
        public float Start;
        public bool Active;
    }

    readonly List<Burst> _pool = new List<Burst>();
    GameObject _canvasObject;
    RectTransform _canvasRect;
    Sprite _ringSprite;
    Sprite _dotSprite;
    Sprite _sparkSprite;
    int _nextBurst;

    void Awake()
    {
        BuildCanvas();
    }

    void OnDestroy()
    {
        if (_canvasObject != null)
        {
            Destroy(_canvasObject);
        }
    }

    void OnDisable()
    {
        for (int i = 0; i < _pool.Count; i++)
        {
            _pool[i].Active = false;
            // シーンを離れるときは、演出用の Canvas が先に破棄されていることがある
            if (_pool[i].Root != null)
            {
                _pool[i].Root.gameObject.SetActive(false);
            }
        }
    }

    void Update()
    {
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began)
                {
                    OnPress(touch.position);
                }
            }
        }
        else if (Input.GetMouseButtonDown(0))
        {
            OnPress(Input.mousePosition);
        }

        Animate();
    }

    void OnPress(Vector2 screenPoint)
    {
        Spawn(screenPoint);
        if (characterLooksAtTap)
        {
            HomeCharacterLiveRig.LookAtScreenPointAll(screenPoint);
        }
    }

    void BuildCanvas()
    {
        // Kept at the scene root: nested under another canvas it would lose its own overlay sorting.
        GameObject canvasObject = new GameObject("HomeTapEffectCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        _canvasObject = canvasObject;
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        _canvasRect = (RectTransform)canvasObject.transform;

        _ringSprite = MakeSprite("TapRing", RingAlpha);
        _dotSprite = MakeSprite("TapDot", DotAlpha);
        _sparkSprite = MakeSprite("TapSpark", SparkAlpha);

        for (int i = 0; i < PoolSize; i++)
        {
            _pool.Add(CreateBurst(i));
        }
    }

    Burst CreateBurst(int index)
    {
        GameObject rootObject = new GameObject("TapBurst" + index, typeof(RectTransform));
        RectTransform root = (RectTransform)rootObject.transform;
        root.SetParent(_canvasRect, false);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.sizeDelta = Vector2.zero;

        Burst burst = new Burst
        {
            Root = root,
            Flash = CreateImage(root, "Flash", _dotSprite),
            Ring = CreateImage(root, "Ring", _ringSprite),
            InnerRing = CreateImage(root, "InnerRing", _ringSprite),
            Sparks = new Image[sparkCount],
            SparkDirections = new Vector2[sparkCount],
            SparkDistances = new float[sparkCount],
            SparkSpins = new float[sparkCount],
        };

        for (int s = 0; s < sparkCount; s++)
        {
            burst.Sparks[s] = CreateImage(root, "Spark" + s, _sparkSprite);
        }

        rootObject.SetActive(false);
        return burst;
    }

    static Image CreateImage(RectTransform parent, string name, Sprite sprite)
    {
        GameObject imageObject = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)imageObject.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        Image image = imageObject.GetComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    void Spawn(Vector2 screenPoint)
    {
        if (_canvasRect == null
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screenPoint, null, out Vector2 local))
        {
            return;
        }

        Burst burst = _pool[_nextBurst];
        _nextBurst = (_nextBurst + 1) % _pool.Count;

        burst.Root.anchoredPosition = local;
        burst.Root.SetAsLastSibling();
        burst.Start = Time.unscaledTime;
        burst.Active = true;

        float offset = Random.Range(0f, 360f);
        for (int s = 0; s < burst.Sparks.Length; s++)
        {
            float angle = (offset + 360f * s / burst.Sparks.Length + Random.Range(-15f, 15f)) * Mathf.Deg2Rad;
            burst.SparkDirections[s] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            burst.SparkDistances[s] = Random.Range(sparkDistanceRange.x, sparkDistanceRange.y);
            burst.SparkSpins[s] = Random.Range(-180f, 180f);
        }

        burst.Root.gameObject.SetActive(true);
        AnimateBurst(burst, 0f);
    }

    void Animate()
    {
        float now = Time.unscaledTime;
        for (int i = 0; i < _pool.Count; i++)
        {
            Burst burst = _pool[i];
            if (!burst.Active)
            {
                continue;
            }

            float t = (now - burst.Start) / Mathf.Max(0.05f, duration);
            if (t >= 1f)
            {
                burst.Active = false;
                burst.Root.gameObject.SetActive(false);
                continue;
            }

            AnimateBurst(burst, t);
        }
    }

    void AnimateBurst(Burst burst, float t)
    {
        float easeOut = 1f - (1f - t) * (1f - t) * (1f - t);

        float ringSize = Mathf.Lerp(ringStartSize, ringEndSize, easeOut);
        SetImage(burst.Ring, Vector2.zero, ringSize, 0f, (1f - t) * (1f - t));

        float innerT = Mathf.Clamp01((t - 0.12f) / 0.88f);
        float innerEase = 1f - (1f - innerT) * (1f - innerT);
        SetImage(burst.InnerRing, Vector2.zero, Mathf.Lerp(ringStartSize * 0.5f, ringEndSize * 0.62f, innerEase), 0f,
            innerT > 0f ? (1f - innerT) * 0.7f : 0f);

        float flashT = Mathf.Clamp01(t / 0.4f);
        SetImage(burst.Flash, Vector2.zero, flashSize * Mathf.Lerp(0.5f, 1.25f, flashT), 0f, (1f - flashT) * 0.9f);

        for (int s = 0; s < burst.Sparks.Length; s++)
        {
            Vector2 position = burst.SparkDirections[s] * burst.SparkDistances[s] * easeOut;
            float size = sparkSize * (1f - t) * (s % 2 == 0 ? 1f : 0.7f);
            float alpha = t < 0.15f ? t / 0.15f : 1f - Mathf.InverseLerp(0.4f, 1f, t);
            SetImage(burst.Sparks[s], position, size, burst.SparkSpins[s] * t, alpha);
        }
    }

    void SetImage(Image image, Vector2 position, float size, float rotation, float alpha)
    {
        RectTransform rect = image.rectTransform;
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(size, size);
        rect.localRotation = Quaternion.Euler(0f, 0f, rotation);
        Color color = tint;
        color.a *= Mathf.Clamp01(alpha);
        image.color = color;
    }

    delegate float AlphaFunction(float x, float y);

    static Sprite MakeSprite(string name, AlphaFunction alpha)
    {
        Texture2D texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
        {
            name = name,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };

        Color32[] pixels = new Color32[TextureSize * TextureSize];
        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                float u = (x + 0.5f) / TextureSize * 2f - 1f;
                float v = (y + 0.5f) / TextureSize * 2f - 1f;
                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha(u, v)) * 255f);
                pixels[y * TextureSize + x] = new Color32(255, 255, 255, a);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, TextureSize, TextureSize), new Vector2(0.5f, 0.5f), 100f);
    }

    static float RingAlpha(float x, float y)
    {
        float r = Mathf.Sqrt(x * x + y * y);
        float band = Mathf.Exp(-Mathf.Pow((r - 0.84f) / 0.07f, 2f));
        float glow = Mathf.Exp(-Mathf.Pow((r - 0.8f) / 0.2f, 2f)) * 0.35f;
        return (band + glow) * Mathf.Clamp01((1f - r) / 0.04f);
    }

    static float DotAlpha(float x, float y)
    {
        float r2 = x * x + y * y;
        return Mathf.Exp(-r2 * 6f) * Mathf.Clamp01((1f - Mathf.Sqrt(r2)) / 0.1f);
    }

    static float SparkAlpha(float x, float y)
    {
        float star = 1f - Mathf.Sqrt(Mathf.Abs(x)) - Mathf.Sqrt(Mathf.Abs(y));
        float core = Mathf.Exp(-(x * x + y * y) * 30f);
        return Mathf.Clamp01(star * 2.2f) + core * 0.6f;
    }
}
