using Fusion;

/// <summary>
/// The mine online. Owned by the room's master client (it moves on if they leave), it is the one place that
/// decides: hits are sent to it, it breaks each vein once and numbers the pieces, and it hands each piece to the
/// first player who asks for it, so the same ore can never land in two backpacks. It also keeps the room's record of
/// which veins are mined out, for players who join later.
/// </summary>
public class CaveNet : NetworkBehaviour
{
    [Networked, Capacity(8)] NetworkArray<int> Gone => default;   // one bit per vein (256 veins)

    public static CaveNet Instance { get; private set; }

    public override void Spawned() => Instance = this;

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (Instance == this) Instance = null;
    }

    public bool IsGone(int id) => id >= 0 && id < 256 && (Gone[id >> 5] & (1 << (id & 31))) != 0;

    public void SetGone(int id, bool gone)
    {
        if (!HasStateAuthority || id < 0 || id >= 256) return;
        int w = Gone[id >> 5];
        Gone.Set(id >> 5, gone ? w | (1 << (id & 31)) : w & ~(1 << (id & 31)));
    }

    PlayerRef Who(RpcInfo info) => info.Source == PlayerRef.None ? Runner.LocalPlayer : info.Source;

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_Hit(short node, float damage, RpcInfo info = default)
    {
        if (CaveWorld.Instance) CaveWorld.Instance.ApplyHit(node, UnityEngine.Mathf.Min(damage, 60f));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_Broken(short node, int first, byte count, int seed)
    {
        if (CaveWorld.Instance) CaveWorld.Instance.OnBroken(node, first, count, seed);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_Claim(int piece, RpcInfo info = default)
    {
        if (CaveWorld.Instance) CaveWorld.Instance.Claim(piece, Who(info));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_Taken(int piece, PlayerRef who)
    {
        if (CaveWorld.Instance) CaveWorld.Instance.OnTaken(piece, who == Runner.LocalPlayer);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_Respawn(short node)
    {
        if (CaveWorld.Instance) CaveWorld.Instance.OnRespawn(node);
    }

    public override void Render()
    {
        if (CaveWorld.Instance) CaveWorld.Instance.SyncGone(this);
    }
}
