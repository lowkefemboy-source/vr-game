/// <summary>
/// Something the monster can hold on to and tear out by pulling its hand away: another player's head or arm,
/// the gore gorilla's eyes or guts. The hand stays clamped on it while pulling.
/// </summary>
public interface IPullable
{
    void AddHolder(HandGrabber g);
    void RemoveHolder(HandGrabber g);
    /// <summary>The monster's hand is this far away (metres, at normal size). True when it came out.</summary>
    bool Pull(HandGrabber by, float pull);
}
