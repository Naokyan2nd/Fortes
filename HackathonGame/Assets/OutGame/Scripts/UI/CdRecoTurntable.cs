using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// StageScene 右側の CD（回して選ぶレコード）を、レコ（レコードプレーヤー）の上に載せる。
/// CD の奥にターンテーブル本体を置き（回らない・CD の出入りの動きについていく）、
/// CD の真ん中（レーベル）にレコの表情を貼る。表情は CD と一緒に回り、まばたきや表情替えをする。
/// 絵は Resources/CdReco/tt_body（チュートリアルのレコと同じ本体）と Resources/ReadyBanner/face_*。
/// </summary>
public sealed class CdRecoTurntable : MonoBehaviour
{
    // 本体の絵（1500x1150）の中のレコード台の中心と直径
    private static readonly Vector2 BodyPixels = new Vector2(1500f, 1150f);
    private static readonly Vector2 PlatterCenterPixels = new Vector2(560f, 530f);
    private const float PlatterDiameterPixels = 860f;
    // 左上のつまみ（黒い外周）の中心と半径
    private static readonly Vector2 KnobCenterPixels = new Vector2(150f, 140f);
    private const float KnobRadiusPixels = 46f;

    // CD の絵（HOME_disc）は枠 1250 に対して円盤が 1215。レーベル（黒い部分）は半径のおよそ半分
    private const float DiscToRect = 1215f / 1250f;
    private static readonly Vector2 FaceSize = new Vector2(420f, 294f);

    private sealed class Face
    {
        public Image Main;
        public Image EchoMagenta;
        public Image EchoCyan;
        public float NextBlink;
        public float BlinkUntil;
        public float NextMood;
        public float MoodUntil;
        public Sprite Mood;
    }

    private RectTransform _cd;
    private RectTransform _body;
    private Vector2 _bodyOffset;
    private readonly List<Face> _faces = new List<Face>();
    private Sprite _normal;
    private Sprite _blink;
    private Sprite[] _moods;

    public const string DefaultBodyResource = "CdReco/tt_body";
    // tt_body と同じ青の本体から、つまみの目盛り線だけ消したもの（RecoVolumeKnob が重ねる）
    public const string HomeBodyResource = "CdReco/tt_body_home";
    private const string KnobPointerResource = "CdReco/knob_pointer";

    /// <summary>BGM 音量のつまみ（withVolumeKnob のときだけ）</summary>
    public RecoVolumeKnob VolumeKnob { get; private set; }

    /// <param name="withFace">false なら本体だけ置き、レーベルに表情を貼らない（HomeScene 用）</param>
    /// <param name="bodyScale">1 でレコード台が CD と同じ大きさ。小さくすると CD が台からはみ出す</param>
    /// <param name="withVolumeKnob">左上のつまみを BGM 音量のつまみにする（目盛り線を消した本体と組み合わせる）</param>
    public static CdRecoTurntable Attach(RectTransform cd, bool withFace = true,
        string bodyResource = DefaultBodyResource, float bodyScale = 1f, bool withVolumeKnob = false)
    {
        if (cd == null || cd.GetComponent<CdRecoTurntable>() != null)
        {
            return null;
        }

        CdRecoTurntable view = cd.gameObject.AddComponent<CdRecoTurntable>();
        view.Build(cd, withFace, bodyResource, bodyScale, withVolumeKnob);
        return view;
    }

    private void Build(RectTransform cd, bool withFace, string bodyResource, float bodyScale, bool withVolumeKnob)
    {
        _cd = cd;
        float discDiameter = Mathf.Min(cd.rect.width, cd.rect.height) * DiscToRect;

        // 本体：レコード台の中心を CD の中心に合わせ、CD のすぐ奥に置く（CD 自体が拡大されているのでその分も）
        Sprite body = Load(bodyResource);
        if (body != null && cd.parent != null)
        {
            float k = discDiameter * cd.localScale.x * bodyScale / PlatterDiameterPixels;
            _body = NewRect("RecoTurntable", cd.parent);
            _body.SetSiblingIndex(cd.GetSiblingIndex());
            _body.anchorMin = cd.anchorMin;
            _body.anchorMax = cd.anchorMax;
            _body.sizeDelta = BodyPixels * k;
            Vector2 centerOffsetPixels = BodyPixels * 0.5f - PlatterCenterPixels;
            _bodyOffset = new Vector2(centerOffsetPixels.x, -centerOffsetPixels.y) * k;
            Image image = _body.gameObject.AddComponent<Image>();
            image.sprite = body;
            image.raycastTarget = false;
            LateUpdate();

            if (withVolumeKnob)
            {
                Vector2 knobFromCenter = KnobCenterPixels - BodyPixels * 0.5f;
                VolumeKnob = RecoVolumeKnob.Create(
                    _body,
                    new Vector2(knobFromCenter.x, -knobFromCenter.y) * k,
                    KnobRadiusPixels * k,
                    Load(KnobPointerResource),
                    cd);
            }
        }

        if (!withFace)
        {
            return;
        }

        // 表情：CD の真ん中に貼る（CD の子なので一緒に回る）
        _normal = Load("ReadyBanner/face_normal");
        _blink = Load("ReadyBanner/face_blink");
        _moods = new[] { Load("ReadyBanner/face_happy"), Load("ReadyBanner/face_wink") };
        RectTransform root = NewRect("RecoFace", cd);
        var face = new Face
        {
            EchoMagenta = AddImage(NewRect("EchoMagenta", root), _normal),
            EchoCyan = AddImage(NewRect("EchoCyan", root), _normal),
            Main = AddImage(NewRect("Face", root), _normal),
            NextBlink = Random.Range(0.5f, 3.5f),
            NextMood = Random.Range(3f, 9f),
        };
        face.EchoMagenta.color = new Color(1f, 0.35f, 0.85f, 0.5f);
        face.EchoMagenta.rectTransform.anchoredPosition = new Vector2(-4f, 0f);
        face.EchoCyan.color = new Color(0.35f, 0.95f, 1f, 0.5f);
        face.EchoCyan.rectTransform.anchoredPosition = new Vector2(4f, 0f);
        _faces.Add(face);
    }

    private void LateUpdate()
    {
        // 本体は回らず、CD の出入り（スライド）にだけついていく
        if (_body != null && _cd != null)
        {
            _body.anchoredPosition = _cd.anchoredPosition + _bodyOffset;
        }
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        foreach (Face face in _faces)
        {
            if (now >= face.NextMood && _moods.Length > 0)
            {
                face.Mood = _moods[Random.Range(0, _moods.Length)];
                face.MoodUntil = now + 1.4f;
                face.NextMood = now + Random.Range(5f, 10f);
            }

            if (now >= face.NextBlink)
            {
                face.BlinkUntil = now + 0.12f;
                face.NextBlink = now + Random.Range(2.5f, 4.5f);
            }

            Sprite sprite = now < face.MoodUntil && face.Mood != null ? face.Mood
                : now < face.BlinkUntil && _blink != null ? _blink
                : _normal;
            face.Main.sprite = face.EchoMagenta.sprite = face.EchoCyan.sprite = sprite;
        }
    }

    private void OnDisable()
    {
        if (_body != null)
        {
            _body.gameObject.SetActive(false);
        }
    }

    private void OnEnable()
    {
        if (_body != null)
        {
            _body.gameObject.SetActive(true);
        }
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        return rect;
    }

    private static Image AddImage(RectTransform rect, Sprite sprite)
    {
        rect.sizeDelta = FaceSize;
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    private static Sprite Load(string path)
    {
        Texture2D texture = Resources.Load<Texture2D>(path);
        return texture != null
            ? Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f)
            : null;
    }
}
