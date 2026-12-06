using UnityEngine;

/// <summary>
/// Gorilla or monster. The monster is bigger, wears the monster model, and is the only one who can rip,
/// crush, punch apart or chop the gorillas. Picked on the computer for now (multiplayer will assign it).
/// </summary>
public class PlayerRole : MonoBehaviour
{
    public bool isMonster;
    public float monsterScale = 1.35f;
    /// <summary>The room's game mode decides who is the monster (the computer can't change it).</summary>
    [System.NonSerialized] public bool lockedByMode;
    [Header("Gorilla")]
    public Behaviour[] gorillaDrivers;
    public GameObject[] gorillaModels;
    [Header("Monster")]
    public Behaviour[] monsterDrivers;
    public GameObject[] monsterModels;

    public static PlayerRole Local { get; private set; }

    void Awake() => Local = this;

    void Start() => SetMonster(PlayerPrefs.GetInt("monster", 0) == 1);

    public void SetMonster(bool monster, bool save = true)
    {
        isMonster = monster;
        if (save)
        {
            PlayerPrefs.SetInt("monster", monster ? 1 : 0);
            PlayerPrefs.Save();
        }
        foreach (var b in gorillaDrivers) if (b) b.enabled = !monster;
        foreach (var b in monsterDrivers) if (b) b.enabled = monster;
        Show(gorillaModels, !monster);
        Show(monsterModels, monster);
        transform.localScale = Vector3.one * (monster ? monsterScale : 1f);
    }

    static void Show(GameObject[] models, bool on)
    {
        foreach (var m in models)
            if (m)
                foreach (var r in m.GetComponentsInChildren<Renderer>(true)) r.enabled = on;
    }
}
