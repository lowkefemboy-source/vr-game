using Fusion;
using UnityEngine;

/// <summary>
/// The room's game mode and round, owned by the room's master client (moves to the next one if they leave).
///  CASUAL       pick gorilla or monster yourself on the computer.
///  INFECTION    one monster; whoever it rips the head off becomes a monster too. Last gorilla standing wins.
///  HUNT         one monster has 3 minutes to rip every gorilla's head off at least once.
///  SHAPESHIFTER like hunt, but nobody knows who it is: it looks like a gorilla and can only turn into the
///               monster for 15 seconds at a time (click the right stick), then has to wait.
/// </summary>
public class GameState : NetworkBehaviour
{
    public enum Mode : byte { Casual, Infection, Hunt, Shapeshifter }
    public enum Phase : byte { Free, Playing, Ended }

    public static readonly string[] ModeNames = { "CASUAL", "INFECTION", "HUNT", "SHAPESHIFTER" };
    public const float HuntSeconds = 180f, ShiftSeconds = 15f, ShiftCooldown = 25f, BreakSeconds = 8f;

    [Networked] public Mode CurrentMode { get; set; }
    [Networked] public Phase CurrentPhase { get; set; }
    [Networked] public TickTimer RoundTimer { get; set; }
    [Networked] public int MonsterMask { get; set; }       // bit per PlayerId: who is a monster (infection, hunt)
    [Networked] public int KilledMask { get; set; }        // hunt / shapeshifter: who has died at least once
    [Networked] public PlayerRef Hunter { get; set; }      // the monster in hunt, the shapeshifter in shapeshifter
    [Networked] public NetworkString<_32> Banner { get; set; }

    public static GameState Instance { get; private set; }

    public override void Spawned() => Instance = this;

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (Instance == this) Instance = null;
    }

    static int Bit(PlayerRef p) => 1 << (p.PlayerId & 31);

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

    // ------------------------------------------------------------------ requests from players
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_SetMode(byte mode) => StartRound((Mode)mode);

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
        if (CurrentPhase == Phase.Ended)
        {
            if (RoundTimer.Expired(Runner)) StartRound(CurrentMode);
            return;
        }
        if (CurrentPhase != Phase.Playing) return;
        int everyone = 0, count = 0;
        foreach (var p in Runner.ActivePlayers)
        {
            everyone |= Bit(p);
            count++;
        }
        if (count < 2) return;                                   // wait for company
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
