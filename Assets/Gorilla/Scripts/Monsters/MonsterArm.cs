using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// One monster weapon hand. On your own monster it does the damage; on other players' monsters (and in mirrors)
/// it only looks and sounds right.
///   Saw    hold the trigger: the chain runs; held against a head or arm it saws it off, and NPCs too.
///   Drill  hold the trigger: the bit spins; it bores through bodies, and through any ore in the mine.
///   Hammer a fast punch smashes: heads burst, arms fly off, rock breaks (up to gold-pickaxe ore).
///   Claws  a fast swipe slices whatever the claws pass through; they mine a little too (iron-pickaxe ore).
/// The chainsaw and drill replace the hand, so that hand can't grab; hammer and claw hands still grab.
/// </summary>
[DefaultExecutionOrder(130)]
public class MonsterArm : MonoBehaviour
{
    public enum Kind { Saw, Hammer, Drill, Claws }

    public Kind kind;
    public bool right;
    [Tooltip("Saw: the chain band (its texture scrolls).")]
    public Renderer chain;
    [Tooltip("Drill: the bit, and its long axis in its own space.")]
    public Transform spinner;
    public Vector3 spinAxis = Vector3.right;
    [Tooltip("The parts that hit things (their mesh bounds are the hit shapes).")]
    public Transform[] blades;
    [Tooltip("In a mirror: copy this arm's state instead of reading anything.")]
    public MonsterArm source;

    [System.NonSerialized] public HandGrabber hand;        // only on your own monster
    [System.NonSerialized] public bool remoteRunning;      // other players' monsters: from the network

    public bool ReplacesHand => kind == Kind.Saw || kind == Kind.Drill;
    public bool Powered => kind == Kind.Saw || kind == Kind.Drill;
    public bool Running { get; private set; }
    public float Rev => m_Rev;

    struct Vol { public Transform t; public Vector3 a, b; public float r; public Bounds box; }
    Vol[] m_Vols;
    Renderer m_Renderer;
    AudioSource m_Loop;
    Material m_ChainMat;
    float m_Rev, m_ChainOff, m_Spin, m_Tick, m_Next, m_NextSwish;
    readonly Collider[] m_Hits = new Collider[16];
    readonly Dictionary<Component, float> m_Contact = new Dictionary<Component, float>();
    readonly HashSet<Component> m_Seen = new HashSet<Component>();
    readonly List<Component> m_Forget = new List<Component>();
    static int s_OreLayer = -2;

    void Awake()
    {
        m_Renderer = GetComponent<Renderer>();
        m_RestScale = transform.localScale.x;
        if (chain) m_ChainMat = chain.material;
        var vols = new List<Vol>();
        foreach (var t in blades ?? new Transform[0])
        {
            var mf = t ? t.GetComponent<MeshFilter>() : null;
            if (!mf || !mf.sharedMesh) continue;
            Bounds b = mf.sharedMesh.bounds;
            Vector3 e = b.extents;
            int ax = e.x >= e.y && e.x >= e.z ? 0 : e.y >= e.z ? 1 : 2;
            Vector3 dir = Vector3.zero;
            dir[ax] = 1f;
            float r = Mathf.Max(e[(ax + 1) % 3], e[(ax + 2) % 3]);
            float half = Mathf.Max(e[ax] - r, 0f);
            vols.Add(new Vol { t = t, a = b.center - dir * half, b = b.center + dir * half, r = r, box = b });
        }
        m_Vols = vols.ToArray();
        if (Powered && !source)
        {
            m_Loop = gameObject.AddComponent<AudioSource>();
            m_Loop.clip = MonsterAudio.Get(kind == Kind.Saw ? MonsterSound.SawEngine : MonsterSound.DrillMotor);
            m_Loop.loop = true;
            m_Loop.spatialBlend = 1f;
            m_Loop.minDistance = 1f;
            m_Loop.maxDistance = 25f;
            m_Loop.rolloffMode = AudioRolloffMode.Logarithmic;
            m_Loop.volume = 0f;
            m_Loop.playOnAwake = false;
        }
    }

    float m_RestScale = 1f;
    // Drawn, and not shrunk away with a torn-off arm.
    bool Shown => (!m_Renderer || m_Renderer.enabled) && gameObject.activeInHierarchy && transform.localScale.x > m_RestScale * 0.5f;

    void Update()
    {
        bool shown = Shown;
        if (source)
        {
            Running = source.Running;
            m_Rev = source.Rev;
        }
        else if (Powered)
        {
            bool want = hand ? hand.isActiveAndEnabled && Trigger() > 0.25f : remoteRunning;
            Running = want && shown;
            m_Rev = Mathf.MoveTowards(m_Rev, Running ? 1f : 0f, Time.deltaTime * (Running ? 5f : 2.2f));
        }
        if (m_Loop)
        {
            float vol, pitch;
            if (kind == Kind.Saw) { vol = shown ? 0.1f + 0.65f * m_Rev : 0f; pitch = 0.72f + 0.8f * m_Rev; }
            else { vol = shown ? 0.7f * m_Rev : 0f; pitch = 0.45f + 0.85f * m_Rev; }
            m_Loop.volume = vol;
            m_Loop.pitch = pitch;
            if (vol > 0.001f && !m_Loop.isPlaying) m_Loop.Play();
            else if (vol <= 0.001f && m_Loop.isPlaying) m_Loop.Stop();
        }
        if (m_ChainMat)
        {
            m_ChainOff = (m_ChainOff + Time.deltaTime * m_Rev * 9f) % 100f;
            m_ChainMat.mainTextureOffset = new Vector2(-m_ChainOff, 0f);
        }
        m_Spin = (m_Spin + Time.deltaTime * m_Rev * 1500f) % 360f;
        if (hand && Running && Time.frameCount % 4 == 0) hand.Buzz(0.12f + 0.1f * m_Rev);
    }

    void LateUpdate()
    {
        if (spinner) spinner.rotation = spinner.rotation * Quaternion.AngleAxis(m_Spin, spinAxis);
        if (m_Rev > 0.01f)                                                  // the engine shakes it a little
        {
            Vector3 j = Random.insideUnitSphere * 0.0012f * m_Rev * transform.lossyScale.x * 100f;
            transform.position += j * 0.01f;
            if (chain) chain.transform.position += j * 0.01f;
        }
        if (hand && hand.isActiveAndEnabled && Shown) Hit();
    }

    float Trigger()
    {
        var d = InputDevices.GetDeviceAtXRNode(hand.node);
        return d.isValid && d.TryGetFeatureValue(CommonUsages.trigger, out float t) ? t : 0f;
    }

    // ------------------------------------------------------------------ hitting (your own monster only)
    void Hit()
    {
        float scale = Mathf.Max(hand.Scale, 0.01f);
        Vector3 vel = hand.Velocity / scale;
        float speed = vel.magnitude;
        if (s_OreLayer == -2) s_OreLayer = LayerMask.NameToLayer("Ore");
        int mask = hand.grabLayers | (s_OreLayer >= 0 ? 1 << s_OreLayer : 0);
        m_Seen.Clear();
        bool tick = Time.time >= m_Tick;
        switch (kind)
        {
            case Kind.Saw:
                if (Running) Touch(mask, tick, 0.42f, 9f, 24f, false);
                if (tick) m_Tick = Time.time + 0.15f;
                break;
            case Kind.Drill:
                if (Running) Touch(mask, tick, 0.7f, 8f, 18f, true);
                if (tick) m_Tick = Time.time + 0.12f;
                break;
            case Kind.Hammer:
                if (speed > 2.4f && Time.time >= m_Next) Strike(mask, vel, speed, true);
                break;
            case Kind.Claws:
                if (speed > 3.2f && Time.time >= m_NextSwish)
                {
                    m_NextSwish = Time.time + 0.35f;
                    MonsterAudio.Play(MonsterSound.Slash, transform.position, 0.35f);
                }
                if (speed > 2.2f && Time.time >= m_Next) Strike(mask, vel, speed, false);
                break;
        }
        m_Forget.Clear();
        foreach (var k in m_Contact.Keys)
            if (!m_Seen.Contains(k)) m_Forget.Add(k);
        foreach (var k in m_Forget) m_Contact.Remove(k);
    }

    int Overlap(Vol v, int mask)
    {
        if (kind == Kind.Hammer)
        {
            Vector3 c = v.t.TransformPoint(v.box.center);
            Vector3 half = Vector3.Scale(v.box.extents, v.t.lossyScale) * 1.05f;
            return Physics.OverlapBoxNonAlloc(c, half, m_Hits, v.t.rotation, mask, QueryTriggerInteraction.Ignore);
        }
        float r = v.r * v.t.lossyScale.x * (kind == Kind.Claws ? 1.6f : 1.15f);
        return Physics.OverlapCapsuleNonAlloc(v.t.TransformPoint(v.a), v.t.TransformPoint(v.b), r, m_Hits, mask, QueryTriggerInteraction.Ignore);
    }

    float Hold(Component key)
    {
        m_Seen.Add(key);
        m_Contact.TryGetValue(key, out float t);
        t += Time.deltaTime;
        m_Contact[key] = t;
        return t;
    }

    // Saw and drill: whatever stays in the running blade gets cut / bored through.
    void Touch(int mask, bool tick, float through, float hit, float npcDamage, bool mines)
    {
        foreach (var v in m_Vols)
        {
            int n = Overlap(v, mask);
            Vector3 mid = v.t.TransformPoint((v.a + v.b) * 0.5f);
            Vector3 dir = (v.t.TransformPoint(v.b) - v.t.TransformPoint(v.a)).normalized;
            for (int i = 0; i < n; i++)
            {
                var c = m_Hits[i];
                Vector3 p = c.ClosestPoint(mid);
                var net = c.GetComponent<NetBodyPart>();
                if (net)
                {
                    if (!net.owner || net.owner.HasStateAuthority) continue;   // your own body
                    float held = Hold(net);
                    if (tick)
                    {
                        net.owner.SendHit(net.bit, hit, p, dir, hand);
                        hand.Buzz(0.6f);
                    }
                    if (held >= through)
                    {
                        net.owner.RequestRip(net.bit, hand, false);
                        MonsterAudio.Play(MonsterSound.Cut, p);
                        hand.Buzz(1f);
                    }
                    continue;
                }
                var part = c.attachedRigidbody ? c.attachedRigidbody.GetComponent<GorePart>() : null;
                var npc = part ? part.npc : c.GetComponentInParent<GorillaNPC>();
                if (npc)
                {
                    if (c.GetComponent<NpcGoreSpot>()) continue;
                    float held = Hold(part ? (Component)part : npc);
                    if (tick)
                    {
                        npc.HitEffect(p, dir, 30f);
                        if (part) part.Damage(npcDamage, p, dir);
                        hand.Buzz(0.6f);
                    }
                    if (part && part.Attached && held >= through)
                    {
                        npc.Chop(part, p, dir * 2f);
                        MonsterAudio.Play(MonsterSound.Cut, p);
                        hand.Buzz(1f);
                    }
                    continue;
                }
                if (!mines || !tick || !CaveWorld.Instance) continue;
                var node = c.GetComponentInParent<OreNode>();
                if (!node || node.Broken) continue;
                Hold(node);
                node.Chip(p, 2.5f, false);
                CaveWorld.Instance.Hit(node, 48f * 0.12f);
                hand.Buzz(0.5f);
            }
        }
    }

    // Hammer and claws: a fast hit.
    void Strike(int mask, Vector3 vel, float speed, bool hammer)
    {
        foreach (var v in m_Vols)
        {
            int n = Overlap(v, mask);
            for (int i = 0; i < n; i++)
            {
                var c = m_Hits[i];
                Vector3 p = c.ClosestPoint(v.t.TransformPoint(v.box.center));
                var net = c.GetComponent<NetBodyPart>();
                if (net)
                {
                    if (!net.owner || net.owner.HasStateAuthority) continue;
                    if (hammer)
                    {
                        if (net.bit == 1 && speed >= 4.2f) net.owner.RequestRip(1, hand, true);        // head smashed
                        else net.owner.SendHit(net.bit, speed * 30f, p, vel.normalized, hand);
                    }
                    else net.Chop(hand, p, vel, true, speed);                                       // sliced off
                    Landed(p, hammer);
                    return;
                }
                var part = c.attachedRigidbody ? c.attachedRigidbody.GetComponent<GorePart>() : null;
                var npc = part ? part.npc : c.GetComponentInParent<GorillaNPC>();
                if (npc)
                {
                    if (c.GetComponent<NpcGoreSpot>()) continue;
                    if (hammer)
                    {
                        if (part && part.Attached && part.kind == GorePart.Kind.Head && speed >= 4.2f) part.Crush();
                        else npc.Punch(c, p, vel * 2.2f, true);
                    }
                    else if (part && part.Attached) npc.Chop(part, p, vel);
                    else if (part) part.Damage(speed * 10f, p, vel.normalized);
                    else npc.HitEffect(p, vel.normalized, speed * 8f);
                    Landed(p, hammer);
                    return;
                }
                if (!CaveWorld.Instance) continue;
                var node = c.GetComponentInParent<OreNode>();
                if (!node || node.Broken) continue;
                int tier = hammer ? 3 : 2;
                bool tooHard = CaveSave.ToolNeeded[(int)node.ore] > tier;
                node.Chip(p, speed * (hammer ? 1.6f : 1.0f), tooHard);
                if (tooHard) CaveWrist.Flash("TOO HARD FOR " + (hammer ? "HAMMER FISTS" : "CLAWS"));
                else CaveWorld.Instance.Hit(node, speed * CaveSave.ToolPower[tier]);
                Landed(p, hammer);
                return;
            }
        }
    }

    void Landed(Vector3 p, bool hammer)
    {
        m_Next = Time.time + (hammer ? 0.35f : 0.25f);
        hand.Buzz(1f);
        MonsterAudio.Play(hammer ? MonsterSound.Smash : MonsterSound.Cut, p, hammer ? 1f : 0.8f);
    }
}
