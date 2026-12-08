using System;
using System.Collections;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

/// <summary>
/// Your microphone. It tells your avatar how loud you are right now (the mouth opens with it, the eyes pop when you
/// scream) and hands the voice chat 20 ms pieces of your voice, only while you're actually talking, so silence
/// costs nothing. The "talking" gate follows the room's background noise, and while other players' voices are
/// playing on your speakers it gets harder to open, so they don't hear themselves echo back.
/// </summary>
public class MicInput : MonoBehaviour
{
    public const int Rate = 16000;
    public const int Frame = 320;                         // 20 ms

    public static MicInput Instance { get; private set; }
    /// <summary>How loud you are, 0..1 (smoothed, for the mouth).</summary>
    public static float Level => Instance ? Instance.m_Level : 0f;
    /// <summary>You're screaming (loud for a moment).</summary>
    public static bool Screaming => Instance && Instance.m_Scream > 0.12f;
    /// <summary>A 20 ms piece of your voice (Rate samples a second), while you talk.</summary>
    public static event Action<float[]> FrameReady;
    /// <summary>How loud other players' voices are on your speakers right now (0..1).</summary>
    public static float RemoteLoudness;
    public static bool Muted;

    AudioClip m_Clip;
    string m_Device;
    int m_ClipRate, m_Read;
    float[] m_Chunk;                                        // one block of device samples (16 ms)
    readonly float[] m_Frame = new float[Frame];
    int m_FrameFill;
    float m_Resample;                                       // where we are between two device samples
    float m_Prev;
    float m_Level, m_Scream, m_Hang, m_Noise = 0.01f;

    /// <summary>Starts the microphone once (asks for permission on the headset the first time).</summary>
    public static void Ensure()
    {
        if (Instance) return;
        var go = new GameObject("Microphone");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<MicInput>();
    }

    IEnumerator Start()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
        {
            Permission.RequestUserPermission(Permission.Microphone);
            float waited = 0f;
            while (!Permission.HasUserAuthorizedPermission(Permission.Microphone) && waited < 60f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                Debug.Log("[Mic] no permission: no voice chat");
                yield break;
            }
        }
#endif
        if (Microphone.devices.Length == 0)
        {
            Debug.Log("[Mic] no microphone");
            yield break;
        }
        m_Device = Microphone.devices[0];
        Microphone.GetDeviceCaps(m_Device, out int min, out int max);
        m_ClipRate = max == 0 || (Rate >= min && Rate <= max) ? Rate : Mathf.Clamp(48000, min, max);
        m_Clip = Microphone.Start(m_Device, true, 1, m_ClipRate);
        m_Chunk = new float[256 * m_ClipRate / Rate];
        float t0 = Time.realtimeSinceStartup;
        while (Microphone.GetPosition(m_Device) <= 0 && Time.realtimeSinceStartup - t0 < 3f) yield return null;
        m_Read = Microphone.GetPosition(m_Device);
        Debug.Log("[Mic] started " + m_Device + " at " + m_ClipRate + " Hz");
    }

    void OnDestroy()
    {
        if (m_Clip && Microphone.IsRecording(m_Device)) Microphone.End(m_Device);
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (!m_Clip || m_Chunk == null) return;
        int pos = Microphone.GetPosition(m_Device);
        int len = m_Clip.samples;
        int avail = (pos - m_Read + len) % len;
        if (avail > len / 2)                                                  // came back from a pause: skip the old sound
        {
            m_Read = (pos - m_Chunk.Length + len) % len;
            avail = m_Chunk.Length;
        }
        while (avail >= m_Chunk.Length)                                       // whole blocks only (no garbage made)
        {
            m_Clip.GetData(m_Chunk, m_Read);                                  // wraps round the end of the loop by itself
            Feed(m_Chunk, m_Chunk.Length);
            m_Read = (m_Read + m_Chunk.Length) % len;
            avail -= m_Chunk.Length;
        }
    }

    /// <summary>Takes device samples, turns them into 16 kHz, cuts them into 20 ms pieces.</summary>
    void Feed(float[] s, int n)
    {
        if (m_ClipRate == Rate)
        {
            for (int i = 0; i < n; i++) Push(s[i]);
            return;
        }
        float step = m_ClipRate / (float)Rate;                              // device samples per 16 kHz sample
        for (int i = 0; i < n; i++)
        {
            float cur = s[i];
            while (m_Resample <= 1f)
            {
                Push(Mathf.Lerp(m_Prev, cur, m_Resample));
                m_Resample += step;
            }
            m_Resample -= 1f;
            m_Prev = cur;
        }
    }

    void Push(float v)
    {
        m_Frame[m_FrameFill++] = v;
        if (m_FrameFill < Frame) return;
        m_FrameFill = 0;
        Process(m_Frame);
    }

    void Process(float[] f)
    {
        float sum = 0f;
        for (int i = 0; i < Frame; i++) sum += f[i] * f[i];
        float rms = Mathf.Sqrt(sum / Frame);
        // the room's background noise: follows quiet moments quickly, loud ones very slowly
        m_Noise = rms < m_Noise ? Mathf.Lerp(m_Noise, rms, 0.2f) : Mathf.Lerp(m_Noise, rms, 0.002f);
        float gate = Mathf.Max(0.012f, m_Noise * 2.8f) + RemoteLoudness * 0.3f;
        // the mouth: opens fast, closes a little slower
        float target = Mathf.Clamp01((rms - gate * 0.8f) * 7f);
        m_Level = target > m_Level ? Mathf.Lerp(m_Level, target, 0.75f) : Mathf.Lerp(m_Level, target, 0.3f);
        // a scream: really loud for a few pieces in a row
        m_Scream = rms > Mathf.Max(0.2f, gate * 6f) ? Mathf.Min(0.6f, m_Scream + 0.03f) : Mathf.Max(0f, m_Scream - 0.02f);
        // talking: open on your voice, stay open a moment after so the ends of words aren't cut off
        if (rms > gate) m_Hang = 0.4f;
        else m_Hang -= 0.02f;
        if (m_Hang > 0f && !Muted) FrameReady?.Invoke(f);
    }
}
