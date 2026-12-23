namespace MkscMp;

/// <summary>
/// Turns the single-player menu's steps into the racer the player confirmed.
/// </summary>
internal sealed class MenuPick
{
    private static readonly uint[] RacerOfMenuIndex = [0, 1, 3, 6, 7, 4, 5, 2];

    private uint _lastStep = uint.MaxValue;

    /// <summary>
    /// Call once a frame on the menu; gives the game's racer number on the frame the menu moves from the racer screen
    /// to the cup screen, else null.
    /// </summary>
    public int? Update(uint step, uint menuIndex)
    {
        int? confirmed = _lastStep == Game.MenuStepRacer && step == Game.MenuStepCup && menuIndex < 8
            ? (int)RacerOfMenuIndex[menuIndex]
            : null;
        _lastStep = step;
        return confirmed;
    }

    /// <summary>Forgets the last step (the menu was left).</summary>
    public void Reset() => _lastStep = uint.MaxValue;
}
