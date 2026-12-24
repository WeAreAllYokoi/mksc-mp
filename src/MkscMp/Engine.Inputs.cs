using System.Buffers.Binary;
using ADMG101.ModApi.Guest;
using ADMG101.ModApi.Symbols;

namespace MkscMp;

// A running race: every seat's buttons from the room, and what the room hears back.
internal sealed partial class Engine
{
    /// <summary>
    /// Drives every seat's kart from the room's inputs. The hook on the buttons runs in every scene, so it also keeps the
    /// online menus and screens going.
    /// </summary>
    private void InstallInputs(IGameFunctions functions)
    {
        functions.HookReturn("updateKeys", OnUpdateKeys);

        functions.Wrap("sub_803C4C0", (context, next) => Guard("sub_803C4C0", () =>
        {
            if (TryGetSeatControl(context, context.Registers.R0, out ushort control))
            {
                context.Registers.R2 = control;
            }
            next();
        }));

        functions.Wrap("sub_8040E8C", (context, next) => Guard("sub_8040E8C", () =>
        {
            if (TryGetSeatControl(context, context.Registers.R0, out ushort control))
            {
                context.Registers.R1 = control;
            }
            next();
        }));
    }

    private void OnUpdateKeys(GuestContext context)
    {
        Guard("updateKeys", () =>
        {
            uint scene = context.Read32(Game.SceneState);
            // In a round the question to leave goes through the room's inputs, until this PC's part in it is over. While the next
            // round's race loads, _ended is still about the last one.
            bool partOver = _ended && _room.RoundFrame < 0 && _round == _room.State.Round;
            _menus.Update(context, scene, InRound && !partOver);
            ShowScreens(context, scene);

            // The trophy's summary waits for A. The player would miss the season points, or the vote, and once the room's next
            // round has started everyone else is waiting for this PC, so A gets pressed for them.
            if (_round >= 0 && _lastScene != Game.RaceScene
                && (_flow.WaitsForScene(Environment.TickCount64) || PostRace.NextRoundStarted(_room.State.Phase, _room.State.Round, _round)))
            {
                bool press = _hurryFrames++ % 16 == 0;
                context.Write16(Game.KeyPressed, (ushort)(press ? Game.KeyA : 0));
            }

            if (_roomLost)
            {
                // Without the room the game would report a link error; the player goes back to the menu instead
                context.Write16(Game.KeyPressed, 0);
                context.Write8(Game.RaceState + Game.RaceExit, Game.ExitToMenu);
                context.Write32(Game.RaceSceneOver, 1);
                return;
            }

            long frame = _room.RoundFrame;
            if (!_begun || frame < 0)
            {
                return;
            }

            // Prevent this PC's own keys from acting; every seat plays from the room's inputs.
            for (uint i = 0; i < 4; i++)
            {
                context.Write16(Game.KeyHeld + i * 2, 0);
                context.Write16(Game.KeyPressed + i * 2, 0);
            }

            if (frame == _lastFrame)
            {
                return;
            }

            Span<byte> span = _inputs.AsSpan(0, _seats * SeatInputs.InputBytes);
            if (_room.TryGetInputs(span))
            {
                _lastFrame = frame;
                _seatInputs.Update(span, _seats, _controls);
                HandOverLeftSeats(context, frame);
                AnswerToLeave(context);

                if (frame > 0 && frame % 60 == 0)
                {
                    // Taken at the start of round frame N, so it covers the state after frame N-1, the same on every
                    // PC.
                    ReportStateHash(context);
                }
            }
        });
    }

    /// <summary>Leaves the race when this PC's player chose to. The buttons went through the room, so every PC knows.</summary>
    private void AnswerToLeave(GuestContext context)
    {
        int seat = _room.State.MySeat;
        if (seat < 0 || seat >= _seats)
        {
            return;
        }
        _menus.Play(context, _seatInputs.SoundOf(seat));
        if (_seatInputs.LeaveOf(seat).Left)
        {
            _flow.LeaveRoom();
        }
    }

    private bool TryGetSeatControl(GuestContext context, uint driver, out ushort control)
    {
        control = 0;
        if (!_begun || driver == 0)
        {
            return false;
        }
        if ((context.Read32(driver + Game.DriverFlags) & Game.DriverHuman) == 0)
        {
            return false;
        }
        byte slot = context.Read8(driver + Game.DriverSlot);
        if (slot >= SeatInputs.Seats)
        {
            return false;
        }
        int seat = _seatOfKart[slot];
        if (seat < 0)
        {
            return false;
        }
        control = _room.RoundFrame >= 0 ? _controls[seat] : (ushort)0;
        return true;
    }

    /// <summary>
    /// Gives the computer every cup kart whose seat stopped playing, on the frame the room says, on every PC alike.
    /// </summary>
    private void HandOverLeftSeats(GuestContext context, long frame)
    {
        for (int kart = 0; kart < _cupUsers.Length; kart++)
        {
            int seat = _seatOfKart[kart];
            if (seat < 0 || _takenOver[kart] || _room.IsPlaying(seat))
            {
                continue;
            }
            _takenOver[kart] = true;
            uint driver = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
            if (driver == 0)
            {
                continue;
            }
            uint flags = context.Read32(driver + Game.DriverFlags);
            context.Write32(driver + Game.DriverFlags, (flags & ~Game.DriverHuman) | Game.DriverComputer);
            _context.Mod.Log.Info($"mksc-mp: seat {seat} left at round frame {frame}; the computer drives kart {kart}");
        }
    }

    private void ReportStateHash(GuestContext context)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(word, context.Read32(Game.ItemRandom));
        ulong hash = StateHash.Fnv1a(word);

        // Only shared state goes into the hash: a driver's screen position, sprite scale and other view fields differ
        // between PCs that are in sync. So does Game.Random, which Snow Land's snow draws from as each PC's camera moves.
        for (uint i = 0; i < SeatInputs.Seats; i++)
        {
            uint driver = context.Read32(Game.RaceState + Game.Drivers + i * 4);
            if (driver == 0)
            {
                continue;
            }
            word[0] = (byte)i;
            hash = StateHash.Fnv1a(word[..1], hash);
            for (uint offset = 0; offset < Game.DriverPositionBytes; offset += 4)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(word, context.Read32(driver + offset));
                hash = StateHash.Fnv1a(word, hash);
            }
        }

        _room.ReportHash(hash);
    }

    /// <summary>
    /// Returns the cup kart index driven by the given seat this race, or -1 if the seat has no kart.
    /// </summary>
    internal static int FindKartOfSeat(ReadOnlySpan<int> seatOfKart, int kartCount, int seat)
    {
        if (seat < 0)
        {
            return -1;
        }
        int count = Math.Min(kartCount, seatOfKart.Length);
        for (int kart = 0; kart < count; kart++)
        {
            if (seatOfKart[kart] == seat)
            {
                return kart;
            }
        }
        return -1;
    }
}
