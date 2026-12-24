namespace MkscMp.Online;

/// <summary>
/// The question START opens in a room: stay or leave. During a round every PC runs one for each seat from the buttons the
/// room carries, so all of them know whose buttons go to the question and not to a kart.
/// </summary>
internal sealed class LeaveBox
{
    /// <summary>Whether the question is up.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Whether the cursor is on LEAVE.</summary>
    public bool OnLeave { get; private set; }

    /// <summary>Whether the player chose to leave. It stays so until <see cref="Reset"/>.</summary>
    public bool Left { get; private set; }

    /// <summary>Whether the player's buttons belong to the question.</summary>
    public bool TakesKeys => IsOpen || Left;

    public void Reset() => (IsOpen, OnLeave, Left) = (false, false, false);

    /// <summary>Takes the buttons pressed this frame; gives the sound they make, if any.</summary>
    public MenuSound? Press(Keys pressed)
    {
        if (Left)
        {
            return null;
        }
        if (!IsOpen)
        {
            if ((pressed & Keys.Start) == 0)
            {
                return null;
            }
            (IsOpen, OnLeave) = (true, false);
            return MenuSound.Confirm;
        }
        if ((pressed & (Keys.B | Keys.Start)) != 0)
        {
            IsOpen = false;
            return MenuSound.Back;
        }
        if ((pressed & Keys.A) != 0)
        {
            (IsOpen, Left) = (false, OnLeave);
            return OnLeave ? MenuSound.Confirm : MenuSound.Back;
        }
        bool onLeave = (pressed & Keys.Right) != 0 || ((pressed & Keys.Left) == 0 && OnLeave);
        if (onLeave == OnLeave)
        {
            return null;
        }
        OnLeave = onLeave;
        return MenuSound.Move;
    }
}
