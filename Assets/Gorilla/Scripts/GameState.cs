using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The room's game mode, round and votes, owned by the room's master client (moves to the next one if they leave).
///  CASUAL       pick gorilla or monster yourself on the computer.
///  INFECTION    one monster; whoever it rips the head off becomes a monster too. Last gorilla standing wins.
///  HUNT         one monster has 3 minutes to rip every gorilla's head off at least once.
///  SHAPESHIFTER like hunt, but nobody knows who it is: it looks like a gorilla and clicks the right stick to turn
///               into the monster and back, as often and as long as it likes.
/// Only the mode decides who is the monster (except in Casual). The room votes for the next map and mode on the
/// computer: the first vote starts a short countdown, the most votes win (a tie is decided at random), and the
/// result starts right away, or after the round if one is being played. A different map takes everyone there.
/// </summary>
public class GameState : NetworkBehaviour
{
    public enum Mode : byte { Casual, Infection, Hunt, Shapeshifter }
    public enum Phase : byte { Free, Playing, Ended }

    public static readonly string[] ModeNames = { "CASUAL", "INFECTION", "HUNT", "SHAPESHIFTER" };
    public static readonly string[] Maps = { "GorillaTest", "GorillaForest", "GorillaBigForest" };
    public static readonly string[] MapNames = { "SCHOOL", "FOREST", "BIG FOREST" };
    public const float HuntSeconds = 180f, BreakSeconds = 8f, VoteSeconds = 20f, ReadySeconds = 10f;

    [Networked] public Mode CurrentMode { get; set; }
    [Networked] public Phase CurrentPhase { get; set; }
    [Networked] public TickTimer RoundTimer { get; set; }
    [Networked] public int MonsterMask { get; set; }       // bit per PlayerId: who is a monster (infection, hunt)
    [Networked] public int KilledMask { get; set; }        // hunt / shapeshifter: who has died at least once
    [Networked] public PlayerRef Hunter { get; set; }      // the monster in hunt, the shapeshifter in shapeshifter
    [Networked] public NetworkString<_32> Banner { get; set; }
    // votes: 2 bits per player for the map (0 none, 1-3), 3 bits per player for the mode (0 none, 1-4)
    [Networked] public int MapVotes { get; set; }
    [Networked] public long ModeVotes { get; set; }
    [Networked] public TickTimer VoteTimer { get; set; }
    // what the last vote picked, waiting for the round to finish (-1 = stay)
    [Networked] public NetworkBool HasNext { get; set; }
    [Networked] public sbyte NextMap { get; set; }
    [Networked] public byte NextMode { get; set; }

    public static GameState Instance { get; private set; }

    public override void Spawned()
    {
        Instance = this;
        // the whole room just moved here after a vote: wait for everyone to arrive, then start the mode it picked
        if (HasStateAuthority && GorillaNetwork.TakePendingMode(out var mode))
        {
            CurrentMode = mode;
            CurrentPhase = Phase.Ended;
            Banner = "GET READY";
            RoundTimer = TickTimer.CreateFromSeconds(Runner, ReadySeconds);
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (Instance == this) Instance = null;
    }

    static int Bit(PlayerRef p) => 1 << (p.PlayerId & 31);
    static int Slot(PlayerRef p) => p.PlayerId & 15;

    /// <summary>Is this player a monster right now because of the mode? (Casual: their own choice.)</summary>
    public bool ModeSaysMonster(PlayerRef p)
    {
        switch (CurrentMode)
        {
            case Mode.Infection:
            case Mode.Hunt: return CurrentPhase == Phase.Playing && (MonsterMask & Bit(p)) != 0;
            default: return false;
        }
    }

    public bool IsShapeshifter(PlayerRef p) => CurrentMode == Mode.Shapeshifter && CurrentPhase == Phase.Playing && Hunter == p;

    public float SecondsLeft => RoundTimer.IsRunning ? (RoundTimer.RemainingTime(Runner) ?? 0f) : 0f;

    // ------------------------------------------------------------------ votes
    public bool Voting => VoteTimer.IsRunning;
    public float VoteSecondsLeft => VoteTimer.IsRunning ? (VoteTimer.RemainingTime(Runner) ?? 0f) : 0f;

    /// <summary>This player's map vote (-1 = none).</summary>
    public int MapVoteOf(PlayerRef p) => ((MapVotes >> (Slot(p) * 2)) & 3) - 1;
    /// <summary>This player's mode vote (-1 = none).</summary>
    public int ModeVoteOf(PlayerRef p) => (int)((ModeVotes >> (Slot(p) * 3)) & 7) - 1;

    /// <summary>How many players in the room voted for this map / mode.</summary>
    public int Count(bool map, int choice)
    {
        int n = 0;
        foreach (var p in Runner.ActivePlayers)
            if ((map ? MapVoteOf(p) : ModeVoteOf(p)) == choice) n++;
        return n;
    }

    public static int MapIndex(string scene) => System.Array.IndexOf(Maps, scene);
    static int HereIndex => MapIndex(SceneManager.GetActiveScene().name);

    /// <summary>Vote for a map (map = true) or a mode. Every player has one vote of each; voting again changes it.</summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_Vote(NetworkBool map, byte choice, RpcInfo info = default)
    {
        var who = info.Source == PlayerRef.None ? Runner.LocalPlayer : info.Source;
        int s = Slot(who);
        if (map)
        {
            if (choice >= Maps.Length) return;
            MapVotes = (MapVotes & ~(3 << (s * 2))) | ((choice + 1) << (s * 2));
        }
        else
        {
            if (choice >= ModeNames.Length) return;
            ModeVotes = (ModeVotes & ~(7L << (s * 3))) | ((long)(choice + 1) << (s * 3));
        }
        if (!VoteTimer.IsRunning) VoteTimer = TickTimer.CreateFromSeconds(Runner, VoteSeconds);
    }

    int Winner(bool map)
    {
        int options = map ? Maps.Length : ModeNames.Length, best = 0;
        var top = new System.Collections.Generic.List<int>();
        for (int i = 0; i < options; i++)
        {
            int n = Count(map, i);
            if (n == 0 || n < best) continue;
            if (n > best) { best = n; top.Clear(); }
            top.Add(i);
        }
        return top.Count == 0 ? -1 : top[Random.Range(0, top.Count)];
    }

    void FinishVote()
    {
        VoteTimer = TickTimer.None;
        int map = Winner(true), mode = Winner(false);
        MapVotes = 0;
        ModeVotes = 0;
        if (map < 0 && mode < 0) return;
        NextMap = (sbyte)(map >= 0 && map != HereIndex ? map : -1);
        NextMode = (byte)(mode >= 0 ? mode : (int)CurrentMode);
        HasNext = true;
    }

    /// <summary>"BIG FOREST HUNT": what the last vote picked (empty if nothing is waiting).</summary>
    public string NextText => !HasNext ? "" : (NextMap >= 0 ? MapNames[NextMap] + " " : "") + ModeNames[NextMode];

    void ApplyNext()
    {
        HasNext = false;
        var mode = (Mode)NextMode;
        if (NextMap >= 0 && NextMap != HereIndex && GorillaNetwork.Instance)
        {
            bool open = GorillaNetwork.Instance.IsPublic;          // a public room stays public, under a shared name
            string code = GorillaNetwork.Instance.RoomCode ?? "P" + Random.Range(10000, 99999);
            Banner = "GOING TO " + MapNames[NextMap];
            RPC_GoToMap((byte)NextMap, (byte)mode, code, open);
        }
        else StartRound(mode);
    }

    /// <summary>The vote picked another map: everyone in the room goes there together and meets in the same room.</summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_GoToMap(byte map, byte mode, string code, NetworkBool open)
    {
        if (map < Maps.Length && GorillaNetwork.Instance) GorillaNetwork.Instance.MoveTo(Maps[map], code, open, (Mode)mode);
    }

    // ------------------------------------------------------------------ kills
    /// <summary>Told by a player's own body when its head comes off.</summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_Killed(PlayerRef victim, PlayerRef by)
    {
        if (CurrentPhase != Phase.Playing) return;
        if (CurrentMode == Mode.Infection && (MonsterMask & Bit(by)) != 0) MonsterMask |= Bit(victim);
        if ((CurrentMode == Mode.Hunt || CurrentMode == Mode.Shapeshifter) && by == Hunter) KilledMask |= Bit(victim);
    }

    // ------------------------------------------------------------------ the round (master client only)
    void StartRound(Mode mode)
    {
        CurrentMode = mode;
        MonsterMask = 0;
        KilledMask = 0;
        Hunter = PlayerRef.None;
        if (mode == Mode.Casual)
        {
            CurrentPhase = Phase.Free;
            RoundTimer = TickTimer.None;
            Banner = "CASUAL";
            return;
        }
        var players = new System.Collections.Generic.List<PlayerRef>(Runner.ActivePlayers);
        if (players.Count == 0) return;
        Hunter = players[Random.Range(0, players.Count)];
        if (mode != Mode.Shapeshifter) MonsterMask = Bit(Hunter);
        CurrentPhase = Phase.Playing;
        RoundTimer = mode == Mode.Infection ? TickTimer.CreateFromSeconds(Runner, 600f) : TickTimer.CreateFromSeconds(Runner, HuntSeconds);
        Banner = ModeNames[(int)mode] + " STARTED";
    }

    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority) return;
        if (VoteTimer.Expired(Runner)) FinishVote();
        if (CurrentPhase == Phase.Free)
        {
            if (HasNext) ApplyNext();
            return;
        }
        if (CurrentPhase == Phase.Ended)
        {
            if (!RoundTimer.Expired(Runner)) return;
            if (HasNext) ApplyNext();
            else StartRound(CurrentMode);
            return;
        }
        int everyone = 0, count = 0;
        foreach (var p in Runner.ActivePlayers)
        {
            everyone |= Bit(p);
            count++;
        }
        if (count < 2)                                           // wait for company (a vote still goes ahead)
        {
            if (HasNext) ApplyNext();
            return;
        }
        switch (CurrentMode)
        {
            case Mode.Infection:
                int left = everyone & ~MonsterMask;
                if (left == 0 || RoundTimer.Expired(Runner)) End(left == 0 ? "THE MONSTERS WON" : "THE GORILLAS SURVIVED");
                break;
            case Mode.Hunt:
            case Mode.Shapeshifter:
                int prey = everyone & ~Bit(Hunter);
                if ((prey & ~KilledMask) == 0) End(CurrentMode == Mode.Hunt ? "THE MONSTER GOT EVERYONE" : "THE SHAPESHIFTER GOT EVERYONE");
                else if (RoundTimer.Expired(Runner)) End("THE GORILLAS SURVIVED");
                break;
        }
    }

    void End(string text)
    {
        CurrentPhase = Phase.Ended;
        Banner = text;
        RoundTimer = TickTimer.CreateFromSeconds(Runner, BreakSeconds);
    }
}
