using ADMG101.ModApi.Guest;
using ADMG101.ModApi.Netplay;
using ADMG101.ModApi.Symbols;

namespace MkscMp;

// The start of a room's race: its mode, course and racers, and who drives which kart.
internal sealed partial class Engine
{
    /// <summary>Makes every race that starts in a room the room's.</summary>
    private void InstallRaceSetup(IGameFunctions functions)
    {
        // Every way into a race goes through this scene, so the room's race replaces whatever a menu or the game's own
        // next-race setup left in the race state
        functions.Wrap("race_main", (context, next) => Guard("race_main", () =>
        {
            if (InRound && _round != _room.State.Round)
            {
                PrepareRace(functions, context);
            }
            next();
        }));

        // The race keeps 16 script objects for effects and for the one each player's kart owns all race. With 8 karts they
        // run out, and the game then reuses the oldest, a kart's own, while the kart still points at it: the next thing done
        // to that kart happens to whichever kart has the object now. Effects differ between PCs, so that is a different
        // kart on each. The trophy scene asks for its own, smaller number, which is enough there.
        functions.Wrap("sub_804F750", (context, next) => Guard("sub_804F750", () =>
        {
            if (context.Registers.R0 == Game.RaceState + Game.ScriptObjects
                && context.Registers.R2 == Game.GameScriptObjectCount
                && _room.State.Phase != NetplayPhase.None)
            {
                context.Registers.R2 = Game.ScriptObjectCount;
            }
            next();
        }));

        // VS spreads two to four karts over the start line and gives any others no place at all, so a room's race starts
        // from the course's own grid of eight, as Grand Prix does
        functions.Wrap("loadtrack_8031F9C", (context, next) => Guard("loadtrack_8031F9C", () =>
        {
            uint track = context.Registers.R0;
            next();
            if (_roomEndsRace && _spec is { Mode: Game.VsRace })
            {
                functions.CallUnvalidated(context, "sub_8031ED8", track);
            }
        }));

        // VS and Battle put a player label over every other kart, but the game has only three: from the fourth on it draws
        // a null sprite, which fills the sprite list with noise and hides the karts
        functions.Wrap("oam_renderCellData", (context, next) => Guard("oam_renderCellData", () =>
        {
            if (context.Registers.R0 != 0)
            {
                next();
            }
        }));

        functions.Wrap("sub_8048D44", (context, next) => Guard("sub_8048D44", () => LoadRace(context, next)));

        // Grand Prix fills its grid up to a number of karts that it sets to 8 just before it calls this
        functions.Wrap("sub_8002C24", (context, next) => Guard("sub_8002C24", () =>
        {
            if (_withoutComputers)
            {
                context.Write8(Game.RaceState + Game.KartCount, (byte)_cupUsers.Length);
            }
            next();
        }));

        // Grand Prix also hands out the starting places from the last of eight up, and a kart only gains a place by passing the
        // one in it. Two karts alone would be seventh and eighth all race, and the eighth would get no race display.
        functions.Wrap("sub_804AEE8", (context, next) => Guard("sub_804AEE8", () =>
        {
            if (_withoutComputers && _spec is { Mode: Game.GrandPrixRace })
            {
                uint place = context.Registers.R1 - (uint)(SeatInputs.Seats - _cupUsers.Length);
                context.Registers.R1 = place;
                context.Write16(context.Registers.R2 + Game.DriverRank, (ushort)(place * 2));
            }
            next();
        }));
    }

    /// <summary>Loads a race. A room's gets the round's seed, the same on every PC, and begins the round.</summary>
    private void LoadRace(GuestContext context, Action next)
    {
        if (_raceReady && InRound && _round == _room.State.Round)
        {
            _raceReady = false;
            uint seed = _room.State.Seed;
            context.Write32(Game.Random, seed);
            _withoutComputers = _spec is { Computers: false };
            next();
            _withoutComputers = false;
            // The race setup has just put the items' own random number back to 0
            context.Write32(Game.ItemRandom, seed);

            HandOverAbsentCupKarts(context);

            int myKart = FindKartOfSeat(_seatOfKart, _cupUsers.Length, _room.State.MySeat);
            if (myKart >= 0)
            {
                uint localDriver = context.Read32(Game.RaceState + Game.Drivers + (uint)myKart * 4);
                if (localDriver != 0)
                {
                    context.Write32(Game.RaceState + Game.LocalDriver, localDriver);
                }
            }

            _room.BeginRound();
            _begun = true;
            _context.Mod.Log.Info($"mksc-mp: race set up, round {_round}, seed {seed:X8}");
            return;
        }
        next();
    }

    /// <summary>Puts the room's race into the race state, or takes over the one the game set up for a cup's next race.</summary>
    private void PrepareRace(IGameFunctions functions, GuestContext context)
    {
        ResetRound();
        NetplayState room = _room.State;
        _round = room.Round;
        _spec = RaceSpec.From(room);
        _seats = Math.Clamp(room.Roster.Count, 1, SeatInputs.Seats);
        _roomEndsRace = _spec.Mode != Game.GrandPrixRace;
        if (_spec.ContinuesCup && _cupUsers.Length > 0)
        {
            // The game added every racer again itself, with the cup's points
            MapKartsToRoster(_cupUsers, room.Roster, _seatOfKart);
        }
        else
        {
            SetUpRace(functions, context, room, _spec);
        }
        _raceReady = true;
        _context.Mod.Log.Info(
            $"mksc-mp: round {_round} is race {room.SetRound} of {room.SetLength}: mode {_spec.Mode:X} class "
            + $"{context.Read8(Game.RaceState + Game.EngineClass)} course id "
            + $"{context.Read8(Game.RaceState + Game.Course)}, {_seats} players");
    }

    /// <summary>Does what the single-player menu does when it starts a race (spm_main's last steps), from the room.</summary>
    private void SetUpRace(IGameFunctions functions, GuestContext context, NetplayState room, RaceSpec spec)
    {
        functions.CallUnvalidated(context, "sub_8048C74", Game.RaceState);
        // That leaves the last race's karts in the list. With fewer karts now, the rest would still be there, finished, on the
        // PCs that raced it and on no other.
        for (uint kart = 0; kart < SeatInputs.Seats; kart++)
        {
            context.Write32(Game.RaceState + Game.Drivers + kart * 4, 0);
        }
        if (spec.Mode == Game.VsRace)
        {
            // The race reads each PC's own VS options, so every PC gets the game's defaults
            functions.CallUnvalidated(context, "sub_8001B4C");
        }
        string courseTable = spec.Mode == Game.BattleRace ? "sub_8033BDC"
            : spec.ExtraCourses ? "sub_8033BBC" : "sub_8033BAC";
        uint course = functions.CallUnvalidated(context, courseTable, (uint)spec.CourseIndex).Raw;
        context.Write16(Game.RaceState + Game.ModeFlags, spec.Mode);
        context.Write8(Game.RaceState + Game.EngineClass, spec.EngineClass);
        context.Write8(Game.RaceState + Game.Course, (byte)course);
        context.Write32(Game.CourseIndex, (uint)spec.CourseIndex);

        var racers = new uint[_seats];
        for (int seat = 0; seat < _seats; seat++)
        {
            racers[seat] = CharacterOf(seat);
            functions.CallUnvalidated(context, "sub_804AE58", Game.RaceState, racers[seat], 1);
            _seatOfKart[seat] = seat;
        }
        if (spec.Mode == Game.VsRace)
        {
            // Grand Prix adds its own computer racers; VS has none
            int computers = spec.Computers ? SeatInputs.Seats - _seats : 0;
            foreach (uint racer in RaceSpec.ComputerRacers(racers, computers, room.Seed))
            {
                functions.CallUnvalidated(context, "sub_804AE58", Game.RaceState, racer, 0);
            }
        }
        context.Write8(Game.RaceState + Game.HumanCount, (byte)_seats);
        _cupUsers = [.. room.Roster.OrderBy(s => s.Seat).Take(_seats).Select(s => s.UserId)];
        _context.Mod.Log.Info($"mksc-mp: racers {string.Join(",", racers)}");
    }

    /// <summary>
    /// Hands every cup kart whose player is absent from this race's roster to the computer.
    /// </summary>
    private void HandOverAbsentCupKarts(GuestContext context)
    {
        for (int kart = 0; kart < _cupUsers.Length; kart++)
        {
            if (_seatOfKart[kart] >= 0)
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
            _context.Mod.Log.Info($"mksc-mp: kart {kart}'s player left the cup; the computer drives it");
        }
    }

    /// <summary>
    /// Maps each cup kart to its player's seat in the race's roster, or -1 if that player is absent.
    /// </summary>
    internal static void MapKartsToRoster(
        ReadOnlySpan<string> cupUsers,
        IReadOnlyList<NetplaySeat> roster,
        Span<int> seatOfKart)
    {
        seatOfKart.Fill(-1);
        int count = Math.Min(cupUsers.Length, seatOfKart.Length);
        // A roster user not in _cupUsers (joined between races) has no kart: their inputs are carried but drive
        // nothing.
        for (int kart = 0; kart < count; kart++)
        {
            string userId = cupUsers[kart];
            foreach (NetplaySeat entry in roster)
            {
                if (entry.UserId == userId && (uint)entry.Seat < SeatInputs.Seats)
                {
                    seatOfKart[kart] = entry.Seat;
                    break;
                }
            }
        }
    }

    // Each seat races its player's choice from when the round started; a seat with none gets a fixed racer
    private uint CharacterOf(int seat)
    {
        IReadOnlyList<NetplaySeat> roster = _room.State.Roster;
        foreach (NetplaySeat entry in roster)
        {
            if (entry.Seat == seat && entry.Choice is >= 0 and < 8)
            {
                return (uint)entry.Choice.Value;
            }
        }
        return (uint)(seat % 8);
    }
}
