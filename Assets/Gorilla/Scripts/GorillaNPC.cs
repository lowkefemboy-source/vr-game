using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The gorilla you can tear apart. Owns all gore effects: artery spurts that pulse like a heartbeat,
/// a blood mist and flying meat chunks when something rips, torn vessels / spinal cord that stretch
/// and snap, drips, splats, a growing blood pool, layered 3D sounds, a flinch while it's alive,
/// leaning into your pull, and death spasms when the head comes off.
/// </summary>
public class GorillaNPC : MonoBehaviour
{
    public Rigidbody torso;
    public Material bloodDropMaterial;
    public Material bloodSplatMaterial;
    public Material strandMaterial;
    public Material chunkMaterial;
    public Material boneMaterial;
    [Header("Torn in half")]
    [Tooltip("The cut faces: Gorilla/Meat with the body cross-section (Ape_Wound_Torso).")]
    public Material cutFaceMaterial;
    [Tooltip("The cross-section's relief (a readable texture): the cut faces bulge where organs and bones are.")]
    public Texture2D cutFaceRelief;
    [Tooltip("Heart, lung, liver, stomach, kidney (the GoreMeshes.Organ order).")]
    public Material[] organMaterials;
    [Tooltip("Strings of tissue: muscle, fat, membrane, vessel.")]
    public Material[] fiberMaterials;
    [Tooltip("Surfaces blood can land on and leave splats.")]
    public LayerMask bloodHitLayers = ~0;
    public int maxSplats = 90;
    public int maxChunks = 50;
    [Header("Intact body")]
    [Tooltip("Skinned body versions by ripped-part mask (head 1, left arm 2, right arm 4). Only one is shown.")]
    public Renderer[] intactVariants;
    [Tooltip("Bones of the intact body: torso, head, left arm, right arm.")]
    public Transform[] skinBones;
    [Tooltip("Physics bodies the bones follow, same order.")]
    public Transform[] bodies;

    const float FlinchTime = 0.7f;
    const int Voices = 16;

    int m_Removed;
    Vector3[] m_PosOffset;
    Quaternion[] m_RotOffset;
    GorePart[] m_Parts;
    Vector3 m_HomePos, m_Lean;
    Quaternion m_HomeRot;
    float m_Flinch, m_NextPatter;
    AudioSource[] m_Voices;
    int m_NextVoice;
    readonly Queue<GameObject> m_Splats = new Queue<GameObject>();
    readonly Queue<GameObject> m_Chunks = new Queue<GameObject>();
    static Mesh s_Quad;
    static Mesh[] s_ChunkMeshes;
    static PhysicsMaterial s_ChunkPhysics;

    public bool Dead { get; private set; }

    /// <summary>The gore gorilla in this map (its blood, sounds and meat are also used when players get ripped).</summary>
    public static GorillaNPC Any { get; private set; }
    /// <summary>This player tore a part off / crushed the head here (multiplayer tells the others).</summary>
    public static event System.Action<GorillaNPC, GorePart> LocalRipped, LocalCrushed;
    bool m_Replicating;

    void OnDestroy()
    {
        if (Any == this) Any = null;
    }

    void Start()
    {
        Any = this;
        int n = Mathf.Min(skinBones?.Length ?? 0, bodies?.Length ?? 0);
        m_PosOffset = new Vector3[n];
        m_RotOffset = new Quaternion[n];
        for (int i = 0; i < n; i++)
        {
            m_RotOffset[i] = Quaternion.Inverse(bodies[i].rotation) * skinBones[i].rotation;
            m_PosOffset[i] = Quaternion.Inverse(bodies[i].rotation) * (skinBones[i].position - bodies[i].position);
        }
        ShowVariant(0);
        m_Parts = GetComponentsInChildren<GorePart>();
        Spots = GetComponentsInChildren<NpcGoreSpot>(true);
        // The body pieces overlap a little at the cuts. If they could collide, a ripped part would be
        // shoved violently out of the body (that's what sent parts flying).
        var cols = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
            for (int j = i + 1; j < cols.Length; j++)
                Physics.IgnoreCollision(cols[i], cols[j], true);
        if (torso)
        {
            m_HomePos = torso.position;
            m_HomeRot = torso.rotation;
        }
        GoreAudio.Prewarm();                    // load/build all sounds now, not in the middle of the first rip
        Voice();
    }

    // The smooth intact body follows the physics pieces, so joints bend and stretch without seams.
    void LateUpdate()
    {
        if (m_PosOffset == null) return;
        for (int i = 0; i < m_PosOffset.Length; i++)
        {
            if (!bodies[i] || !skinBones[i]) continue;
            skinBones[i].SetPositionAndRotation(bodies[i].position + bodies[i].rotation * m_PosOffset[i],
                                                bodies[i].rotation * m_RotOffset[i]);
        }
    }

    // While alive the body is pinned in place, but it gets dragged toward whoever is pulling on it
    // and shudders when it loses an arm.
    void FixedUpdate()
    {
        if (Dead || !torso || !torso.isKinematic || m_Parts == null) return;
        Vector3 pull = Vector3.zero;
        foreach (var p in m_Parts)
            if (p && p.Attached) pull += p.Stretch * 0.6f;
        pull = Vector3.ClampMagnitude(pull, 0.05f);
        m_Lean = Vector3.Lerp(m_Lean, pull, 1f - Mathf.Exp(-6f * Time.fixedDeltaTime));
        float k = m_Flinch / FlinchTime;
        m_Flinch = Mathf.Max(0f, m_Flinch - Time.fixedDeltaTime);
        torso.MovePosition(m_HomePos + m_Lean + Random.insideUnitSphere * 0.014f * k);
        torso.MoveRotation(m_HomeRot * Quaternion.Euler(Random.insideUnitSphere * 5f * k));
    }

    void ShowVariant(int mask)
    {
        if (intactVariants == null) return;
        for (int i = 0; i < intactVariants.Length; i++)
            if (intactVariants[i]) intactVariants[i].enabled = i == mask;
    }

    // ------------------------------------------------------------------ ripping
    public void OnRip(GorePart part, Rigidbody body, float yank = 0f)
    {
        if (!m_Replicating) LocalRipped?.Invoke(this, part);
        m_Removed |= part.bit;
        ShowVariant(m_Removed);
        Vector3 cut = part.transform.position;
        Vector3 outward = body ? (cut - body.worldCenterOfMass).normalized : Vector3.up;
        bool head = part.kind == GorePart.Kind.Head;

        RipSounds(cut, head);
        Mist(cut, outward);
        Chunks(part.gameObject.layer, cut, outward, head ? 9 : 6);
        if (head && (yank > 2.0f || Random.value < 0.35f)) AttachSpine(part, -outward);   // yanked hard: the spine comes with it
        part.gameObject.AddComponent<GoreImpact>().Setup(this, GoreSound.Thud, 1f, 1.1f, 1f);

        var stump = part.stumpPoints ?? new Transform[0];
        var ends = part.partPoints ?? new Transform[0];
        for (int i = 0; i < stump.Length; i++)
        {
            if (!stump[i]) continue;
            bool artery = stump[i].name.Contains("Artery");
            Vector3 dir = (outward + Random.insideUnitSphere * 0.25f).normalized;
            float delay = i * 0.27f;
            Bleed(stump[i], stump[i].position, dir, artery ? 7f : 3f, artery, delay);
            if (artery) StartCoroutine(SquirtSounds(stump[i], 7f, delay + 0.4f));
            if (i < ends.Length && ends[i])
            {
                bool cord = stump[i].name.Contains("Cord");
                GoreStrand.Create(this, stump[i], ends[i], cord ? 0.014f : 0.008f,
                                  Random.Range(0.25f, 0.55f), strandMaterial);
            }
        }
        foreach (var e in ends)
            if (e) Bleed(e, e.position, -outward, 3.5f, false);
        if (stump.Length == 0) Bleed(body ? body.transform : null, cut, outward, 6f, true);
        Bleed(part.transform, cut, -outward, 2.5f, false);
        StartCoroutine(GrowPool(cut));

        if (head && !Dead)
        {
            Dead = true;
            if (torso) torso.isKinematic = false;
            foreach (var p in GetComponentsInChildren<GorePart>()) p.GoLimp();
            StartCoroutine(DeathSpasms());
        }
        else if (!Dead)
        {
            m_Flinch = FlinchTime;
        }
    }

    // ------------------------------------------------------------------ blood
    /// <summary>Blood from a point. Spurts pulse like a heartbeat and fade; drips are gentle.</summary>
    public void Bleed(Transform parent, Vector3 position, Vector3 direction, float seconds, bool spurt, float delay = 0f)
    {
        var go = new GameObject(spurt ? "Blood Spurt" : "Blood Drip");
        if (parent) go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = seconds;
        main.loop = false;
        main.startDelay = delay;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
        main.startSpeed = spurt ? new ParticleSystem.MinMaxCurve(1.6f, 3.6f) : new ParticleSystem.MinMaxCurve(0.05f, 0.6f);
        main.startSize = spurt ? new ParticleSystem.MinMaxCurve(0.008f, 0.024f) : new ParticleSystem.MinMaxCurve(0.006f, 0.016f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.3f, 0f, 0.01f), new Color(0.68f, 0.02f, 0.03f));
        main.gravityModifier = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 800;

        var emission = ps.emission;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(spurt ? 70 : 12)) });
        var pulse = new AnimationCurve();
        int beats = Mathf.Max(1, Mathf.RoundToInt(seconds * 1.5f));
        for (int i = 0; i < beats; i++)
        {
            float t = i / (float)beats;
            float strength = spurt ? 1f - t * 0.9f : 1f - t * 0.6f;
            pulse.AddKey(t, strength);
            pulse.AddKey(t + 0.22f / beats, 0.05f * strength);
        }
        emission.rateOverTime = new ParticleSystem.MinMaxCurve(spurt ? 190f : 22f, pulse);

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = spurt ? 7f : 30f;
        shape.radius = spurt ? 0.006f : 0.012f;

        SetupBlood(ps, go);
        ps.Play();
        Destroy(go, seconds + delay + 3f);
    }

    /// <summary>A ring of trickling blood for a seam that's being stretched (GorePart drives the rate).</summary>
    public ParticleSystem MakeSeep(float radius)
    {
        var go = new GameObject("Blood Seep");
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.03f, 0.25f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.011f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.3f, 0f, 0.01f), new Color(0.6f, 0.02f, 0.03f));
        main.gravityModifier = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = radius;
        shape.radiusThickness = 0f;
        SetupBlood(ps, go);
        ps.Play();
        return ps;
    }

    void SetupBlood(ParticleSystem ps, GameObject go)
    {
        var collision = ps.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.collidesWith = bloodHitLayers;
        collision.lifetimeLoss = 1f;
        collision.bounce = 0f;
        collision.sendCollisionMessages = true;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.05f;
        renderer.lengthScale = 1.6f;
        renderer.sharedMaterial = bloodDropMaterial;

        go.AddComponent<BloodSplatter>().npc = this;
    }

    /// <summary>Fine blood mist at the moment something tears.</summary>
    void Mist(Vector3 position, Vector3 direction)
    {
        var go = new GameObject("Blood Mist");
        go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.2f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.003f, 0.009f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.45f, 0f, 0.02f), new Color(0.75f, 0.05f, 0.05f));
        main.gravityModifier = 0.7f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 220) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 50f;
        shape.radius = 0.03f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = bloodDropMaterial;
        ps.Play();
        Destroy(go, 2f);
    }

    // ------------------------------------------------------------------ meat chunks
    /// <summary>Lumps of meat flung out of the wound. They bounce, slap the floor and can be picked up.</summary>
    void Chunks(int layer, Vector3 at, Vector3 outward, int count)
    {
        if (!chunkMaterial) return;
        var ignore = GetComponentsInChildren<Collider>();
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("Gore Chunk");
            go.layer = layer;
            float size = Random.Range(0.014f, 0.042f);
            go.transform.SetPositionAndRotation(at + Random.insideUnitSphere * 0.025f, Random.rotation);
            go.transform.localScale = new Vector3(size, size * Random.Range(0.6f, 1f), size * Random.Range(0.7f, 1.2f));
            go.AddComponent<MeshFilter>().sharedMesh = ChunkMesh();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = chunkMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            var col = go.AddComponent<SphereCollider>();
            col.radius = 0.42f;
            col.sharedMaterial = ChunkPhysics();
            foreach (var c in ignore)
                if (c) Physics.IgnoreCollision(col, c);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.03f + size * 3f;
            rb.linearDamping = 0.1f;
            rb.angularDamping = 1.5f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Vector3 dir = (outward + Random.insideUnitSphere * 0.7f + Vector3.up * 0.2f).normalized;
            rb.linearVelocity = dir * Random.Range(0.5f, 1.8f);          // spill out of the wound, not fly off
            rb.angularVelocity = Random.insideUnitSphere * 10f;
            go.AddComponent<GoreImpact>().Setup(this, GoreSound.Splat, 0.35f, 1.3f, 0.35f);
            m_Chunks.Enqueue(go);
            StartCoroutine(Expire(go, Random.Range(40f, 50f)));
        }
        while (m_Chunks.Count > maxChunks)
        {
            var old = m_Chunks.Dequeue();
            if (old) Destroy(old);
        }
    }

    IEnumerator Expire(GameObject go, float after)
    {
        yield return new WaitForSeconds(after);
        while (go && go.GetComponent<Joint>()) yield return new WaitForSeconds(2f);   // someone's holding it
        if (!go) yield break;
        Vector3 s0 = go.transform.localScale;
        for (float t = 0f; t < 1f && go; t += Time.deltaTime)
        {
            go.transform.localScale = s0 * (1f - t);
            yield return null;
        }
        if (go) Destroy(go);
    }

    static Mesh ChunkMesh()
    {
        if (s_ChunkMeshes == null)
        {
            s_ChunkMeshes = new Mesh[4];
            for (int i = 0; i < s_ChunkMeshes.Length; i++) s_ChunkMeshes[i] = MakeChunk(i * 17 + 3);
        }
        return s_ChunkMeshes[Random.Range(0, s_ChunkMeshes.Length)];
    }

    /// <summary>A lumpy blob (noisy UV sphere, about 1 unit across).</summary>
    static Mesh MakeChunk(int seed)
    {
        const int seg = 10, rings = 7;
        var rnd = new System.Random(seed);
        float ox = (float)rnd.NextDouble() * 50f, oy = (float)rnd.NextDouble() * 50f;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        for (int r = 0; r <= rings; r++)
        {
            float v = r / (float)rings, th = v * Mathf.PI;
            for (int s = 0; s <= seg; s++)
            {
                float u = s / (float)seg, ph = u * Mathf.PI * 2f;
                Vector3 n = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                float bump = 0.7f + 0.6f * Mathf.PerlinNoise(ox + n.x * 1.8f + n.z * 0.9f, oy + n.y * 1.8f - n.z * 0.7f);
                verts.Add(n * 0.5f * bump);
                uvs.Add(new Vector2(u, v));
            }
        }
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < seg; s++)
            {
                int a = r * (seg + 1) + s, b = a + seg + 1;
                tris.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
            }
        var mesh = new Mesh { name = "GoreChunk" + seed };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static PhysicsMaterial ChunkPhysics()
    {
        if (!s_ChunkPhysics)
            s_ChunkPhysics = new PhysicsMaterial("Gore Chunk")
            {
                bounciness = 0.12f,
                dynamicFriction = 0.8f,
                staticFriction = 0.9f,
                bounceCombine = PhysicsMaterialCombine.Minimum,
                frictionCombine = PhysicsMaterialCombine.Maximum
            };
        return s_ChunkPhysics;
    }

    // ------------------------------------------------------------------ splats + pool
    IEnumerator GrowPool(Vector3 from)
    {
        yield return new WaitForSeconds(0.8f);
        if (!Physics.Raycast(from + Vector3.up * 0.05f, Vector3.down, out var hit, 3f, bloodHitLayers, QueryTriggerInteraction.Ignore))
            yield break;
        var pool = MakeSplatObject("Blood Pool");
        pool.transform.SetPositionAndRotation(hit.point + hit.normal * 0.002f,
            Quaternion.LookRotation(-hit.normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
        float target = Random.Range(0.45f, 0.65f);
        for (float t = 0f; t < 9f; t += Time.deltaTime)
        {
            float s = target * (1f - Mathf.Exp(-t * 0.45f));
            pool.transform.localScale = new Vector3(s, s * 0.85f, 1f);
            yield return null;
        }
    }

    /// <summary>A blood splat decal; blood landing also patters (rate-limited so it doesn't spam).</summary>
    public void Splat(Vector3 point, Vector3 normal, float scale = 1f, bool sound = true)
    {
        if (!bloodSplatMaterial) return;
        var splat = m_Splats.Count >= maxSplats ? m_Splats.Dequeue() : MakeSplatObject("Blood Splat");
        float size = Random.Range(0.04f, 0.15f) * scale;
        splat.transform.SetPositionAndRotation(point + normal * 0.003f,
            Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
        splat.transform.localScale = new Vector3(size, size * Random.Range(0.7f, 1.3f), 1f);
        m_Splats.Enqueue(splat);
        if (sound && Time.time >= m_NextPatter)
        {
            m_NextPatter = Time.time + Random.Range(0.07f, 0.2f);
            PlayAt(Random.value < 0.65f ? GoreSound.Drip : GoreSound.Splat, point, Random.Range(0.12f, 0.28f));
        }
    }

    GameObject MakeSplatObject(string name)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = bloodSplatMaterial;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    // ------------------------------------------------------------------ sound
    /// <summary>Plays a gore sound in 3D at a point, slightly different pitch each time.</summary>
    public void PlayAt(GoreSound kind, Vector3 position, float volume, float pitch = 1f, float delay = 0f)
    {
        var s = Voice();
        s.transform.position = position;
        s.clip = GoreAudio.Get(kind);
        s.volume = Mathf.Clamp01(volume);
        s.pitch = pitch * Random.Range(0.92f, 1.08f);
        if (delay > 0f) s.PlayDelayed(delay);
        else s.Play();
    }

    AudioSource Voice()
    {
        if (m_Voices == null)
        {
            m_Voices = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++)
            {
                var go = new GameObject("Gore Voice " + i);
                go.transform.SetParent(transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 1f;
                s.rolloffMode = AudioRolloffMode.Logarithmic;
                s.minDistance = 0.7f;
                s.maxDistance = 30f;
                s.dopplerLevel = 0f;
                m_Voices[i] = s;
            }
        }
        for (int i = 0; i < Voices; i++)
        {
            int k = (m_NextVoice + i) % Voices;
            if (m_Voices[k].isPlaying) continue;
            m_NextVoice = (k + 1) % Voices;
            return m_Voices[k];
        }
        var oldest = m_Voices[m_NextVoice];        // all busy: steal the oldest
        m_NextVoice = (m_NextVoice + 1) % Voices;
        return oldest;
    }

    IEnumerator SquirtSounds(Transform at, float seconds, float delay)
    {
        yield return new WaitForSeconds(delay);
        int beats = Mathf.Max(1, Mathf.RoundToInt(seconds * 1.5f));
        for (int i = 0; i < beats && at; i++)
        {
            PlayAt(GoreSound.Squirt, at.position, 0.55f * (1f - i / (float)beats * 0.8f));
            yield return new WaitForSeconds(seconds / beats);
        }
    }

    // ------------------------------------------------------------------ crush / punch / chop
    /// <summary>The monster squeezed (or smashed) the head until it burst.</summary>
    public void OnCrush(GorePart part, Rigidbody body)
    {
        if (!m_Replicating) LocalCrushed?.Invoke(this, part);
        m_Removed |= part.bit;
        ShowVariant(m_Removed);
        Vector3 cut = part.transform.position;
        Vector3 center = part.pieceRenderer ? part.pieceRenderer.bounds.center : cut;
        Vector3 up = body ? (cut - body.worldCenterOfMass).normalized : Vector3.up;
        part.gameObject.SetActive(false);
        Burst(center, up, part.gameObject.layer);
        var stump = part.stumpPoints ?? new Transform[0];
        for (int i = 0; i < stump.Length; i++)
            if (stump[i]) Bleed(stump[i], stump[i].position, (up + Random.insideUnitSphere * 0.3f).normalized, 7f, true, i * 0.2f);
        if (stump.Length == 0) Bleed(body ? body.transform : null, cut, up, 7f, true);
        StartCoroutine(GrowPool(cut));
        if (!Dead)
        {
            Dead = true;
            if (torso) torso.isKinematic = false;
            foreach (var p in GetComponentsInChildren<GorePart>()) p.GoLimp();
            StartCoroutine(DeathSpasms());
        }
    }

    void RipSounds(Vector3 cut, bool head)
    {
        PlayAt(GoreSound.Crack, cut, 1f, head ? 0.8f : 0.9f);   // recorded snaps, pitched down to sound like bone
        PlayAt(GoreSound.Crunch, cut, 0.7f, 0.85f, 0.02f);
        PlayAt(GoreSound.Tear, cut, 0.9f);
        PlayAt(GoreSound.Thud, cut, 0.55f, 0.7f);                // weight under the crack
        PlayAt(GoreSound.Squelch, cut, 0.75f, 1f, 0.07f);
        PlayAt(GoreSound.Squirt, cut, 0.6f, 0.9f, 0.15f);
    }

    // A head bursting: crunches, mist, meat everywhere and the walls painted.
    void Burst(Vector3 center, Vector3 up, int layer)
    {
        PlayAt(GoreSound.Crunch, center, 1f, 0.75f);
        PlayAt(GoreSound.Crack, center, 0.9f, 0.9f, 0.03f);
        PlayAt(GoreSound.Crunch, center, 0.8f, 1.05f, 0.09f);
        PlayAt(GoreSound.Squelch, center, 1f, 0.85f, 0.02f);
        PlayAt(GoreSound.Splat, center, 0.9f, 1f, 0.12f);
        PlayAt(GoreSound.Squirt, center, 0.7f, 0.9f, 0.2f);
        Mist(center, up);
        Mist(center, Random.onUnitSphere);
        Chunks(layer, center, up, 18);
        for (int i = 0; i < 30; i++)
        {
            Vector3 d = Random.onUnitSphere;
            if (Physics.Raycast(center, d, out var hit, 2.5f, bloodHitLayers, QueryTriggerInteraction.Ignore))
                Splat(hit.point, hit.normal, Random.Range(0.8f, 2f), i % 8 == 0);
        }
    }

    // ------------------------------------------------------------------ multiplayer
    GorePart PartByBit(int bit)
    {
        if (m_Parts != null)
            foreach (var p in m_Parts)
                if (p && p.bit == bit) return p;
        return null;
    }

    int MeatLayer => m_Parts != null && m_Parts.Length > 0 && m_Parts[0] ? m_Parts[0].gameObject.layer : gameObject.layer;

    /// <summary>Another player tore this part off: it comes off here too, in their hand while they hold it.</summary>
    public void RemoteRip(int bit, Transform hand, System.Func<bool> held)
    {
        var part = PartByBit(bit);
        if (!part || !part.Attached) return;
        m_Replicating = true;
        part.Rip(0f);
        m_Replicating = false;
        var rb = part.GetComponent<Rigidbody>();
        if (rb && hand) FollowHand.Attach(rb, hand, held);
    }

    /// <summary>Another player crushed this gorilla's head.</summary>
    public void RemoteCrush()
    {
        var part = PartByBit(1);
        if (!part || !part.Attached) return;
        m_Replicating = true;
        part.Crush();
        m_Replicating = false;
    }

    /// <summary>A player's head or arm came off: the same sounds, blood and meat as when this gorilla loses one.</summary>
    public void PlayerRipFx(Vector3 cut, Vector3 outward, bool head, Transform stump, Transform piece)
    {
        RipSounds(cut, head);
        Mist(cut, outward);
        Chunks(MeatLayer, cut, outward, head ? 9 : 6);
        if (stump)
        {
            Bleed(stump, cut, outward, 5f, true);
            StartCoroutine(SquirtSounds(stump, 5f, 0.4f));
        }
        if (piece) Bleed(piece, piece.position, -outward, 3f, false);
        StartCoroutine(GrowPool(cut));
    }

    /// <summary>A player's head was crushed between the monster's hands.</summary>
    public void PlayerCrushFx(Vector3 center, Transform stump)
    {
        Burst(center, Vector3.up, MeatLayer);
        if (stump) Bleed(stump, center, Vector3.up, 6f, true);
        StartCoroutine(GrowPool(center));
    }

    // ------------------------------------------------------------------ eyes and guts
    /// <summary>The eyes and the belly (NpcGoreSpot), in a fixed order every player agrees on.</summary>
    public NpcGoreSpot[] Spots { get; private set; }
    /// <summary>This player gouged an eye / pulled the guts here (multiplayer tells the others).</summary>
    public static event System.Action<GorillaNPC, int, HandGrabber> LocalSpot;

    /// <summary>Another player tore out spot number 'index': it comes out here too, following their hand.</summary>
    public void RemoteSpot(int index, Transform hand, System.Func<bool> held)
    {
        if (Spots == null || index < 0 || index >= Spots.Length || !Spots[index] || Spots[index].Done) return;
        m_Replicating = true;
        Spots[index].TearOut(null, hand, held);
        m_Replicating = false;
    }

    /// <summary>An eye or the guts came out (called by NpcGoreSpot).</summary>
    public void SpotTorn(NpcGoreSpot spot, HandGrabber by, Transform remoteHand, System.Func<bool> held)
    {
        if (!m_Replicating && by && Spots != null) LocalSpot?.Invoke(this, System.Array.IndexOf(Spots, spot), by);
        Transform t = spot.transform;
        if (spot.kind == NpcGoreSpot.Kind.Torso)
        {
            var hands = new List<HandGrabber>(spot.Holders);
            var halves = SplitInHalf(spot);
            if (halves == null) return;
            foreach (var h in hands)                                     // each hand keeps the half it was holding
            {
                if (!h) continue;
                Rigidbody best = null;
                foreach (var half in halves)
                    if (half && (!best || (half.worldCenterOfMass - h.transform.position).sqrMagnitude < (best.worldCenterOfMass - h.transform.position).sqrMagnitude)) best = half;
                if (best) { h.ForceGrab(best, true); halves = System.Array.FindAll(halves, x => x != best); }
            }
            if (!by && remoteHand && halves.Length > 0 && halves[0]) FollowHand.Attach(halves[0], remoteHand, held);
            return;
        }
        Rigidbody piece = spot.kind == NpcGoreSpot.Kind.Guts ? PullGuts(spot) : GougeEye(spot);
        if (!piece) return;
        if (by) by.ForceGrab(piece);
        else if (remoteHand) FollowHand.Attach(piece, remoteHand, held);
        if (!Dead && torso && torso.isKinematic) m_Flinch = FlinchTime;
    }

    bool m_Split;

    /// <summary>
    /// Torn in half down the middle (the "cheese pull"): the body, with whatever is still attached, becomes two
    /// halves with raw cut faces shaped like the cut. Dozens of strands and sheets of tissue stretch between the
    /// faces, thin out as they stretch and snap one by one; organs and a gut chain spill out on their strings,
    /// blood gushes from both faces, and the spine hangs out of one half (rip it free and it's a whip).
    /// </summary>
    Rigidbody[] SplitInHalf(NpcGoreSpot spot)
    {
        if (m_Split) return null;
        m_Split = true;
        var smr = intactVariants != null && m_Removed < intactVariants.Length ? intactVariants[m_Removed] as SkinnedMeshRenderer : null;
        if (!smr) return null;
        Vector3 c = spot.SplitCenter;
        Vector3 sA = spot.StretchA, sB = spot.StretchB, cm = c + (sA + sB) * 0.5f;
        Vector3 fwd = Vector3.ProjectOnPlane(spot.transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3 pulled = Vector3.ProjectOnPlane(spot.SplitAxis, Vector3.up);
        if (pulled.sqrMagnitude > 0.25f)
        {
            right = pulled.normalized;                                    // it tears where you pulled it apart
            fwd = Vector3.Cross(right, Vector3.up).normalized;
        }
        // the body's own axes, for laying the cross-section on the cut (spine at the back, face at the front)
        var frame = new CutFrame { up = spot.transform.up, front = spot.transform.forward, neck = spot.transform.position + spot.transform.up * 0.3f };
        if (m_Parts != null)
            foreach (var p in m_Parts)
            {
                if (!p || p.kind != GorePart.Kind.Head || p.stumpPoints == null) continue;
                Vector3 sum = Vector3.zero;
                int n = 0;
                foreach (var s in p.stumpPoints) if (s) { sum += s.position; n++; }
                if (n > 0) frame.neck = sum / n;
            }
        var baked = new Mesh { indexFormat = IndexFormat.UInt32 };
        smr.BakeMesh(baked, true);
        var toWorld = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
        var halves = new Rigidbody[2];
        var centers = new Vector3[2];
        var rims = new List<Vector3>[2];
        var spines = new Vector3[2];
        for (int side = 0; side < 2; side++)
            halves[side] = HalfMesh(baked, toWorld, smr.sharedMaterials, c, side == 0 ? right : -right, frame, out centers[side], out rims[side], out spines[side]);
        Destroy(baked);
        if (halves[0]) { halves[0].transform.position += sA; halves[0].position = halves[0].transform.position; }   // where the stretched sides were
        if (halves[1]) { halves[1].transform.position += sB; halves[1].position = halves[1].transform.position; }
        var oldSkin = Skin;
        for (int side = 0; side < 2; side++)                               // the wounds and tears stay on the halves
        {
            if (!halves[side] || !oldSkin) continue;
            var ws = halves[side].gameObject.AddComponent<WoundSkin>();
            ws.renderers = new Renderer[] { halves[side].GetComponent<MeshRenderer>() };
            oldSkin.CopyTo(ws, halves[side].transform, side == 0 ? sA : sB, c, side == 0 ? right : -right);
        }

        // the old body goes away: skin, torso, everything still attached
        foreach (var v in intactVariants) if (v) v.enabled = false;
        if (m_Parts != null)
            foreach (var p in m_Parts)
                if (p && p.Attached) p.gameObject.SetActive(false);
        if (torso) torso.gameObject.SetActive(false);
        Dead = true;
        if (!halves[0] || !halves[1]) return halves;

        // the cheese pull: strings of muscle, fat, membrane and vessels stretched between the two raw faces,
        // each rooted in the meat on both sides, thinning as they stretch and letting go one by one
        var organMat = spot.eyeMaterial ? spot.eyeMaterial : chunkMaterial;
        var fibers = fiberMaterials != null && fiberMaterials.Length >= 4 ? fiberMaterials : null;
        var rim = rims[0].Count > 2 ? rims[0] : null;
        float neckUp = Vector3.Dot(frame.neck - c, Vector3.up);
        Vector3? lastRoot = null;
        for (int k = 0; k < 28; k++)
        {
            int type = k < 12 ? 0 : k < 18 ? 1 : k < 23 ? 2 : 3;          // muscle, fat, membrane, vessel
            Vector3 p = c;
            if (k % 3 != 0 && lastRoot.HasValue)                          // most come in little bundles torn from one spot
                p = lastRoot.Value + (Vector3.up * Random.Range(-1f, 1f) + fwd * Random.Range(-1f, 1f)) * 0.018f;
            else
            for (int tries = 0; tries < 8; tries++)                      // rooted in the body, not the split head
            {
                p = rim != null ? centers[0] + (rim[Random.Range(0, rim.Count)] - centers[0]) * Mathf.Sqrt(Random.value) * 0.9f
                                : c + Vector3.up * Random.Range(-0.2f, 0.2f) + fwd * Random.Range(-0.1f, 0.1f);
                if (Vector3.Dot(p - c, Vector3.up) < neckUp - 0.02f) break;
            }
            p -= right * Vector3.Dot(p - c, right);                       // on the cut plane
            float over = Vector3.Dot(p - c, Vector3.up) - (neckUp - 0.03f);
            if (over > 0f) p -= Vector3.up * over;                        // never across the split head
            lastRoot = p;
            Vector3 drift = (Vector3.up * Random.Range(-1f, 1f) + fwd * Random.Range(-1f, 1f)) * Random.Range(0.01f, 0.06f);
            var a = new GameObject("strand end").transform;
            a.SetParent(halves[0].transform, true);
            a.position = p + right * 0.008f + sA;
            var b = new GameObject("strand end").transform;
            b.SetParent(halves[1].transform, true);
            b.position = p + drift - right * 0.008f + sB;
            float thick, snap, flat = 1f;
            Material mat;
            switch (type)
            {
                case 0:
                    thick = Random.Range(0.006f, 0.018f);
                    snap = Mathf.Lerp(0.1f, 0.75f, Mathf.Pow(Random.value, 1.3f));
                    mat = fibers != null ? fibers[0] : chunkMaterial;
                    break;
                case 1:
                    thick = Random.Range(0.005f, 0.012f);
                    snap = Random.Range(0.07f, 0.35f);
                    mat = fibers != null ? fibers[1] : organMat;
                    break;
                case 2:
                    thick = Random.Range(0.035f, 0.07f);
                    snap = Random.Range(0.12f, 0.45f);
                    flat = 0.18f;
                    mat = fibers != null ? fibers[2] : organMat;
                    break;
                default:
                    thick = Random.Range(0.006f, 0.011f);
                    snap = Random.Range(0.35f, 1.1f);
                    mat = fibers != null ? fibers[3] : strandMaterial;
                    break;
            }
            GoreStrand.Create(this, a, b, thick, snap, mat, flat);
        }
        // organs spilling out, each still hanging on by a vessel (the meat chunks fly first, and nothing that
        // starts inside something else gets shoved out of it: that used to blast the organs metres away)
        Chunks(MeatLayer, cm, Vector3.up, 16);
        var colliders = new List<Collider>(GetComponentsInChildren<Collider>(true)) { halves[0].GetComponent<Collider>(), halves[1].GetComponent<Collider>() };
        foreach (var ch in m_Chunks)
            if (ch) colliders.AddRange(ch.GetComponents<Collider>());
        var organs = new (GoreMeshes.Organ kind, float mass)[]
        {
            (GoreMeshes.Organ.Heart, 0.35f), (GoreMeshes.Organ.Lung, 0.45f), (GoreMeshes.Organ.Lung, 0.45f),
            (GoreMeshes.Organ.Liver, 0.6f), (GoreMeshes.Organ.Stomach, 0.3f), (GoreMeshes.Organ.Kidney, 0.15f), (GoreMeshes.Organ.Kidney, 0.15f),
        };
        var vessel = fibers != null ? fibers[3] : strandMaterial;
        foreach (var (kind, mass) in organs)
        {
            var o = new GameObject("Organ " + kind) { layer = MeatLayer };
            o.transform.position = cm + Vector3.up * Random.Range(-0.12f, 0.18f) + fwd * Random.Range(-0.02f, 0.08f);
            o.transform.rotation = Random.rotation;
            var mesh = GoreMeshes.Get(kind);
            o.AddComponent<MeshFilter>().sharedMesh = mesh;
            int mi = (int)kind;
            o.AddComponent<MeshRenderer>().sharedMaterial = organMaterials != null && mi < organMaterials.Length && organMaterials[mi] ? organMaterials[mi] : organMat;
            var mc = o.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = true;
            var rb = o.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.maxDepenetrationVelocity = 0.8f;
            rb.linearVelocity = (Random.insideUnitSphere * 0.4f + fwd * 0.3f);
            o.AddComponent<GoreImpact>().Setup(this, GoreSound.Splat, 0.6f, 1.2f, 0.6f);
            GoreStrand.Create(this, halves[Random.Range(0, 2)].transform, o.transform, 0.009f, Random.Range(0.55f, 1.2f), vessel);
            colliders.Add(mc);
            Destroy(o, 150f);
        }
        GutChain(halves[0], halves[1], c + sA, c + sB, colliders, organMaterials != null && organMaterials.Length > 5 && organMaterials[5] ? organMaterials[5] : organMat);
        Spine(halves[0], spines[0] + sA, colliders);
        foreach (var a in colliders)
            foreach (var b in colliders)
                if (a && b && a != b) Physics.IgnoreCollision(a, b, true);

        // a long wet tear: muscle, then the spine cracking, then everything letting go
        PlayAt(GoreSound.Tear, c, 1f, 0.62f);
        PlayAt(GoreSound.Crunch, c, 1f, 0.7f, 0.05f);
        PlayAt(GoreSound.Squelch, c, 1f, 0.8f, 0.08f);
        PlayAt(GoreSound.Crack, c, 1f, 0.55f, 0.12f);
        PlayAt(GoreSound.Squirt, c, 0.9f, 0.9f, 0.16f);
        PlayAt(GoreSound.Tear, c, 0.9f, 0.8f, 0.24f);
        PlayAt(GoreSound.Squelch, c, 0.9f, 1.0f, 0.32f);
        PlayAt(GoreSound.Splat, c, 1f, 0.8f, 0.45f);
        PlayAt(GoreSound.Tear, c, 0.7f, 1.0f, 0.55f);
        Mist(cm, Vector3.up);
        Mist(cm, right);
        Mist(cm, -right);
        Bleed(halves[0].transform, centers[0] + sA, -right + Vector3.down * 0.25f, 7f, true);
        Bleed(halves[1].transform, centers[1] + sB, right + Vector3.down * 0.25f, 7f, true, 0.25f);
        Bleed(halves[0].transform, centers[0] + sA, Vector3.down, 8f, false, 0.4f);
        Bleed(halves[1].transform, centers[1] + sB, Vector3.down, 8f, false, 0.5f);
        StartCoroutine(GrowPool(cm));
        // the strings of tissue that formed across the tears while it stretched stay on the halves
        foreach (var (pa, pb) in spot.PreStrands)
        {
            if (pa) pa.SetParent(halves[0].transform, true);
            if (pb) pb.SetParent(halves[1].transform, true);
        }
        if (Skin) Skin.ClearSplit();
        return halves;
    }

    struct CutFrame
    {
        public Vector3 up, front, neck;
    }

    /// <summary>
    /// The part of the baked body on one side of the cut, as its own physics object, with a raw face filling the
    /// cut: the body's outline at the cut, filled with the cross-section (spine at the back, organs, ribs and
    /// breastbone at the front, skull and brain in the head), lumpy where organs and bones are, with the cut skin
    /// and a layer of fat round its edge, and broken ribs poking out.
    /// </summary>
    Rigidbody HalfMesh(Mesh m, Matrix4x4 toWorld, Material[] mats, Vector3 c, Vector3 keep, CutFrame frame, out Vector3 capCenter, out List<Vector3> rim, out Vector3 spineAt)
    {
        capCenter = c;
        spineAt = c;
        rim = new List<Vector3>();
        var verts = m.vertices;
        var norms = m.normals;
        var tans = m.tangents;
        var uvs = m.uv;
        var map = new Dictionary<int, int>();
        var v = new List<Vector3>();
        var nn = new List<Vector3>();
        var tt = new List<Vector4>();
        var uu = new List<Vector2>();
        var cc = new List<Color>();
        var subs = new List<int>[m.subMeshCount + 1];
        for (int s = 0; s < m.subMeshCount; s++)
        {
            subs[s] = new List<int>();
            var tri = m.GetTriangles(s);
            for (int i = 0; i < tri.Length; i += 3)
            {
                Vector3 mid = (toWorld.MultiplyPoint3x4(verts[tri[i]]) + toWorld.MultiplyPoint3x4(verts[tri[i + 1]]) + toWorld.MultiplyPoint3x4(verts[tri[i + 2]])) / 3f;
                if (Vector3.Dot(mid - c, keep) < 0f) continue;
                for (int k = 0; k < 3; k++)
                {
                    int vi = tri[i + k];
                    if (!map.TryGetValue(vi, out int ni))
                    {
                        ni = v.Count;
                        map[vi] = ni;
                        v.Add(toWorld.MultiplyPoint3x4(verts[vi]));
                        nn.Add(norms.Length > vi ? toWorld.MultiplyVector(norms[vi]) : Vector3.up);
                        Vector4 t4 = tans.Length > vi ? tans[vi] : new Vector4(1f, 0f, 0f, 1f);
                        Vector3 t3 = toWorld.MultiplyVector(t4);
                        tt.Add(new Vector4(t3.x, t3.y, t3.z, t4.w));
                        uu.Add(uvs.Length > vi ? uvs[vi] : Vector2.zero);
                        cc.Add(Color.white);
                    }
                    subs[s].Add(ni);
                }
            }
        }
        if (v.Count < 4) return null;

        // axes on the cut plane: up the body, and toward its front
        Vector3 n = -keep;                                                   // the face looks toward the other half
        Vector3 pu = Vector3.ProjectOnPlane(frame.up, keep);
        if (pu.sqrMagnitude < 0.01f) pu = Vector3.ProjectOnPlane(Vector3.up, keep);
        pu.Normalize();
        Vector3 pf = Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(frame.front, keep), pu);
        if (pf.sqrMagnitude < 0.04f) pf = Vector3.Cross(keep, pu);
        pf.Normalize();

        // the body's outline where it was cut
        const int Bins = 48;
        var rad = new float[Bins];
        Vector2 sum = Vector2.zero;
        var near = new List<Vector2>();
        foreach (var p in v)
        {
            if (Vector3.Dot(p - c, keep) > 0.07f) continue;
            var q = new Vector2(Vector3.Dot(p - c, pu), Vector3.Dot(p - c, pf));
            near.Add(q);
            sum += q;
        }
        int faceSub = m.subMeshCount;
        subs[faceSub] = new List<int>();
        bool faceOk = near.Count >= 6;
        var outline = new Vector2[Bins];
        float yMin = 0f, yMax = 0f, neckH = 0f;
        bool head = false;
        Vector2 mid2 = Vector2.zero;

        // where a point of the cut sits in the cross-section picture (u back -> front at its height, v up the body)
        void Width(float y, out float lo, out float hi)
        {
            lo = float.MaxValue;
            hi = float.MinValue;
            for (int i = 0; i < Bins; i++)
            {
                Vector2 a0 = outline[i], a1 = outline[(i + 1) % Bins];
                if ((y < a0.x) == (y < a1.x)) continue;
                float x = Mathf.Lerp(a0.y, a1.y, (y - a0.x) / (a1.x - a0.x));
                lo = Mathf.Min(lo, x);
                hi = Mathf.Max(hi, x);
            }
            if (lo > hi) { lo = mid2.y - 0.01f; hi = mid2.y + 0.01f; }
        }
        Vector2 SectionUV(Vector2 q)
        {
            float vv = head ? (q.x < neckH ? 0.7f * Mathf.InverseLerp(yMin, neckH, q.x) : 0.7f + 0.3f * Mathf.InverseLerp(neckH, yMax, q.x))
                            : 0.72f * Mathf.InverseLerp(yMin, Mathf.Max(neckH, yMin + 0.05f), q.x);
            Width(q.x, out float lo, out float hi);
            return new Vector2(Mathf.Clamp01(Mathf.InverseLerp(lo, hi, q.y)), Mathf.Clamp01(vv));
        }
        Vector3 PointAt(float su, float sv)
        {
            float y = head && sv > 0.7f ? Mathf.Lerp(neckH, yMax, (sv - 0.7f) / 0.3f)
                                        : Mathf.Lerp(yMin, head ? neckH : Mathf.Max(neckH, yMin + 0.05f), sv / (head ? 0.7f : 0.72f));
            Width(y, out float lo, out float hi);
            return c + pu * y + pf * Mathf.Lerp(lo, hi, su) + keep * 0.003f;
        }

        if (faceOk)
        {
            mid2 = sum / near.Count;
            foreach (var q in near)
            {
                Vector2 r = q - mid2;
                int bin = Mathf.Clamp((int)(((Mathf.Atan2(r.y, r.x) / (2f * Mathf.PI)) + 1f) % 1f * Bins), 0, Bins - 1);
                rad[bin] = Mathf.Max(rad[bin], r.magnitude);
            }
            for (int pass = 0; pass < 4; pass++)
                for (int i = 0; i < Bins; i++)
                    if (rad[i] <= 0f) rad[i] = Mathf.Max(rad[(i + Bins - 1) % Bins], rad[(i + 1) % Bins]) * 0.95f;
            float seed = Random.value * 50f;
            var sm = new float[Bins];
            for (int i = 0; i < Bins; i++)                                    // soften spikes, stay a little ragged
                sm[i] = 0.25f * rad[(i + Bins - 1) % Bins] + 0.5f * rad[i] + 0.25f * rad[(i + 1) % Bins];
            for (int i = 0; i < Bins; i++)
                rad[i] = Mathf.Max(sm[i], rad[i] * 0.93f) * (0.985f + 0.03f * Mathf.PerlinNoise(seed + i * 0.7f, 1.3f));
            yMin = float.MaxValue;
            yMax = float.MinValue;
            for (int i = 0; i < Bins; i++)
            {
                float a = (i + 0.5f) / Bins * 2f * Mathf.PI;
                outline[i] = mid2 + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad[i];
                yMin = Mathf.Min(yMin, outline[i].x);
                yMax = Mathf.Max(yMax, outline[i].x);
            }
            neckH = Vector3.Dot(frame.neck - c, pu);
            head = yMax - neckH > 0.12f;
            capCenter = c + pu * mid2.x + pf * mid2.y + keep * 0.004f;
            spineAt = PointAt(0.235f, 0.6f) - keep * 0.01f;
            float bw = Vector3.Dot(Vector3.Cross(n, pf), pu) >= 0f ? 1f : -1f;
            var faceTan = new Vector4(pf.x, pf.y, pf.z, bw);

            // rings from the skin edge inward: a few at fixed depths (skin, fat, the meat under it), then on to the middle
            float[] inset = { 0f, 0.0035f, 0.009f, 0.016f, 0.026f };
            float[] frac = { 0.84f, 0.67f, 0.5f, 0.34f, 0.19f, 0.07f };
            int rings = inset.Length + frac.Length;
            int first = v.Count;
            var flatPos = new List<Vector3>();
            void FaceVert(Vector2 q, float edge)
            {
                Vector2 st = SectionUV(q);
                float relief = cutFaceRelief && cutFaceRelief.isReadable ? cutFaceRelief.GetPixelBilinear(st.x, st.y).r : 0.5f;
                float fade = Mathf.SmoothStep(0f, 1f, edge / 0.03f);
                float lump = (Mathf.PerlinNoise(seed + st.x * 7f, st.y * 7f) - 0.5f) * 0.012f
                           + (Mathf.PerlinNoise(seed * 2f + st.x * 2.5f, 3f + st.y * 2.5f) - 0.5f) * 0.02f;   // torn, not cut: never flat
                float h = ((relief - 0.5f) * 0.05f + lump) * fade - (1f - fade) * 0.002f;
                Vector3 flatP = c + pu * q.x + pf * q.y + keep * 0.003f;
                flatPos.Add(flatP);
                v.Add(flatP + n * h);
                nn.Add(n);
                tt.Add(faceTan);
                uu.Add(st);
                float rimT = Mathf.Clamp01(1f - edge / 0.026f);
                float deep = Mathf.Clamp01((0.47f - relief) * 5f) * fade;
                cc.Add(new Color(1f - rimT, 1f - deep * 0.85f, 1f, 1f));
            }
            for (int k = 0; k < rings; k++)
            {
                for (int i = 0; i < Bins; i++)
                {
                    float a = (i + 0.5f) / Bins * 2f * Mathf.PI;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    float R = rad[i];
                    float last = Mathf.Max(R - inset[inset.Length - 1], R * 0.55f);
                    float r = k < inset.Length ? Mathf.Max(R - inset[k], R * 0.55f) : last * frac[k - inset.Length];
                    FaceVert(mid2 + dir * r, R - r);
                    if (k == 0) rim.Add(c + pu * (mid2.x + dir.x * r) + pf * (mid2.y + dir.y * r));
                }
            }
            FaceVert(mid2, 1f);
            int centre = v.Count - 1;
            var faceTris = subs[faceSub];
            void Tri(int i0, int i1, int i2)
            {
                Vector3 g = Vector3.Cross(flatPos[i1 - first] - flatPos[i0 - first], flatPos[i2 - first] - flatPos[i0 - first]);
                if (Vector3.Dot(g, n) >= 0f) { faceTris.Add(i0); faceTris.Add(i1); faceTris.Add(i2); }
                else { faceTris.Add(i0); faceTris.Add(i2); faceTris.Add(i1); }
            }
            for (int k = 0; k < rings - 1; k++)
                for (int i = 0; i < Bins; i++)
                {
                    int a0 = first + k * Bins + i, a1 = first + k * Bins + (i + 1) % Bins;
                    int b0 = a0 + Bins, b1 = a1 + Bins;
                    Tri(a0, a1, b0);
                    Tri(a1, b1, b0);
                }
            for (int i = 0; i < Bins; i++)
                Tri(first + (rings - 1) * Bins + i, first + (rings - 1) * Bins + (i + 1) % Bins, centre);
            // smooth normals over the lumpy face
            var acc = new Vector3[v.Count - first];
            for (int i = 0; i < faceTris.Count; i += 3)
            {
                int i0 = faceTris[i], i1 = faceTris[i + 1], i2 = faceTris[i + 2];
                Vector3 g = Vector3.Cross(v[i1] - v[i0], v[i2] - v[i0]);
                acc[i0 - first] += g;
                acc[i1 - first] += g;
                acc[i2 - first] += g;
            }
            for (int i = 0; i < acc.Length; i++)
                nn[first + i] = acc[i].sqrMagnitude > 1e-12f && Vector3.Dot(acc[i], n) > 0f ? acc[i].normalized : n;
        }

        Vector3 pivot = Vector3.zero;
        for (int i = 0; i < v.Count; i++) pivot += v[i];
        pivot /= v.Count;
        for (int i = 0; i < v.Count; i++) v[i] -= pivot;
        var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(v);
        mesh.SetNormals(nn);
        mesh.SetTangents(tt);
        mesh.SetUVs(0, uu);
        mesh.SetColors(cc);
        mesh.subMeshCount = subs.Length;
        for (int s = 0; s < subs.Length; s++) mesh.SetTriangles(subs[s], s);
        mesh.RecalculateBounds();
        var allMats = new Material[subs.Length];
        for (int i = 0; i < mats.Length && i < allMats.Length; i++) allMats[i] = mats[i];
        allMats[faceSub] = cutFaceMaterial ? cutFaceMaterial : chunkMaterial;
        var go = new GameObject("Torn Half") { layer = MeatLayer };
        go.transform.position = pivot;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = allMats;
        var mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;
        mc.convex = true;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 12f;
        rb.angularDamping = 0.8f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        go.AddComponent<GoreImpact>().Setup(this, GoreSound.Thud, 1f, 1.1f, 1f);

        // broken ribs poking out of the chest wall at the front, and beside the spine at the back
        if (faceOk)
        {
            var bone = boneMaterial ? boneMaterial : chunkMaterial;
            var ribMesh = GoreMeshes.Rib();
            for (int k = 0; k < 5; k++)
            {
                bool front = k < 3;
                float su = front ? Random.Range(0.83f, 0.91f) : Random.Range(0.3f, 0.34f);
                float sv = Random.Range(0.44f, 0.63f);
                Vector3 at = PointAt(su, sv);
                Vector3 dir = (n + pf * Random.Range(-0.35f, 0.15f) + pu * Random.Range(-0.4f, 0.1f)).normalized;
                var b = new GameObject("Broken Rib");
                b.transform.SetParent(go.transform, true);
                b.transform.SetPositionAndRotation(at - dir * 0.01f, Quaternion.FromToRotation(Vector3.up, dir) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                b.transform.localScale = new Vector3(0.008f, Random.Range(0.018f, 0.036f), 0.008f);
                b.AddComponent<MeshFilter>().sharedMesh = ribMesh;
                b.AddComponent<MeshRenderer>().sharedMaterial = bone;
            }
        }
        Destroy(go, 180f);
        return rb;
    }

    void GutChain(Rigidbody a, Rigidbody b, Vector3 pA, Vector3 pB, List<Collider> colliders, Material mat)
    {
        var pts = new List<Transform>();
        Vector3 dirAB = (pB - pA).sqrMagnitude > 1e-6f ? (pB - pA).normalized : (b.position - a.position).normalized;
        var startAnchor = new GameObject("gut end").transform;
        startAnchor.SetParent(a.transform, true);
        startAnchor.position = pA;
        pts.Add(startAnchor);
        Rigidbody prev = a;
        int n = 14;
        for (int i = 0; i < n; i++)
        {
            var link = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            link.name = "Gut";
            link.layer = MeatLayer;
            link.transform.position = Vector3.Lerp(pA, pB, (i + 1f) / (n + 1f)) + Vector3.down * (0.05f + 0.035f * Mathf.Sin(i * 0.9f)) + Vector3.Cross(Vector3.up, dirAB) * (0.06f * Mathf.Cos(i * 1.3f)) + dirAB * ((i - n * 0.5f) * 0.012f);
            link.transform.localScale = Vector3.one * 0.06f;
            link.GetComponent<Renderer>().enabled = false;                   // the tube draws it
            var rb = link.AddComponent<Rigidbody>();
            rb.mass = 0.1f;
            rb.linearDamping = 1.2f;
            rb.angularDamping = 2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var j = link.AddComponent<ConfigurableJoint>();
            j.connectedBody = prev;
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Limited;
            j.linearLimit = new SoftJointLimit { limit = 0.07f };
            if (prev == a) j.breakForce = 220f;
            colliders.Add(link.GetComponent<Collider>());
            pts.Add(link.transform);
            prev = rb;
            Destroy(link, 240f);
        }
        var end = prev.gameObject.AddComponent<ConfigurableJoint>();
        end.connectedBody = b;
        end.xMotion = end.yMotion = end.zMotion = ConfigurableJointMotion.Limited;
        end.linearLimit = new SoftJointLimit { limit = 0.1f };
        end.breakForce = 220f;
        var endAnchor = new GameObject("gut end").transform;
        endAnchor.SetParent(b.transform, true);
        endAnchor.position = pB;
        pts.Add(endAnchor);
        GutTube.Create(pts.ToArray(), 0.03f, mat, 0.22f, 0.35f);
    }

    static Mesh s_Vertebra;

    // One vertebra: the round body, a disc on top, the spike out the back, a wing each side, the arch round the cord.
    static Mesh VertebraMesh()
    {
        if (s_Vertebra) return s_Vertebra;
        var tmpC = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        var tmpB = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var cyl = tmpC.GetComponent<MeshFilter>().sharedMesh;
        var cube = tmpB.GetComponent<MeshFilter>().sharedMesh;
        var parts = new[]
        {
            new CombineInstance { mesh = cyl, transform = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(0.046f, 0.013f, 0.04f)) },
            new CombineInstance { mesh = cyl, transform = Matrix4x4.TRS(new Vector3(0f, 0.016f, 0f), Quaternion.identity, new Vector3(0.04f, 0.0035f, 0.034f)) },
            new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(0f, -0.006f, -0.042f), Quaternion.Euler(-35f, 0f, 0f), new Vector3(0.012f, 0.012f, 0.05f)) },
            new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(0.028f, 0f, -0.016f), Quaternion.Euler(0f, 20f, 0f), new Vector3(0.036f, 0.01f, 0.012f)) },
            new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(-0.028f, 0f, -0.016f), Quaternion.Euler(0f, -20f, 0f), new Vector3(0.036f, 0.01f, 0.012f)) },
            new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(0f, 0f, -0.024f), Quaternion.identity, new Vector3(0.032f, 0.012f, 0.012f)) },
        };
        s_Vertebra = new Mesh { name = "Vertebra" };
        s_Vertebra.CombineMeshes(parts, true, true);
        s_Vertebra.RecalculateNormals();
        s_Vertebra.RecalculateBounds();
        Destroy(tmpC);
        Destroy(tmpB);
        return s_Vertebra;
    }

    /// <summary>The spine hanging out of a half: real vertebrae with the cord running down their backs. Pull it free and swing it (SpineWhip).</summary>
    void Spine(Rigidbody half, Vector3 p, List<Collider> colliders)
    {
        var links = new Rigidbody[15];
        var cord = new Transform[links.Length + 1];
        var root = new GameObject("cord root").transform;
        root.SetParent(half.transform, true);
        root.position = p + Vector3.up * 0.02f;
        cord[0] = root;
        Rigidbody prev = half;
        var mesh = VertebraMesh();
        var bone = boneMaterial ? boneMaterial : chunkMaterial;
        Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(-transform.forward, Vector3.up).normalized + Vector3.forward * 1e-4f, Vector3.up);
        for (int i = 0; i < links.Length; i++)
        {
            var v = new GameObject(i == 0 ? "Spine (grab here)" : "Vertebra") { layer = MeatLayer };
            v.transform.SetPositionAndRotation(p + Vector3.down * (i * 0.034f), facing);
            v.transform.localScale = Vector3.one * (1.05f - i * 0.025f);              // smaller toward the tail
            v.AddComponent<MeshFilter>().sharedMesh = mesh;
            v.AddComponent<MeshRenderer>().sharedMaterial = bone;
            var bc = v.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.05f, 0.03f, 0.07f);
            bc.center = new Vector3(0f, 0f, -0.012f);
            var rb = v.AddComponent<Rigidbody>();
            rb.mass = i == 0 ? 0.6f : 0.12f;
            rb.angularDamping = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var j = v.AddComponent<ConfigurableJoint>();
            j.connectedBody = prev;
            j.autoConfigureConnectedAnchor = false;
            j.anchor = new Vector3(0f, 0.017f, 0f);
            j.connectedAnchor = prev == half ? half.transform.InverseTransformPoint(p) : new Vector3(0f, -0.017f, 0f);
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
            j.angularXMotion = j.angularZMotion = ConfigurableJointMotion.Limited;
            j.angularYMotion = ConfigurableJointMotion.Limited;
            j.lowAngularXLimit = new SoftJointLimit { limit = -22f };
            j.highAngularXLimit = new SoftJointLimit { limit = 22f };
            j.angularYLimit = new SoftJointLimit { limit = 8f };
            j.angularZLimit = new SoftJointLimit { limit = 18f };
            if (prev == half) j.breakForce = 300f;                                   // yank it out of the body
            var cp = new GameObject("cord").transform;
            cp.SetParent(v.transform, false);
            cp.localPosition = new Vector3(0f, 0f, -0.024f);
            cord[i + 1] = cp;
            colliders.Add(bc);
            links[i] = rb;
            prev = rb;
            Destroy(v, 240f);
        }
        GutTube.Create(cord, 0.0085f, strandMaterial, 0.08f, 0.25f);
        foreach (var l in links)
        {
            var w = l.gameObject.AddComponent<SpineWhip>();
            w.links = links;
            w.npc = this;
        }
        Bleed(links[links.Length - 1].transform, links[links.Length - 1].position, Vector3.down, 4f, false);
    }

    Rigidbody GougeEye(NpcGoreSpot spot)
    {
        Transform t = spot.transform;
        Vector3 p = t.position;
        Vector3 outward = t.forward;
        // the socket: a dark wet cup over where the eye was
        var socket = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.Destroy(socket.GetComponent<Collider>());
        socket.name = "Eye Socket";
        socket.transform.SetParent(t.parent, true);
        socket.transform.position = p - outward * spot.radius * 0.2f;
        socket.transform.localScale = Vector3.one * spot.radius * 2.5f / Mathf.Max(t.parent.lossyScale.x, 1e-4f);
        socket.GetComponent<Renderer>().sharedMaterial = strandMaterial;
        // the eyeball, on its nerve
        var eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        eye.name = "Eyeball";
        eye.layer = MeatLayer;
        eye.transform.position = p + outward * spot.radius;
        eye.transform.rotation = t.rotation;
        eye.transform.localScale = Vector3.one * spot.radius * 2f;
        var r = eye.GetComponent<Renderer>();
        r.sharedMaterials = spot.eyeMaterial ? new[] { spot.eyeMaterial } : new[] { strandMaterial };
        var rb = eye.AddComponent<Rigidbody>();
        rb.mass = 0.05f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        eye.AddComponent<GoreImpact>().Setup(this, GoreSound.Splat, 0.35f, 1.6f, 0.25f);
        foreach (var c in GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(eye.GetComponent<Collider>(), c, true);
        GoreStrand.Create(this, socket.transform, eye.transform, 0.005f, 0.32f, strandMaterial);
        PlayAt(GoreSound.Squelch, p, 0.9f, 1.5f);
        PlayAt(GoreSound.Tear, p, 0.5f, 1.8f, 0.03f);
        PlayAt(GoreSound.Squirt, p, 0.5f, 1.3f, 0.12f);
        Bleed(socket.transform, p, outward, 4f, false);
        Bleed(socket.transform, p, outward + Vector3.down, 2.5f, true, 0.2f);
        Destroy(eye, 120f);
        return rb;
    }

    Rigidbody PullGuts(NpcGoreSpot spot)
    {
        Transform t = spot.transform;
        Vector3 p = t.position;
        Vector3 outward = t.forward;
        // the torn belly: a big ragged hole in the skin itself, the guts coming out of the dark middle of it
        Vector3 bp = p;
        if (SnapToSkin(VisibleSkin, p + outward * 0.04f, out Vector3 sp, out Vector3 _)) bp = sp;
        if (Skin) Skin.AddWound(t, bp, Vector3.up, spot.radius * 1.5f, 0.055f, 1.45f);
        // the intestines: a chain of wet links that unspools as you pull, then snaps free
        var guts = spot.eyeMaterial ? spot.eyeMaterial : chunkMaterial;
        Rigidbody prev = torso, first = null, last = null;
        var colliders = new List<Collider>(GetComponentsInChildren<Collider>());
        var tubePts = new List<Transform> { t };
        int n = 13;
        for (int i = 0; i < n; i++)
        {
            var link = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            link.name = "Gut " + i;
            link.layer = MeatLayer;
            link.transform.position = p + outward * (0.03f + i * 0.02f) + Random.insideUnitSphere * 0.02f;
            link.transform.rotation = Quaternion.LookRotation(Random.onUnitSphere) * Quaternion.Euler(90f, 0f, 0f);
            link.transform.localScale = new Vector3(0.07f, 0.06f, 0.07f);
            link.GetComponent<Renderer>().enabled = false;                       // the tube draws it
            tubePts.Add(link.transform);
            var rb = link.AddComponent<Rigidbody>();
            rb.mass = 0.12f;
            rb.linearDamping = 1.5f;
            rb.angularDamping = 2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var col = link.GetComponent<Collider>();
            foreach (var c in colliders) if (c) Physics.IgnoreCollision(col, c, true);
            colliders.Add(col);
            var j = link.AddComponent<ConfigurableJoint>();
            j.connectedBody = prev;
            j.autoConfigureConnectedAnchor = false;
            j.anchor = Vector3.zero;
            j.connectedAnchor = prev == torso ? torso.transform.InverseTransformPoint(p) : Vector3.zero;
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Limited;
            j.linearLimit = new SoftJointLimit { limit = 0.075f };
            j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Free;
            if (prev == torso) j.breakForce = 260f;          // pull hard enough and it all tears loose
            if (!first) first = rb;
            prev = rb;
            last = rb;
            link.AddComponent<GoreImpact>().Setup(this, GoreSound.Splat, 0.25f, 1.3f, 0.2f);
            Destroy(link, 150f);
        }
        GutTube.Create(tubePts.ToArray(), 0.03f, guts, 0.22f, 0.4f);
        PlayAt(GoreSound.Tear, p, 1f, 0.8f);
        PlayAt(GoreSound.Squelch, p, 1f, 0.9f, 0.05f);
        PlayAt(GoreSound.Squelch, p, 0.8f, 1.1f, 0.25f);
        PlayAt(GoreSound.Splat, p, 0.7f, 0.9f, 0.4f);
        Bleed(t, p, outward + Vector3.down * 0.5f, 6f, true);
        Bleed(t, p, Vector3.down, 6f, false, 0.4f);
        StartCoroutine(GrowPool(p));
        return last;
    }

    /// <summary>A loose copy of one of this gorilla's cut pieces (1 head, 2 left arm, 4 right arm): a player's torn-off part.</summary>
    public Rigidbody MakeLoosePart(int bit, Vector3 position, Quaternion rotation, float scale)
    {
        var src = PartByBit(bit);
        var mf = src && src.pieceRenderer ? src.pieceRenderer.GetComponent<MeshFilter>() : null;
        if (!mf || !mf.sharedMesh) return null;
        var go = new GameObject(src.name + " (torn off)") { layer = src.gameObject.layer };
        go.transform.SetPositionAndRotation(position, rotation);
        go.transform.localScale = src.pieceRenderer.transform.lossyScale * scale;
        go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = src.pieceRenderer.sharedMaterials;
        go.AddComponent<BoxCollider>();
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = bit == 1 ? 3f : 2.5f;
        rb.angularDamping = 0.5f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        go.AddComponent<GoreImpact>().Setup(this, GoreSound.Thud, 1f, 1.1f, 1f);
        Destroy(go, 90f);
        return rb;
    }

    static Mesh s_SkinBake;

    /// <summary>The nearest point on a skinned body's visible surface, and which way the skin faces there.</summary>
    public static bool SnapToSkin(SkinnedMeshRenderer smr, Vector3 p, out Vector3 pos, out Vector3 nrm)
    {
        pos = p;
        nrm = Vector3.up;
        if (!smr || !smr.enabled) return false;
        if (!s_SkinBake) s_SkinBake = new Mesh();
        smr.BakeMesh(s_SkinBake, true);
        var M = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
        Vector3 local = M.inverse.MultiplyPoint3x4(p);
        var v = s_SkinBake.vertices;
        var n = s_SkinBake.normals;
        int best = -1;
        float bd = float.MaxValue;
        for (int i = 0; i < v.Length; i++)
        {
            float d = (v[i] - local).sqrMagnitude;
            if (d < bd) { bd = d; best = i; }
        }
        if (best < 0 || bd > 0.09f) return false;
        pos = M.MultiplyPoint3x4(v[best]);
        if (n.Length > best) nrm = M.MultiplyVector(n[best]).normalized;
        return true;
    }

    /// <summary>The skin that is showing right now (for snapping wounds onto it).</summary>
    public SkinnedMeshRenderer VisibleSkin => intactVariants != null && m_Removed < intactVariants.Length ? intactVariants[m_Removed] as SkinnedMeshRenderer : null;

    WoundSkin m_Skin;

    /// <summary>This gorilla's skin damage (real dents in the body).</summary>
    public WoundSkin Skin
    {
        get
        {
            if (m_Skin) return m_Skin;
            m_Skin = GetComponent<WoundSkin>();
            if (!m_Skin)
            {
                m_Skin = gameObject.AddComponent<WoundSkin>();
                m_Skin.renderers = intactVariants;
                if (intactVariants != null)
                    foreach (var r in intactVariants)
                        if (r is SkinnedMeshRenderer smr)                 // room for the body to stretch without vanishing at the edge of view
                        {
                            var b = smr.localBounds;
                            b.Expand(0.8f);
                            smr.localBounds = b;
                        }
            }
            return m_Skin;
        }
    }

    /// <summary>Which kind of wound a hit on this collider makes: 0 head (round crater), 1 arm (long gash), 2 body (wide crater).</summary>
    public static int WhereOn(Collider hit)
    {
        var gp = hit ? hit.GetComponentInParent<GorePart>() : null;
        if (gp) return gp.kind == GorePart.Kind.Head ? 0 : 1;
        return 2;
    }

    /// <summary>
    /// A real wound where a hit landed: the skin itself is pushed in (a hole with swollen torn lips that moves with
    /// the bone it hit), shaped by where it is - a round crater on the head, a long gash along an arm, a wide crater
    /// on the body - bigger and deeper the harder the hit, bleeding for a while and spattering the floor.
    /// </summary>
    public void Wound(WoundSkin target, Transform bone, Vector3 point, Vector3 hitDir, float amount, SkinnedMeshRenderer skin, int where)
    {
        if (!target || !bone) return;
        Vector3 normal = hitDir.sqrMagnitude > 1e-6f ? -hitDir.normalized : Vector3.up;
        if (SnapToSkin(skin ? skin : VisibleSkin, point, out Vector3 sp, out Vector3 sn))
        {
            point = sp;
            normal = sn;
        }
        float k = Mathf.Clamp01(amount / 70f);
        float radius, depth, elong;
        Vector3 runs;
        if (where == 0)
        {
            radius = Mathf.Lerp(0.035f, 0.065f, k);
            depth = Mathf.Lerp(0.015f, 0.035f, k);
            elong = 1.25f;
            runs = Vector3.Cross(normal, Random.onUnitSphere);
        }
        else if (where == 1)
        {
            radius = Mathf.Lerp(0.03f, 0.05f, k);
            depth = Mathf.Lerp(0.012f, 0.03f, k);
            elong = Mathf.Lerp(1.8f, 2.7f, k);
            runs = point - bone.position;
        }
        else
        {
            radius = Mathf.Lerp(0.05f, 0.095f, k);
            depth = Mathf.Lerp(0.02f, 0.05f, k);
            elong = 1.4f;
            runs = Vector3.Cross(normal, Random.onUnitSphere);
        }
        target.AddWound(bone, point, runs, radius, depth, elong);
        Bleed(bone, point + normal * 0.01f, normal + Vector3.down * 0.3f, Mathf.Lerp(2.5f, 7f, k), k > 0.55f);
        if (Physics.Raycast(point + normal * 0.05f, Vector3.down, out var hit, 3f, bloodHitLayers, QueryTriggerInteraction.Ignore))
            Splat(hit.point, hit.normal, 0.6f + k, false);
        PlayAt(GoreSound.Squelch, point, 0.45f + 0.45f * k, 1.15f, 0.03f);
    }

    /// <summary>A fist hit the gorilla. Only the monster's punches do damage; others just thump it.</summary>
    public void Punch(Collider hit, Vector3 point, Vector3 velocity, bool monster)
    {
        var rb = hit.attachedRigidbody;
        var part = rb ? rb.GetComponent<GorePart>() : null;
        if (!monster)
        {
            PlayAt(GoreSound.Thud, point, 0.35f, 1.3f);
            if (rb && !rb.isKinematic) rb.AddForceAtPosition(velocity * 0.4f, point, ForceMode.Impulse);
            return;
        }
        Wound(Skin, hit.transform, point, velocity, velocity.magnitude * 9f, null, WhereOn(hit));
        if (part && part.Attached)
        {
            part.Damage(velocity.magnitude * 9f, point, velocity.normalized);
            return;
        }
        HitEffect(point, velocity.normalized, velocity.magnitude * 6f);
        if (rb && !rb.isKinematic) rb.AddForceAtPosition(velocity * 0.6f, point, ForceMode.Impulse);
        if (!Dead && torso && torso.isKinematic) m_Flinch = FlinchTime;
    }

    /// <summary>Blood, a wet smack and maybe a bit of meat where something hit.</summary>
    public void HitEffect(Vector3 point, Vector3 dir, float amount)
    {
        float k = Mathf.Clamp01(amount / 60f);
        PlayAt(GoreSound.Thud, point, 0.45f + 0.5f * k, 1.1f);
        PlayAt(amount > 30f ? GoreSound.Squelch : GoreSound.Splat, point, 0.35f + 0.45f * k, 1f, 0.02f);
        if (amount > 30f) PlayAt(GoreSound.Crunch, point, 0.3f + 0.5f * k, 1.1f);   // hard hits crunch bone
        Bleed(null, point, (-dir + Random.insideUnitSphere * 0.3f).normalized, 0.5f + k, k > 0.5f);
        if (Physics.Raycast(point, dir, out var hit, 1.5f, bloodHitLayers, QueryTriggerInteraction.Ignore))
            Splat(hit.point, hit.normal, 0.6f + k, false);
        if (k > 0.6f && torso) Chunks(torso.gameObject.layer, point, -dir, 2);
    }

    /// <summary>An axe blade went through the joint: the part comes off clean.</summary>
    public void Chop(GorePart part, Vector3 point, Vector3 velocity)
    {
        PlayAt(GoreSound.Crack, point, 1f, 1.1f);
        PlayAt(GoreSound.Squelch, point, 0.9f, 1.05f, 0.03f);
        Bleed(null, point, (-velocity.normalized + Vector3.up * 0.3f).normalized, 1.2f, true);
        part.Rip(velocity.magnitude);
        var rb = part.GetComponent<Rigidbody>();
        if (rb) rb.AddForce(velocity * 0.25f, ForceMode.VelocityChange);
    }

    /// <summary>The spinal column dangles from a ripped-off head: vertebrae, a bloody cord, drips.</summary>
    void AttachSpine(GorePart part, Vector3 down)
    {
        if (!boneMaterial) return;
        var root = new GameObject("Spine").transform;
        root.SetParent(part.transform, false);
        Vector3 side = Vector3.Cross(down, Vector3.up);
        if (side.sqrMagnitude < 0.01f) side = Vector3.right;
        root.SetPositionAndRotation(part.transform.position, Quaternion.LookRotation(down, Vector3.Cross(side, down)));
        Vector3 p = Vector3.zero;
        Quaternion q = Quaternion.identity;
        var mesh = VertebraMesh();                                   // the same real vertebrae as the torn-in-half spine
        var cordPts = new Transform[11];
        for (int i = 0; i < 10; i++)
        {
            var v = new GameObject("Vertebra").transform;
            v.SetParent(root, false);
            v.localPosition = p;
            v.localRotation = q * Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(Random.Range(-6f, 6f), 0f, Random.Range(-6f, 6f));
            v.localScale = Vector3.one * (0.95f + i * 0.04f);
            v.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = v.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = boneMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            var cp = new GameObject("cord").transform;
            cp.SetParent(v, false);
            cp.localPosition = new Vector3(0f, 0f, -0.024f);
            cordPts[i] = cp;
            p += q * Vector3.forward * 0.036f * (1f + i * 0.04f);
            q *= Quaternion.Euler(6f, 0f, 0f);
        }
        var tip = new GameObject("cord end").transform;
        tip.SetParent(root, false);
        tip.localPosition = p + q * Vector3.forward * 0.05f;
        cordPts[10] = tip;
        GutTube.Create(cordPts, 0.0085f, strandMaterial, 0.08f, 0f);
        Bleed(root, tip.position, down, 4f, false);
        PlayAt(GoreSound.Tear, part.transform.position, 0.9f, 0.85f, 0.1f);
    }


    // ------------------------------------------------------------------ body
    // Small twitches as it collapses (gentle: big kicks made the body fly around).
    IEnumerator DeathSpasms()
    {
        for (float t = 0f; t < 3f;)
        {
            float strength = 1f - t / 3f;
            if (torso && !torso.isKinematic)
                torso.AddTorque(Random.insideUnitSphere * 0.9f * strength, ForceMode.VelocityChange);
            float wait = Random.Range(0.18f, 0.45f);
            t += wait;
            yield return new WaitForSeconds(wait);
        }
    }

    static Mesh QuadMesh()
    {
        if (s_Quad) return s_Quad;
        s_Quad = new Mesh { name = "SplatQuad" };
        s_Quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
        s_Quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        s_Quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        s_Quad.RecalculateNormals();
        return s_Quad;
    }
}

/// <summary>Turns blood particle hits into splats.</summary>
public class BloodSplatter : MonoBehaviour
{
    public GorillaNPC npc;
    ParticleSystem m_System;
    readonly List<ParticleCollisionEvent> m_Events = new List<ParticleCollisionEvent>();
    float m_Next;

    void Awake() => m_System = GetComponent<ParticleSystem>();

    void OnParticleCollision(GameObject other)
    {
        if (!npc || !m_System) return;
        int n = m_System.GetCollisionEvents(other, m_Events);
        for (int i = 0; i < n && Time.time >= m_Next; i++)
        {
            m_Next = Time.time + 0.04f;
            npc.Splat(m_Events[i].intersection, m_Events[i].normal);
        }
    }
}

/// <summary>Keeps a torn-off piece in another player's hand while they hold it, then lets it fly.</summary>
public class FollowHand : MonoBehaviour
{
    Transform m_Hand;
    System.Func<bool> m_Held;
    Rigidbody m_Body;
    Quaternion m_Rot;
    Vector3 m_Last, m_Velocity;
    float m_Age;

    public static void Attach(Rigidbody rb, Transform hand, System.Func<bool> held)
    {
        var f = rb.gameObject.AddComponent<FollowHand>();
        f.m_Hand = hand;
        f.m_Held = held;
        f.m_Body = rb;
        f.m_Rot = Quaternion.Inverse(hand.rotation) * rb.rotation;
        f.m_Last = hand.position;
        rb.isKinematic = true;
    }

    void LateUpdate()
    {
        m_Age += Time.deltaTime;
        bool held = false;
        try { held = m_Hand && m_Held != null && (m_Age < 0.6f || m_Held()); }   // grace while the hold flag arrives
        catch (System.Exception) { }
        if (!held || !m_Body)
        {
            if (m_Body)
            {
                m_Body.isKinematic = false;
                m_Body.linearVelocity = Vector3.ClampMagnitude(m_Velocity, 9f);
            }
            Destroy(this);
            return;
        }
        Vector3 p = m_Hand.position;
        if (Time.deltaTime > 1e-4f) m_Velocity = Vector3.Lerp(m_Velocity, (p - m_Last) / Time.deltaTime, 0.5f);
        m_Last = p;
        transform.SetPositionAndRotation(p, m_Hand.rotation * m_Rot);
    }
}
