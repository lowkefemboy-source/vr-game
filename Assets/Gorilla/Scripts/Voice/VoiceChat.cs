using Fusion;
using UnityEngine;

/// <summary>
/// Voice chat. You send your voice (20 ms pieces, a quarter of their raw size, only while you talk) to everyone else
/// in the room; they play it from your head, so they hear where you are. A piece that gets lost just leaves a tiny
/// gap instead of building up lag. How loud each player is also moves their mouth, and widens their eyes when they
/// scream.
/// </summary>
public class VoiceChat : NetworkBehaviour
{
    [Tooltip("Where the voice comes from (the synced head).")]
    public Transform mouth;
    public float volume = 1f;

    readonly byte[] m_Packet = new byte[2 + Adpcm.Size(MicInput.Frame)];
    ushort m_Seq;
    int m_Pred, m_Index;
    VoiceStream m_Stream;
    AudioSource m_Source;
    float m_Level, m_Scream;
    bool m_Sending;

    /// <summary>How loud this player's voice is right now, 0..1.</summary>
    public float Level => HasStateAuthority ? MicInput.Level : m_Level;
    public bool Screaming => HasStateAuthority ? MicInput.Screaming : m_Scream > 0.12f;

    public override void Spawned()
    {
        var np = GetComponent<NetPlayer>();
        if (HasStateAuthority)
        {
            MicInput.Ensure();
            MicInput.FrameReady += Send;
            m_Sending = true;
            return;
        }
        m_Stream = new VoiceStream();
        var at = mouth ? mouth : transform;
        m_Source = at.gameObject.AddComponent<AudioSource>();
        m_Source.clip = AudioClip.Create("Voice", MicInput.Rate, 1, MicInput.Rate, true, m_Stream.Read);
        m_Source.loop = true;
        m_Source.spatialBlend = 1f;
        m_Source.rolloffMode = AudioRolloffMode.Logarithmic;
        m_Source.minDistance = 1.5f;
        m_Source.maxDistance = 30f;
        m_Source.dopplerLevel = 0f;
        m_Source.volume = volume;
        m_Source.Play();
        if (np)                                                             // their mouth and eyes move with their voice
        {
            if (np.gorillaAvatar) VoiceFace.Add(np.gorillaAvatar.model, () => Level, () => Screaming);
            if (np.monsterAvatar) VoiceFace.Add(np.monsterAvatar.model, () => Level, () => Screaming, 30f);
            if (np.monsterForms != null)
                foreach (var f in np.monsterForms)
                    if (f) VoiceFace.Add(f.model, () => Level, () => Screaming, 30f);
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (m_Sending) MicInput.FrameReady -= Send;
        m_Sending = false;
    }

    void OnDestroy()
    {
        if (m_Sending) MicInput.FrameReady -= Send;
        m_Sending = false;
    }

    void Send(float[] frame)
    {
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;
        m_Packet[0] = (byte)(m_Seq & 0xFF);
        m_Packet[1] = (byte)(m_Seq >> 8);
        m_Seq++;
        Adpcm.Encode(frame, MicInput.Frame, m_Packet, 2, ref m_Pred, ref m_Index);
        RPC_Voice(m_Packet);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.Proxies, Channel = RpcChannel.Unreliable, TickAligned = false)]
    void RPC_Voice(byte[] data)
    {
        m_Stream?.Push(data);
    }

    void Update()
    {
        if (m_Stream == null) return;
        // the mouth follows what's actually coming out of the speaker (so it matches the sound)
        float rms = m_Stream.Loudness;
        float target = Mathf.Clamp01((rms - 0.01f) * 7f);
        m_Level = target > m_Level ? Mathf.Lerp(m_Level, target, Time.deltaTime * 30f) : Mathf.Lerp(m_Level, target, Time.deltaTime * 12f);
        m_Scream = rms > 0.2f ? Mathf.Min(0.6f, m_Scream + Time.deltaTime * 1.5f) : Mathf.Max(0f, m_Scream - Time.deltaTime);
        // how loud they are on my speakers: the microphone's talk gate goes up with it (no echo back to them)
        var listener = Camera.main ? Camera.main.transform : null;
        float near = listener && m_Source ? Mathf.Clamp01(2f / Mathf.Max(0.5f, Vector3.Distance(listener.position, m_Source.transform.position))) : 1f;
        MicInput.RemoteLoudness = Mathf.Max(MicInput.RemoteLoudness * 0.9f, rms * near * 3f);
    }
}

/// <summary>
/// One player's incoming voice: decodes the pieces into a small buffer (about a tenth of a second, enough to
/// smooth out the network's bumps) that the speaker plays from. Drops pieces that arrive too late or out of order,
/// and trims the buffer if it ever gets long, so the voice never lags behind.
/// </summary>
public class VoiceStream
{
    const int Capacity = MicInput.Rate;                   // 1 s
    const int Target = MicInput.Frame * 4;               // start playing once 80 ms is waiting
    const int TooMuch = MicInput.Frame * 15;             // 300 ms: drop the oldest
    readonly float[] m_Ring = new float[Capacity];
    readonly float[] m_Decoded = new float[MicInput.Frame];
    readonly object m_Lock = new object();
    int m_Write, m_Count;
    bool m_Playing;
    int m_LastSeq = -1;
    volatile float m_Loudness;

    /// <summary>The loudness of what was just played (0..1).</summary>
    public float Loudness => m_Loudness;

    public void Push(byte[] data)
    {
        if (data == null || data.Length < 2 + Adpcm.Header) return;
        int seq = data[0] | (data[1] << 8);
        if (m_LastSeq >= 0)
        {
            int ahead = (seq - m_LastSeq + 65536) % 65536;
            if (ahead == 0 || ahead > 30000) return;                      // a repeat, or older than what we've got
        }
        m_LastSeq = seq;
        int n = Adpcm.Decode(data, 2, data.Length - 2, m_Decoded, MicInput.Frame);
        lock (m_Lock)
        {
            for (int i = 0; i < n; i++)
            {
                m_Ring[m_Write] = m_Decoded[i];
                m_Write = (m_Write + 1) % Capacity;
            }
            m_Count = Mathf.Min(Capacity, m_Count + n);
            if (m_Count > TooMuch) m_Count = Target;                      // fell behind: skip ahead to near now
        }
    }

    /// <summary>The speaker asks for the next samples (Unity's audio).</summary>
    public void Read(float[] data)
    {
        float sum = 0f;
        lock (m_Lock)
        {
            if (!m_Playing && m_Count >= Target) m_Playing = true;
            for (int i = 0; i < data.Length; i++)
            {
                if (m_Playing && m_Count > 0)
                {
                    int r = (m_Write - m_Count + Capacity) % Capacity;
                    data[i] = m_Ring[r];
                    m_Count--;
                }
                else
                {
                    data[i] = 0f;
                    m_Playing = false;                                    // ran dry: wait for a little to build up again
                }
                sum += data[i] * data[i];
            }
        }
        m_Loudness = data.Length > 0 ? Mathf.Sqrt(sum / data.Length) : 0f;
    }
}
