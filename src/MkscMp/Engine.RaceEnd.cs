using ADMG101.ModApi.Guest;
using ADMG101.ModApi.Netplay;
using ADMG101.ModApi.Symbols;

namespace MkscMp;

// The end of a room's race: when it is over, the boards after it and the way to the next one.
internal sealed partial class Engine
{
    /// <summary>Ends races and shows their results at the room's pace.</summary>
    private void InstallRaceEnd(IGameFunctions functions)
    {
        functions.Wrap("sub_804A878", (context, next) => Guard("sub_804A878", () => FinishRace(context, next)));
        functions.Wrap("sub_801E7C8", (context, next) => Guard("sub_801E7C8", () => ShowCupResults(context, next)));

        functions.Wrap("sub_80278E0", (context, next) => Guard("sub_80278E0", () => RankForTrophies(context, next)));

        // The game's VS and Battle after-race screens hold four players and end in its own menu, so a room's race shows
        // neither: the camera keeps following the karts until the room's next race.
        functions.Wrap("sub_8023AE8", (context, next) => Guard("sub_8023AE8", () => AfterRoomRace(context, next)));
        functions.Wrap("sub_8024E88", (context, next) => Guard("sub_8024E88", () => AfterRoomRace(context, next)));
    }

    /// <summary>
    /// One frame of a running race: finishes the racers still on the road when it is time, and tells the room when this PC's
    /// race is over, except for a cup's last one.
    /// </summary>
    private void FinishRace(GuestContext context, Action next)
    {
        if (_begun)
        {
            bool anyFinished = AnyRacerFinished(context);
            // A room can end the round first (its limit is a server setting); the race then has to end too, or the game
            // would stay in it while the others start the next one
            bool roundOver = !_ended && _lastFrame >= 0 && _room.RoundFrame < 0
                && _room.State.Phase != NetplayPhase.None;
            if (roundOver || _raceEnd.ShouldFinishRest(_room.RoundFrame, anyFinished))
            {
                // 10 seconds after the winner finishes, counted in round frames so every PC ends on the same frame.
                if (_spec is { Mode: Game.BattleRace })
                {
                    EndBattle(context);
                }
                else
                {
                    FinishRest(context, _roomEndsRace);
                }
            }
        }
        if (_ended && _roomEndsRace)
        {
            // VS goes on until all but its last racer finish, computers included, then holds the picture a while;
            // the room's next race waits for neither
            FinishRest(context, true);
            if (PostRace.NextRoundStarted(_room.State.Phase, _room.State.Round, _round))
            {
                context.Write32(Game.RaceEndTimer, 0);
            }
        }
        next();

        if (_begun && !_ended && AllHumansFinished(context))
        {
            _ended = true;
            // A cup's last round goes on until the standings are up, for the room's rest to begin with them
            if (_roomEndsRace || _spec is not { LastOfSet: true })
            {
                _room.EndRound();
            }
            _context.Mod.Log.Info($"mksc-mp: race over, round {_round}");
        }
    }

    /// <summary>
    /// One frame of the boards after a cup's race: no retry screen, and the next race only when the room starts it. A cup's
    /// last race is over for the room once its points are added.
    /// </summary>
    private void ShowCupResults(GuestContext context, Action next)
    {
        if (!_begun)
        {
            next();
            return;
        }
        uint before = context.Read32(Game.GrandPrixPostRaceState);
        if (before == Game.PostRaceWaitForNext)
        {
            // Every PC leaves the results when the room's next round starts, so the next race starts inside it. A cup's
            // last results lead to the trophy, which doesn't wait for the room.
            ushort keys = context.Read16(Game.KeyPressed);
            if (PostRace.NextRoundStarted(_room.State.Phase, _room.State.Round, _round))
            {
                context.Write16(Game.KeyPressed, (ushort)(keys | Game.KeyA));
                if (!_released)
                {
                    _released = true;
                    _context.Mod.Log.Info(
                        $"mksc-mp: next round {_room.State.Round} started, leaving round {_round}'s results");
                }
            }
            else if (_spec is { LastOfSet: true })
            {
                if (++_lastResultsFrames >= LastResultsFrames)
                {
                    context.Write16(Game.KeyPressed, (ushort)(keys | Game.KeyA));
                }
            }
            else
            {
                context.Write16(Game.KeyPressed, (ushort)(keys & ~(Game.KeyA | Game.KeyStart)));
            }
        }
        if (before == Game.PostRaceFinishOrder)
        {
            ShowFinishOrder(context, next);
        }
        else
        {
            next();
        }
        uint after = context.Read32(Game.GrandPrixPostRaceState);
        uint kept = PostRace.AfterStep(before, after);
        // The results' first step adds the race's points, so from here on the standings are the cup's last
        if (before == Game.PostRaceResults && after != before && _spec is { LastOfSet: true })
        {
            EndCup(context);
        }
        if (kept != after)
        {
            context.Write32(Game.GrandPrixPostRaceState, kept);
            _context.Mod.Log.Info($"mksc-mp: no retry screen, results for round {_round}");
        }
    }

    /// <summary>Ends a cup's last round for the room, with the place of every player in the cup.</summary>
    private void EndCup(GuestContext context)
    {
        var karts = new (int Points, bool Human)?[SeatInputs.Seats];
        for (int kart = 0; kart < karts.Length; kart++)
        {
            uint driver = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
            if (driver != 0)
            {
                karts[kart] = (context.Read8(driver + Game.DriverCupPoints),
                    (context.Read32(driver + Game.DriverFlags) & Game.DriverHuman) != 0);
            }
        }
        int rest = PostRace.CupRest(_room.State.Season);
        if (CupStandings.Places(karts, _seatOfKart, _seats) is { } places)
        {
            _room.EndRound(rest, places);
            _context.Mod.Log.Info($"mksc-mp: cup over, places by seat {string.Join(",", places)}");
        }
        else
        {
            _room.EndRound(rest);
            _context.Mod.Log.Warn("mksc-mp: cup over without places: a seat has no kart");
        }
    }

    /// <summary>
    /// Ranks the cup for the trophy scene. The game looks for this PC's player by racer, which with two players of the same
    /// racer finds the better placed one, so the place comes from the kart instead.
    /// </summary>
    private static void RankForTrophies(GuestContext context, Action next)
    {
        next();
        uint localDriver = context.Read32(Game.RaceState + Game.LocalDriver);
        for (uint place = 0; localDriver != 0 && place < SeatInputs.Seats; place++)
        {
            if (context.Read32(Game.TrophyOrder + place * 4) == localDriver)
            {
                context.Registers.R0 = place;
                return;
            }
        }
    }

    /// <summary>Ends the race scene when the room's next round starts, or goes to the menu when the room is gone.</summary>
    private void AfterRoomRace(GuestContext context, Action next)
    {
        if (!_roomEndsRace)
        {
            next();
            return;
        }
        bool left = _room.State.Phase == NetplayPhase.None;
        if (_released || (!left && !PostRace.NextRoundStarted(_room.State.Phase, _room.State.Round, _round)))
        {
            return;
        }
        _released = true;
        context.Write8(Game.RaceState + Game.RaceExit, left ? Game.ExitToMenu : Game.ExitToNextRace);
        context.Write32(Game.RaceSceneOver, 1);
        _context.Mod.Log.Info($"mksc-mp: leaving round {_round}'s race for {(left ? "the menu" : "the next one")}");
    }

    private static bool AnyRacerFinished(GuestContext context)
    {
        for (uint i = 0; i < SeatInputs.Seats; i++)
        {
            uint driver = context.Read32(Game.RaceState + Game.Drivers + i * 4);
            if (driver == 0)
            {
                continue;
            }
            if ((context.Read32(driver + Game.DriverFlags) & Game.DriverFinished) != 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Whether every kart a player started the race in has finished, the computer's takeovers included: the finish-order
    /// board waits for those too, and only a running round can end their race.
    /// </summary>
    private bool AllHumansFinished(GuestContext context)
    {
        if (_cupUsers.Length <= 0)
        {
            return false;
        }
        for (int kart = 0; kart < _cupUsers.Length; kart++)
        {
            uint driver = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
            if (driver == 0)
            {
                continue;
            }
            uint flags = context.Read32(driver + Game.DriverFlags);
            if (((flags & Game.DriverHuman) != 0 || _takenOver[kart]) && (flags & Game.DriverFinished) == 0)
            {
                return false;
            }
        }
        return true;
    }

    private static bool HasFinished(GuestContext context, int kart)
    {
        uint driver = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
        return driver == 0 || (context.Read32(driver + Game.DriverFlags) & Game.DriverFinished) != 0;
    }

    /// <summary>
    /// Runs the finish-order board for this PC's player alone. The game keeps its counters for four players, so from the
    /// fifth on they overwrite the board's own rows, and it draws from whatever address the damaged row gives.
    /// </summary>
    private static void ShowFinishOrder(GuestContext context, Action next)
    {
        const uint drivers = Game.RaceState + Game.Drivers;
        byte humans = context.Read8(Game.RaceState + Game.HumanCount);
        uint localDriver = context.Read32(Game.RaceState + Game.LocalDriver);
        uint myKart = 0;
        while (myKart < humans && context.Read32(drivers + myKart * 4) != localDriver)
        {
            myKart++;
        }
        if (humans <= 1 || myKart == humans)
        {
            next();
            return;
        }

        var finishedFor = new uint[humans];
        for (uint kart = 0; kart < humans; kart++)
        {
            finishedFor[kart] = context.Read32(Game.FinishTimers + kart * 4);
        }
        uint firstDriver = context.Read32(drivers);
        context.Write8(Game.RaceState + Game.HumanCount, 1);
        context.Write32(drivers + myKart * 4, firstDriver);
        context.Write32(drivers, localDriver);
        context.Write32(Game.FinishTimers, finishedFor[myKart]);
        next();
        context.Write32(Game.FinishTimers, finishedFor[0]);
        context.Write32(drivers, firstDriver);
        context.Write32(drivers + myKart * 4, localDriver);
        context.Write8(Game.RaceState + Game.HumanCount, humans);

        // The standings add the points, so every PC has to reach them on the same frame: when the last player's board is
        // done
        if (context.Read32(Game.GrandPrixPostRaceState) == Game.PostRaceDecide && !PostRace.BoardsDone(finishedFor))
        {
            context.Write32(Game.GrandPrixPostRaceState, Game.PostRaceFinishOrder);
        }
    }

    /// <summary>Finishes every kart a player started the race in, or every racer.</summary>
    private void FinishRest(GuestContext context, bool computers)
    {
        for (int kart = 0; kart < SeatInputs.Seats; kart++)
        {
            uint driver = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
            if (driver == 0)
            {
                continue;
            }
            uint flags = context.Read32(driver + Game.DriverFlags);
            if ((flags & Game.DriverFinished) == 0 && (computers || (flags & Game.DriverHuman) != 0 || _takenOver[kart]))
            {
                context.Write32(driver + Game.DriverFlags, flags | Game.DriverFinished);
            }
        }
    }

    /// <summary>
    /// Ends a Battle on time. The game goes on until at most one kart has balloons and doesn't look at the finished flag,
    /// so everyone but the leader loses theirs: the kart with the most balloons, then the one the game ranks higher.
    /// </summary>
    private static void EndBattle(GuestContext context)
    {
        Span<uint> drivers = stackalloc uint[SeatInputs.Seats];
        Span<byte> balloons = stackalloc byte[SeatInputs.Seats];
        Span<ushort> ranks = stackalloc ushort[SeatInputs.Seats];
        for (int kart = 0; kart < SeatInputs.Seats; kart++)
        {
            drivers[kart] = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
            if (drivers[kart] != 0)
            {
                balloons[kart] = context.Read8(drivers[kart] + Game.DriverBalloons);
                ranks[kart] = context.Read16(drivers[kart] + Game.DriverRank);
            }
        }
        int leader = RaceEnd.BattleLeader(balloons, ranks);
        for (int kart = 0; kart < SeatInputs.Seats; kart++)
        {
            if (drivers[kart] != 0 && kart != leader)
            {
                context.Write8(drivers[kart] + Game.DriverBalloons, 0);
            }
        }
    }
}
