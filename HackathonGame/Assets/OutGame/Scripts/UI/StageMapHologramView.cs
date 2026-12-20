using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// StageScene の左側を、ScanScene と同じ四谷の地図にする。
/// 選んでいるノイズが地図上で出た場所（NoiseMapLocations）へ地図を寄せ、そこにピンを立て、
/// その上にノイズの情報（ノイズの姿・入手可能アイテム・ステージ数）を全息影像として投影する。
/// 情報は既存の StageStatus パネル（レア度ごと）の中身を使い、スマホの枠と画面だけを全息影像に置き換える。
/// パネル本体の位置はスライドイン演出が使うので動かさず、中身をまとめた子（Hologram）を動かす。
/// Ready 画面（声纹の帯 ScanWave が出ている間）は地図が隠れるので、同じ配置のまま全息影像の効果（色・走査線・ちらつき・光）をやめ、
/// 情報をはっきり見せる。
/// </summary>
public sealed class StageMapHologramView : MonoBehaviour
{
    private const string ResourceDir = "StageMapHolo/";
    private const string StatusPrefix = "StageStatus";

    // 地図の拡大率（地図の絵は 2256x1179 相当。Resources の map は 2 倍の解像度で描いたもの）。画面全体を覆う
    private const float MapScale = 2.5f;
    private static readonly Vector2 MapSize = new Vector2(2256f, 1179f);

    // ピンを置く位置（パネルの元の位置からの相対、Canvas 座標）。
    // ノイズの出る範囲（NoiseMapLocations）は、地図をここまで寄せられる範囲にしてある
    private static readonly Vector2 PinOffsetFromPanel = new Vector2(0f, -360f);

    // 全息影像（元のスマホのレイアウト座標のまま縮小して使う）
    // 地図の上ではピンと光の分だけ小さく、Ready 画面では元のスマホと同じくらい大きく（上は帯に少し隠れてよい）
    private const float HologramScale = 0.85f;
    private const float CleanHologramScale = 1f;
    private static readonly Vector2 PlateCenter = new Vector2(0f, -50f);
    private static readonly Vector2 PlateSize = new Vector2(1000f, 940f);
    // ノイズの絵（夜の街の背景つき、OutGame/Sprites/StageScene/Stage/NoiseScene の素材から合成）は板の上端とアイテム欄の見出しの間
    private static readonly Vector2 NoiseCenter = new Vector2(0f, 115f);
    private static readonly Vector2 NoiseBox = new Vector2(860f, 580f);
    // アイテム欄・ステージ数は元のスマホより大きく、板の下半分いっぱいに並べる
    private const float InfoScale = 1.2f;
    private static readonly Vector2 ItemsPosition = new Vector2(-245f, -225f);
    private static readonly Vector2 StagesPosition = new Vector2(245f, -225f);
    private const float BeamLength = 150f;
    // Ready 画面では、板の中心をパネルの元の位置（左側の中央）付近に置く（Canvas 座標の差分）
    private static readonly Vector2 CleanPlateOffsetFromPanel = new Vector2(0f, -20f);
    // Ready 画面の光の根元（画面の下端からの高さ）。声纹の帯の下へはみ出して元のスマホの「枠からはみ出す」感じを残す
    private const float CleanBeamSourceAboveBottom = 25f;

    private const float PanSmoothTime = 0.22f;
    private const float AppearDuration = 0.28f;
    // Ready から戻る時：消えながら下へ落ちる
    private const float ExitDuration = 0.35f;
    private const float ExitDrop = 600f;

    private sealed class Hologram
    {
        public RectTransform Panel;
        public Vector2 PanelRest;
        public float PanelScale;
        public RectTransform Root;
        public CanvasGroup Group;
        public RectTransform Beam;
        public Image Noise;
        public Image Plate;
        public Sprite HoloPlate;
        public Sprite CleanPlate;
        public Sprite HoloNoise;
        public Sprite CleanNoise;
    }

    private RectTransform _canvas;
    private RectTransform _viewport;
    private RectTransform _map;
    private RectTransform _pin;
    private RectTransform _pinRing;
    private StageNoiseSlotFocus _focus;
    private Image _readyBand;
    private StageScanWaveAnimator _bandReveal;
    private float _prevBandHalf;
    private bool _exiting;
    // 帯が閉じ始めてから閉じ終わるまで（閉じ切る直前の 1 フレームを「開き切り」と取り違えないため）
    private bool _bandClosing;
    private float _exitStart;
    private bool _cleanMode;
    private readonly List<Hologram> _holograms = new List<Hologram>();

    private string _focusedName;
    private Vector2 _mapOffset;
    private Vector2 _mapOffsetVelocity;
    private Vector2 _mapOffsetTarget;
    private bool _hasTarget;
    private float _appear;

    /// <summary>
    /// 地図とピンを作り、StageStatus パネルを全息影像に作り替える。
    /// パネルの元の位置を覚えるので、スライドイン演出がパネルを画面外へ動かす前に呼ぶ。
    /// </summary>
    public static StageMapHologramView Attach(RectTransform canvas)
    {
        if (canvas == null)
        {
            return null;
        }

        StageMapHologramView view = canvas.GetComponent<StageMapHologramView>();
        if (view != null)
        {
            return view;
        }

        Sprite map = LoadSprite("map");
        if (map == null)
        {
            Debug.LogWarning($"[StageMapHologramView] Resources/{ResourceDir}map が見つかりません。");
            return null;
        }

        view = canvas.gameObject.AddComponent<StageMapHologramView>();
        view._canvas = canvas;
        view.BuildMap(map);
        view.BuildHolograms();
        Transform band = canvas.Find("ScanWave");
        view._readyBand = band != null ? band.GetComponent<Image>() : null;
        return view;
    }

    private void BuildMap(Sprite map)
    {
        // MapDark（元の薄い地図）のすぐ上に置き、画面全体を新しい地図にする。Ready 画面の帯などはその上に重なる
        Transform mapDark = _canvas.Find("MapDark");
        int sibling = mapDark != null ? mapDark.GetSiblingIndex() + 1 : 0;

        _viewport = NewRect("StageMapViewport", _canvas);
        _viewport.SetSiblingIndex(sibling);
        _viewport.anchorMin = Vector2.zero;
        _viewport.anchorMax = Vector2.one;
        _viewport.offsetMin = Vector2.zero;
        _viewport.offsetMax = Vector2.zero;
        _viewport.gameObject.AddComponent<RectMask2D>();

        _map = NewRect("StageMap", _viewport);
        _map.sizeDelta = MapSize * MapScale;
        Image mapImage = _map.gameObject.AddComponent<Image>();
        mapImage.sprite = map;
        mapImage.raycastTarget = false;
        mapImage.color = new Color(0.9f, 0.9f, 0.95f, 1f);

        _pinRing = NewRect("PinRing", _map);
        AddImage(_pinRing, LoadSprite("ring"), new Vector2(150f, 150f));
        _pin = NewRect("Pin", _map);
        AddImage(_pin, LoadSprite("pin"), new Vector2(110f, 110f));
    }

    private void BuildHolograms()
    {
        Sprite plate = LoadSprite("panel");
        Sprite cleanPlate = LoadSprite("panel_clean");
        Sprite beam = LoadSprite("beam");
        for (int i = 0; i < _canvas.childCount; i++)
        {
            if (!(_canvas.GetChild(i) is RectTransform panel)
                || !panel.name.StartsWith(StatusPrefix, System.StringComparison.Ordinal)
                || panel.name.Length <= StatusPrefix.Length)
            {
                continue;
            }

            string noiseName = panel.name.Substring(StatusPrefix.Length) switch
            {
                "SuperRare" => "scene_ssr",
                "Rare" => "scene_sr",
                _ => "scene_n",
            };
            Hologram holo = BuildHologram(panel, plate, beam, LoadSprite(noiseName));
            holo.HoloPlate = plate;
            holo.CleanPlate = cleanPlate != null ? cleanPlate : plate;
            holo.HoloNoise = holo.Noise.sprite;
            Sprite cleanNoise = LoadSprite(noiseName + "_clean");
            holo.CleanNoise = cleanNoise != null ? cleanNoise : holo.HoloNoise;
            _holograms.Add(holo);
        }
    }

    private static Hologram BuildHologram(RectTransform panel, Sprite plate, Sprite beam, Sprite noise)
    {
        var holo = new Hologram { Panel = panel, PanelRest = panel.anchoredPosition, PanelScale = panel.localScale.x };
        holo.Root = NewRect("Hologram", panel);
        holo.Root.localScale = Vector3.one * HologramScale;
        holo.Group = holo.Root.gameObject.AddComponent<CanvasGroup>();

        // 投影光（下＝ピン側が細く明るく、上＝板側が板の幅いっぱいに広がる）
        holo.Beam = NewRect("Beam", holo.Root);
        holo.Beam.pivot = new Vector2(0.5f, 0f);
        AddImage(holo.Beam, beam, new Vector2(PlateSize.x - 40f, BeamLength));

        RectTransform plateRect = NewRect("Plate", holo.Root);
        plateRect.anchoredPosition = PlateCenter;
        holo.Plate = AddImage(plateRect, plate, PlateSize);

        RectTransform noiseRect = NewRect("NoiseHologram", holo.Root);
        noiseRect.anchoredPosition = NoiseCenter;
        holo.Noise = AddImage(noiseRect, noise, NoiseBox);
        holo.Noise.preserveAspect = true;

        // スマホの枠と画面（街の絵・白い下地）はやめ、アイテムとステージ数だけを全息影像に載せる
        // （全息影像の中も元のスマホと同じ座標なので、親を付け替えるだけでよい）
        foreach (string hidden in new[] { "Noise", "Frame", "StageStatus_001" })
        {
            Transform child = panel.Find(hidden);
            if (child != null)
            {
                child.gameObject.SetActive(false);
            }
        }

        foreach (string moved in new[] { "ItemsToBeAchieved", "StageAmount" })
        {
            if (panel.Find(moved) is RectTransform child)
            {
                child.SetParent(holo.Root, false);
                child.localScale = Vector3.one * InfoScale;
                child.anchoredPosition = moved == "ItemsToBeAchieved" ? ItemsPosition : StagesPosition;
            }
        }

        return holo;
    }

    // 全息影像と、効果なしのはっきりした表示（Ready 画面）を切り替える。
    // 地図の上では右側の CD・ノイズ一覧・ボタンより奥、Ready 画面では帯より手前に並べ替える
    private void SetCleanMode(Hologram holo, bool clean)
    {
        holo.Plate.sprite = clean ? holo.CleanPlate : holo.HoloPlate;
        holo.Noise.sprite = clean ? holo.CleanNoise : holo.HoloNoise;
        if (clean)
        {
            Transform band = _readyBand != null ? _readyBand.transform : null;
            Transform wave = _canvas.Find("ScanWaveform");
            int after = Mathf.Max(band != null ? band.GetSiblingIndex() : -1, wave != null ? wave.GetSiblingIndex() : -1);
            int target = after + (holo.Panel.GetSiblingIndex() > after ? 1 : 0);
            holo.Panel.SetSiblingIndex(Mathf.Clamp(target, 0, _canvas.childCount - 1));
        }
        else
        {
            Transform front = _canvas.Find("RecoTurntable");
            if (front == null)
            {
                front = _canvas.Find("CD");
            }

            if (front != null)
            {
                int target = front.GetSiblingIndex() - (holo.Panel.GetSiblingIndex() < front.GetSiblingIndex() ? 1 : 0);
                holo.Panel.SetSiblingIndex(Mathf.Max(0, target));
            }
        }
    }

    private void Start()
    {
        _focus = FindFirstObjectByType<StageNoiseSlotFocus>();
        _bandReveal = FindFirstObjectByType<StageScanWaveAnimator>();
        // 最初は地図の上の表示（右側の CD・一覧・ボタンより奥）
        foreach (Hologram holo in _holograms)
        {
            SetCleanMode(holo, false);
        }

        UpdateFocus(true);
        _mapOffset = _mapOffsetTarget;
    }

    private void LateUpdate()
    {
        // 帯が閉じ始めたら（Ready の戻るボタン）、Ready の表示のまま消えて下へ落ちる演出を始める
        float bandHalf = CurrentBandHalf();
        if (bandHalf < _prevBandHalf - 0.0001f)
        {
            _bandClosing = true;
            if (_cleanMode && !_exiting)
            {
                _exiting = true;
                _exitStart = Time.unscaledTime;
            }
        }

        _prevBandHalf = bandHalf;
        bool exitPlaying = _exiting && Time.unscaledTime - _exitStart < ExitDuration;
        bool clean = IsCoveredByReadyBand() || exitPlaying;
        if (!clean)
        {
            _exiting = false;
        }

        if (clean != _cleanMode)
        {
            _cleanMode = clean;
            foreach (Hologram holo in _holograms)
            {
                SetCleanMode(holo, clean);
            }

            // 地図へ戻った時は映し直す
            _appear = 0f;
        }

        UpdateFocus(false);
        if (!_hasTarget)
        {
            return;
        }

        _mapOffset = Vector2.SmoothDamp(_mapOffset, _mapOffsetTarget, ref _mapOffsetVelocity, PanSmoothTime);
        _map.localPosition = _viewport.InverseTransformPoint(_canvas.TransformPoint(_mapOffset));

        // ピン（地図の上）の今の位置。全息影像はこれについていく
        Vector2 pinCanvas = _mapOffset + (Vector2)_pin.localPosition;
        float pulse = Mathf.Repeat(Time.unscaledTime * 0.8f, 1f);
        _pinRing.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.6f, pulse);
        _pinRing.GetComponent<Image>().color = new Color(1f, 1f, 1f, 1f - pulse);

        _appear = Mathf.Min(1f, _appear + Time.unscaledDeltaTime / AppearDuration);
        foreach (Hologram holo in _holograms)
        {
            LayoutHologram(holo, pinCanvas);
        }
    }

    // Ready の帯は画面の中央から左右へ開く（閉じる時は中央へ戻る）。その端がパネルの中心を越えている間は Ready の表示にする
    private bool IsCoveredByReadyBand()
    {
        if (_readyBand == null || !_readyBand.enabled || !_readyBand.gameObject.activeInHierarchy)
        {
            return false;
        }

        if (_bandReveal == null)
        {
            return true;
        }

        float half = CurrentBandHalf();
        float bandWidth = _readyBand.rectTransform.rect.width;
        float panelX = _holograms.Count > 0 ? _holograms[0].PanelRest.x : 0f;
        float edge = half * bandWidth;
        return bandWidth <= 0f || edge >= Mathf.Abs(panelX - _readyBand.rectTransform.anchoredPosition.x);
    }

    // 帯の開き具合（0 = 閉じている、0.5 = 開き切り）
    private float CurrentBandHalf()
    {
        if (_readyBand == null || !_readyBand.enabled || !_readyBand.gameObject.activeInHierarchy || _bandReveal == null)
        {
            _bandClosing = false;
            return 0f;
        }

        if (!_bandReveal.ScanRevealAtEnd)
        {
            _bandClosing = false;
        }

        // 開き切った後に CurrentRevealHalf が 0 のことがあるので、その時は開き切ったものとみなす（閉じている途中は除く）
        return _bandReveal.CurrentRevealHalf > 0f ? _bandReveal.CurrentRevealHalf
            : _bandReveal.ScanRevealAtEnd && !_bandClosing ? 0.5f : 0f;
    }

    private void UpdateFocus(bool force)
    {
        RectTransform focused = _focus != null ? _focus.FocusedChild : null;
        string name = focused != null ? focused.name : null;
        if (name == null || (!force && name == _focusedName))
        {
            return;
        }

        bool first = _focusedName == null;
        _focusedName = name;
        Vector2 uv = NoiseMapLocations.GetUv(name);
        Vector2 point = new Vector2((uv.x - 0.5f) * MapSize.x, (0.5f - uv.y) * MapSize.y) * MapScale;
        _pin.anchoredPosition = point;
        _pinRing.anchoredPosition = point;

        // ピンが狙いの位置に来るように地図を寄せる（地図が見える範囲からはみ出さない範囲で）
        Vector2 rest = _holograms.Count > 0 ? _holograms[0].PanelRest : new Vector2(-530f, -39f);
        Vector2 offset = rest + PinOffsetFromPanel - point;
        GetCanvasRect(_viewport, out Vector2 vpMin, out Vector2 vpMax);
        Vector2 half = MapSize * MapScale * 0.5f;
        offset.x = ClampRange(offset.x, vpMax.x - half.x, vpMin.x + half.x);
        offset.y = ClampRange(offset.y, vpMax.y - half.y, vpMin.y + half.y);
        _mapOffsetTarget = offset;
        _hasTarget = true;
        if (first)
        {
            _mapOffset = offset;
        }

        // 切り替わるたびに映し直す
        _appear = 0f;
    }

    private void LayoutHologram(Hologram holo, Vector2 pinCanvas)
    {
        // ピンの位置（パネル内の座標）。全息影像はいつもピンの真上に立ち、光は真上へまっすぐ伸びる
        Vector2 pin = (pinCanvas - holo.PanelRest) / Mathf.Max(0.01f, holo.PanelScale);
        float plateBottom = PlateCenter.y - PlateSize.y * 0.5f;

        float appear = _cleanMode ? 1f : 1f - Mathf.Pow(1f - _appear, 3f);
        float scale = _cleanMode ? CleanHologramScale : HologramScale;
        float scaleY = scale * Mathf.Lerp(0.05f, 1f, appear);
        holo.Root.localScale = new Vector3(scale, scaleY, 1f);

        // ちらつき（たまに横へずれる）
        float t = Time.unscaledTime;
        float glitch = !_cleanMode && Mathf.PerlinNoise(t * 3f, 0.3f) > 0.82f ? Mathf.Sin(t * 90f) * 6f : 0f;
        float rootY = pin.y + BeamLength - plateBottom * scale;
        if (_cleanMode)
        {
            // 地図は帯に隠れるので、ピンの上ではなく左側の真ん中に置く
            Vector2 plate = CleanPlateOffsetFromPanel / Mathf.Max(0.01f, holo.PanelScale);
            float exit = _exiting ? Mathf.Clamp01((t - _exitStart) / ExitDuration) : 0f;
            holo.Root.anchoredPosition = plate - PlateCenter * scale + new Vector2(0f, -ExitDrop * exit * exit);
            rootY = holo.Root.anchoredPosition.y;

            // 光は板の真下、画面の下端近くから
            float sourceCanvasY = _canvas.rect.yMin + CleanBeamSourceAboveBottom;
            pin = new Vector2(holo.Root.anchoredPosition.x, (sourceCanvasY - holo.PanelRest.y) / Mathf.Max(0.01f, holo.PanelScale));
        }
        else
        {
            holo.Root.anchoredPosition = new Vector2(pin.x + glitch, rootY);
        }
        if (_cleanMode)
        {
            float exit = _exiting ? Mathf.Clamp01((t - _exitStart) / ExitDuration) : 0f;
            // 一度で消える（途中で明るさが戻らないように単調に下げる）
            holo.Group.alpha = 1f - Mathf.Sqrt(exit);
            holo.Noise.rectTransform.anchoredPosition = NoiseCenter;
            holo.Noise.color = Color.white;
        }
        else
        {
            holo.Group.alpha = appear * (0.9f + 0.1f * Mathf.PerlinNoise(t * 12f, 1.7f));
            holo.Noise.rectTransform.anchoredPosition = NoiseCenter;
            holo.Noise.color = new Color(1f, 1f, 1f, 0.85f + 0.15f * Mathf.PerlinNoise(t * 20f, 4.1f));
        }

        // 光：ピン（下端）から板の下辺（上端）まで
        float pinY = (pin.y - rootY) / scaleY;
        holo.Beam.localRotation = Quaternion.identity;
        holo.Beam.anchoredPosition = new Vector2(-glitch / scale, pinY);
        holo.Beam.sizeDelta = new Vector2(holo.Beam.sizeDelta.x, Mathf.Max(0f, plateBottom - pinY));
    }

    private void GetCanvasRect(RectTransform rect, out Vector2 min, out Vector2 max)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        min = _canvas.InverseTransformPoint(corners[0]);
        max = _canvas.InverseTransformPoint(corners[2]);
    }

    // 範囲が逆転している（地図より範囲が広い）時は真ん中
    private static float ClampRange(float value, float min, float max)
    {
        return min <= max ? Mathf.Clamp(value, min, max) : (min + max) * 0.5f;
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        return rect;
    }

    private static Image AddImage(RectTransform rect, Sprite sprite, Vector2 size)
    {
        rect.sizeDelta = size;
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    private static Sprite LoadSprite(string name)
    {
        Texture2D texture = Resources.Load<Texture2D>(ResourceDir + name);
        return texture != null
            ? Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f)
            : null;
    }
}
