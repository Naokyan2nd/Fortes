using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Full-screen cyberpunk "link start" transition: neon tear bars, a scan beam, a data-block wipe to black with
/// typed terminal lines, then a CRT switch-off. Invokes the callback when the screen is black.
/// </summary>
public class CyberStartTransition : MonoBehaviour
{
    const float Duration = 1.2f;

    static readonly string[] TerminalLines =
    {
        "> LINK START",
        "> SYNCING NOISE FIELD ......... OK",
        "> DECRYPTING SOUND LAYER ...... OK",
        "> ACCESS GRANTED",
    };

    CyberTransitionGraphic _graphic;
    GlitchBarsGraphic _bars;
    TextMeshProUGUI _terminal;
    Action _onComplete;
    float _start;
    bool _completed;

    public static CyberStartTransition Play(Action onComplete, int sortingOrder = 3000)
    {
        GameObject root = new GameObject("CyberStartTransition", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        CyberStartTransition transition = root.AddComponent<CyberStartTransition>();
        transition._onComplete = onComplete;
        transition.Build();
        return transition;
    }

    void Build()
    {
        _graphic = CreateChild<CyberTransitionGraphic>("Blocks");
        _bars = CreateChild<GlitchBarsGraphic>("TearBars");

        GameObject textObject = new GameObject("Terminal", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform textRect = (RectTransform)textObject.transform;
        textRect.SetParent(transform, false);
        textRect.anchorMin = new Vector2(0f, 0f);
        textRect.anchorMax = new Vector2(1f, 0.5f);
        textRect.offsetMin = new Vector2(80f, 70f);
        textRect.offsetMax = new Vector2(-80f, 0f);
        _terminal = textObject.GetComponent<TextMeshProUGUI>();
        _terminal.fontSize = 34f;
        _terminal.color = new Color(0.45f, 1f, 1f, 1f);
        _terminal.alignment = TextAlignmentOptions.BottomLeft;
        _terminal.raycastTarget = false;
        _terminal.text = string.Empty;

        _start = Time.unscaledTime;
    }

    T CreateChild<T>(string childName) where T : Graphic
    {
        GameObject child = new GameObject(childName, typeof(RectTransform), typeof(CanvasRenderer), typeof(T));
        RectTransform rect = (RectTransform)child.transform;
        rect.SetParent(transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        T graphic = child.GetComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    void Update()
    {
        float t = Time.unscaledTime - _start;
        _graphic.Time = t;
        _bars.Intensity = t < 0.5f ? Mathf.Sin(Mathf.Clamp01(t / 0.5f) * Mathf.PI) : 0f;
        UpdateTerminal(t);

        if (!_completed && t >= Duration)
        {
            _completed = true;
            _onComplete?.Invoke();
        }
    }

    void UpdateTerminal(float t)
    {
        if (t < 0.18f || t > 0.8f)
        {
            _terminal.text = string.Empty;
            return;
        }

        int totalChars = 0;
        for (int i = 0; i < TerminalLines.Length; i++)
        {
            totalChars += TerminalLines[i].Length + 1;
        }

        int shown = Mathf.RoundToInt(Mathf.InverseLerp(0.18f, 0.62f, t) * totalChars);
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        for (int i = 0; i < TerminalLines.Length && shown > 0; i++)
        {
            string line = TerminalLines[i];
            int take = Mathf.Min(shown, line.Length);
            sb.Append(line, 0, take);
            shown -= take + 1;
            if (shown >= 0)
            {
                sb.Append('\n');
            }
        }

        if (Mathf.Repeat(t * 8f, 1f) < 0.5f)
        {
            sb.Append('_');
        }

        _terminal.text = sb.ToString();
    }
}
