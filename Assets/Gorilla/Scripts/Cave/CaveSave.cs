using System;
using System.IO;
using UnityEngine;

public enum Ore : byte { Coal, Iron, Gold, Crystal, Ruby, Diamond, Fossil, Bones }

/// <summary>
/// Everything the mine remembers between games: money, level, backpack, stash, pickaxes, backpack size, head lamp
/// and monsters. Kept in one file on the headset that is only ever written whole: a new copy is written next to it
/// and swapped in, so quitting at the wrong moment can't leave a half-written save or copy items. Every change goes
/// through the methods here, and each one checks, changes and saves in one step (no duping by selling, stashing or
/// buying twice at the same time).
/// </summary>
public static class CaveSave
{
    // ------------------------------------------------------------------ the ores
    public static readonly string[] Names = { "COAL", "IRON", "GOLD", "CRYSTAL", "RUBY", "DIAMOND", "FOSSIL", "BONES" };
    public static readonly int[] Price = { 4, 9, 26, 40, 95, 260, 160, 18 };
    /// <summary>How much hitting a vein takes before it breaks.</summary>
    public static readonly float[] Hardness = { 9f, 15f, 24f, 20f, 32f, 46f, 34f, 11f };
    /// <summary>The weakest tool that can mine it: 0 fists, 1 stone, 2 iron, 3 gold, 4 diamond pickaxe.</summary>
    public static readonly int[] ToolNeeded = { 0, 0, 1, 1, 2, 3, 2, 0 };
    public static readonly Color[] Colors =
    {
        new Color(0.15f, 0.15f, 0.16f), new Color(0.72f, 0.42f, 0.25f), new Color(1f, 0.8f, 0.3f), new Color(0.4f, 0.9f, 1f),
        new Color(0.95f, 0.15f, 0.25f), new Color(0.9f, 0.97f, 1f), new Color(0.85f, 0.75f, 0.55f), new Color(0.92f, 0.9f, 0.82f),
    };

    // ------------------------------------------------------------------ the shop
    public static readonly string[] ToolNames = { "FISTS", "STONE PICKAXE", "IRON PICKAXE", "GOLD PICKAXE", "DIAMOND PICKAXE" };
    public static readonly float[] ToolPower = { 1f, 2.2f, 3.6f, 5.6f, 9f };
    public static readonly int[] ToolCost = { 0, 60, 420, 1600, 5200 };
    public static readonly int[] ToolLevel = { 1, 1, 2, 3, 4 };
    public static readonly int[] PackSize = { 12, 25, 50, 100, 200 };
    public static readonly int[] PackCost = { 0, 150, 700, 2600, 8500 };
    public static readonly int[] PackLevel = { 1, 1, 2, 3, 4 };
    public const int LampCost = 120;
    public const int MaxLevel = 5;
    public static readonly int[] LevelCost = { 0, 0, 450, 1900, 6200, 16000 };      // index = the level you buy
    public static readonly string[] LevelOpens = { "", "", "THE CRYSTAL CAVES", "THE LAVA DEPTHS", "THE DEEP", "THE MONSTERS" };

    // ------------------------------------------------------------------ the save
    [Serializable]
    class Data
    {
        public int version = 1;
        public long money;
        public long earned;
        public int level = 1;
        public int tool;
        public int pack;
        public bool lamp;
        public int[] bag = new int[8];
        public int[] stash = new int[8];
        public int monsters;        // bit k = you own monster k (MonsterKinds)
        public int monster;         // the one you wear
    }

    static Data s_Data;
    static string PathFile => Path.Combine(Application.persistentDataPath, "mine_save.json");

    /// <summary>Something changed (screens and the wrist display redraw).</summary>
    public static event Action Changed;

    static Data D
    {
        get
        {
            if (s_Data == null) Load();
            return s_Data;
        }
    }

    public static long Money => D.money;
    public static int Level => D.level;
    public static int Tool => D.tool;
    public static int PackTier => D.pack;
    public static int Capacity => PackSize[Mathf.Clamp(D.pack, 0, PackSize.Length - 1)];
    public static bool Lamp => D.lamp;
    public static int Bag(Ore o) => D.bag[(int)o];
    public static int Stash(Ore o) => D.stash[(int)o];
    public static int BagCount { get { int n = 0; foreach (var c in D.bag) n += c; return n; } }
    public static int StashCount { get { int n = 0; foreach (var c in D.stash) n += c; return n; } }
    public static int BagValue { get { int v = 0; for (int i = 0; i < 8; i++) v += D.bag[i] * Price[i]; return v; } }
    /// <summary>The monster you wear (0 = the beast everyone has).</summary>
    public static int MonsterKind => OwnsMonster(D.monster) ? D.monster : 0;
    public static bool OwnsMonster(int k) => k == 0 || (k > 0 && k < MonsterKinds.Count && (D.monsters & (1 << k)) != 0);

    static void Load()
    {
        s_Data = null;
        foreach (var file in new[] { PathFile, PathFile + ".tmp" })      // the new copy, if the swap never happened
        {
            try
            {
                if (File.Exists(file)) s_Data = JsonUtility.FromJson<Data>(File.ReadAllText(file));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CaveSave] could not read " + file + ": " + e.Message);
            }
            if (s_Data != null) break;
        }
        s_Data ??= new Data();
        if (s_Data.bag == null || s_Data.bag.Length != 8) s_Data.bag = new int[8];
        if (s_Data.stash == null || s_Data.stash.Length != 8) s_Data.stash = new int[8];
        s_Data.level = Mathf.Clamp(s_Data.level, 1, MaxLevel);
        s_Data.money = Math.Max(0, s_Data.money);
        for (int i = 0; i < 8; i++)
        {
            s_Data.bag[i] = Mathf.Max(0, s_Data.bag[i]);
            s_Data.stash[i] = Mathf.Max(0, s_Data.stash[i]);
        }
    }

    static void Save()
    {
        try
        {
            string tmp = PathFile + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(s_Data));
            try
            {
                if (File.Exists(PathFile)) File.Replace(tmp, PathFile, null);
                else File.Move(tmp, PathFile);
            }
            catch (PlatformNotSupportedException)
            {
                File.Copy(tmp, PathFile, true);
                File.Delete(tmp);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CaveSave] could not save: " + e.Message);
        }
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ changes (each one is complete and saved)
    /// <summary>Would this ore fit in the backpack (or push out something cheaper)?</summary>
    public static bool CanTake(Ore o) => BagCount < Capacity || Cheapest(Price[(int)o]) >= 0;

    static int Cheapest(int below)
    {
        int best = -1;
        for (int i = 0; i < 8; i++)
            if (D.bag[i] > 0 && Price[i] < below && (best < 0 || Price[i] < Price[best])) best = i;
        return best;
    }

    /// <summary>Put a piece of ore in the backpack. When it's full, the cheapest piece goes to make room for a more
    /// valuable one (and is returned in <paramref name="dropped"/>). False if it doesn't fit.</summary>
    public static bool AddToBag(Ore o, out int dropped)
    {
        dropped = -1;
        if (BagCount >= Capacity)
        {
            dropped = Cheapest(Price[(int)o]);
            if (dropped < 0) return false;
            D.bag[dropped]--;
        }
        D.bag[(int)o]++;
        Save();
        return true;
    }

    /// <summary>The crusher: everything in the backpack becomes money. Returns what each ore paid and the total.</summary>
    public static int SellBag(int[] soldCount)
    {
        int total = 0;
        for (int i = 0; i < 8; i++)
        {
            if (soldCount != null) soldCount[i] = D.bag[i];
            total += D.bag[i] * Price[i];
            D.bag[i] = 0;
        }
        D.money += total;
        D.earned += total;
        Save();
        return total;
    }

    /// <summary>Move ore from the backpack into the stash (one kind, or everything when <paramref name="only"/> is -1).</summary>
    public static int BagToStash(int only = -1)
    {
        int moved = 0;
        for (int i = 0; i < 8; i++)
        {
            if (only >= 0 && i != only) continue;
            moved += D.bag[i];
            D.stash[i] += D.bag[i];
            D.bag[i] = 0;
        }
        if (moved > 0) Save();
        return moved;
    }

    /// <summary>Take ore from the stash into the backpack, most valuable first, as much as fits.</summary>
    public static int StashToBag(int only = -1)
    {
        int moved = 0, room = Capacity - BagCount;
        for (int pass = 0; pass < 8 && room > 0; pass++)
        {
            int best = -1;
            for (int i = 0; i < 8; i++)
                if ((only < 0 || i == only) && D.stash[i] > 0 && (best < 0 || Price[i] > Price[best])) best = i;
            if (best < 0) break;
            int n = Mathf.Min(room, D.stash[best]);
            D.stash[best] -= n;
            D.bag[best] += n;
            room -= n;
            moved += n;
            if (only >= 0) break;
        }
        if (moved > 0) Save();
        return moved;
    }

    /// <summary>A crawler got you: the whole backpack is gone.</summary>
    public static int LoseBag()
    {
        int n = BagCount;
        for (int i = 0; i < 8; i++) D.bag[i] = 0;
        if (n > 0) Save();
        return n;
    }

    public enum Item { Tool, Pack, Lamp, Level }

    /// <summary>What buying this would cost (and need), or why it can't be bought ("" if it can).</summary>
    public static string WhyNot(Item item, out int cost, out int level)
    {
        cost = 0;
        level = 1;
        switch (item)
        {
            case Item.Tool:
                if (D.tool >= ToolCost.Length - 1) return "YOU HAVE THE BEST PICKAXE";
                cost = ToolCost[D.tool + 1];
                level = ToolLevel[D.tool + 1];
                break;
            case Item.Pack:
                if (D.pack >= PackSize.Length - 1) return "YOU HAVE THE BIGGEST BACKPACK";
                cost = PackCost[D.pack + 1];
                level = PackLevel[D.pack + 1];
                break;
            case Item.Lamp:
                if (D.lamp) return "YOU HAVE A HEAD LAMP";
                cost = LampCost;
                break;
            case Item.Level:
                if (D.level >= MaxLevel) return "YOU ARE AT THE TOP LEVEL";
                cost = LevelCost[D.level + 1];
                level = D.level;
                break;
        }
        if (D.level < level) return "NEEDS LEVEL " + level;
        if (D.money < cost) return "NEEDS $" + cost;
        return "";
    }

    /// <summary>Buy the next pickaxe, backpack, the lamp or the next level. Checks and pays in one step.</summary>
    public static bool Buy(Item item)
    {
        if (WhyNot(item, out int cost, out _) != "") return false;
        D.money -= cost;
        switch (item)
        {
            case Item.Tool: D.tool++; break;
            case Item.Pack: D.pack++; break;
            case Item.Lamp: D.lamp = true; break;
            case Item.Level: D.level++; break;
        }
        Save();
        return true;
    }

    /// <summary>Why this monster can't be bought ("" if it can).</summary>
    public static string WhyNotMonster(int k)
    {
        if (k <= 0 || k >= MonsterKinds.Count) return "NOT FOR SALE";
        if (OwnsMonster(k)) return "YOU OWN IT";
        if (D.level < MaxLevel) return "NEEDS LEVEL " + MaxLevel;
        if (D.money < MonsterKinds.Price[k]) return "NEEDS $" + MonsterKinds.Price[k];
        return "";
    }

    /// <summary>Buy a monster (checks and pays in one step) and wear it.</summary>
    public static bool BuyMonster(int k)
    {
        if (WhyNotMonster(k) != "") return false;
        D.money -= MonsterKinds.Price[k];
        D.monsters |= 1 << k;
        D.monster = k;
        Save();
        return true;
    }

    /// <summary>Wear a monster you own.</summary>
    public static bool SelectMonster(int k)
    {
        if (!OwnsMonster(k)) return false;
        if (D.monster != k)
        {
            D.monster = k;
            Save();
        }
        return true;
    }

    /// <summary>For tests: start again from nothing.</summary>
    public static void ResetForTest()
    {
        s_Data = new Data();
        Save();
    }

    /// <summary>For tests: money to spend.</summary>
    public static void GiveForTest(long money)
    {
        D.money += money;
        Save();
    }
}
