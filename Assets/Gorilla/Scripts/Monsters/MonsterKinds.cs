/// <summary>
/// The monsters you can be. 0 is the horned beast everyone has; the other four are bought in the mine's monster
/// lab (after level 5), each with its own body and one weapon. Any of them can be tried for a minute for free.
/// </summary>
public static class MonsterKinds
{
    public const int Count = 5;
    public const float TrySeconds = 60f;
    public static readonly string[] Names = { "THE BEAST", "RIPSAW", "QUAKE", "BORER", "STALKER" };
    public static readonly string[] Weapons = { "CLAWS AND FISTS", "CHAINSAW ARM", "HAMMER FISTS", "DRILL ARM", "GIANT CLAWS" };
    public static readonly string[] Powers =
    {
        "RIPS, CRUSHES AND PUNCHES",
        "HOLD TRIGGER: SAWS THROUGH ANYTHING",
        "PUNCHES SMASH HEADS AND ROCK",
        "HOLD TRIGGER: DRILLS BODIES AND ORE",
        "FAST SWIPES SLICE PARTS OFF",
    };
    public static readonly int[] Price = { 0, 9000, 6000, 7500, 4500 };
    /// <summary>The model file for each (in Assets/Gorilla/Model and Model/Monsters).</summary>
    public static readonly string[] Models = { "Monster_PlayerModel", "Monster_Saw", "Monster_Hammer", "Monster_Drill", "Monster_Claws" };
}
