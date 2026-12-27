using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Reads the header of an Age of Empires III <c>.age3Yrec</c> recorded game — the
/// file the engine writes on its own when a match ends, in
/// <c>Documents\My Games\&lt;mod&gt;\Savegame\</c>.
///
/// <para><b>Why this exists.</b> The launcher reports finished matches to the lobby
/// backend, but has no idea what was played: the map goes up as null and every
/// participant as a draw. The recorded game is the only artefact that knows, and it
/// is written for every match without asking the player for anything.</para>
///
/// <para><b>What it does NOT do.</b> The header is the pre-game lobby configuration,
/// so it does not say who won — verified against a real 2v2: 309 keys, none about
/// the outcome (<c>rank</c> and <c>winratio</c> are the players' ESO ladder stats
/// from BEFORE the match), and the command stream that follows carries no readable
/// resign or defeat marker among its ~27,000 strings, which are all asset names.
/// Deriving a winner means decoding the command opcodes; that is a separate job.</para>
///
/// <para><b>Pure and WPF-free on purpose</b>, like <see cref="VerifyService"/> and
/// <c>AddonRisk</c>, so the format work is pinned by unit tests against bytes the
/// game actually wrote rather than a fixture built from a guess.</para>
///
/// <para><b>Read-only.</b> Nothing here writes to the replay; the byte-faithful rule
/// that governs installs applies just as much to a file the player may want to watch.</para>
/// </summary>
public static class ReplayParserService
{
    /// <summary>Container magic — the same four bytes AoE2 recorded games use.</summary>
    private static readonly byte[] Magic = { (byte)'l', (byte)'3', (byte)'3', (byte)'t' };

    /// <summary>
    /// Sanity ceiling on the decompressed stream. A real 25-minute 2v2 decompresses to
    /// ~8.9 MB, so 256 MB is far above anything legitimate while still refusing to
    /// inflate a hostile or corrupt file into memory without limit.
    /// </summary>
    internal const int MaxDecompressedBytes = 256 * 1024 * 1024;

    /// <summary>Longest plausible key or string value, in UTF-16 characters.</summary>
    private const int MaxStringChars = 1024;

    /// <summary>
    /// Dictionary value type tags and their widths, all four measured against a real
    /// 2v2 (370 keys: 159 ints, 150 strings, 35 bools, 26 floats).
    ///
    /// <para>Getting this table complete is what makes the walk work at all. With only
    /// the two obvious types the very first bool — <c>gamerestored</c>, the 3rd key —
    /// ends the walk, which still yields the map and player count (they come earlier)
    /// while silently returning ZERO players. A partial table doesn't fail loudly, it
    /// truncates.</para>
    /// </summary>
    private const uint TypeFloat = 1;   // 4 bytes
    private const uint TypeInt = 2;     // 4 bytes
    private const uint TypeBool = 5;    // 1 byte
    private const uint TypeString = 9;  // [uint32 chars][UTF-16LE]

    /// <summary>An empty slot. Those players are placeholders, not participants.</summary>
    private const uint SlotTypeEmpty = 3;

    /// <summary>A human player, as opposed to the AI (1) or the nature slot (2).</summary>
    public const uint SlotTypeHuman = 0;

    /// <summary>
    /// One player slot. <paramref name="Civilization"/> is the raw index the file
    /// carries, NOT a name: the index means different civilizations in different mods
    /// (civ 8 in Struggle of Indonesia is not civ 8 in Wars of Liberty), and resolving
    /// it needs that mod's own civ list. Handing back the number keeps this honest.
    ///
    /// <para>Turning it into a name is <see cref="CivNameResolver"/>'s job, and it needs an
    /// install path this class has no business knowing about. The index is <b>1-based</b> —
    /// measured, see the .age3Yrec section of the multiplayer rules — but that arithmetic lives
    /// there too, so nothing has to do it twice.</para>
    /// </summary>
    /// <param name="Explorer">The explorer the player named. Not read for any verdict —
    /// it is one of the three fields that make a stored match recognisable as a game somebody
    /// actually played rather than a row of ids.</param>
    /// <param name="HomeCityLevel">That player's home city level.</param>
    /// <param name="HomeCityFile">The deck FILE the player brought — <c>sp_Beijing_homecity.xml</c>.
    /// <b>The name is where this stops.</b> The contents live on that player's own machine, and
    /// which cards were played is not in the recording at all; see the card section of
    /// <c>docs/reference/forensic-notes-multiplayer.md</c>.</param>
    /// <param name="Explorer">The explorer this player named.</param>
    /// <param name="HomeCityLevel">This player's home city level.</param>
    /// <param name="HomeCityFile">
    /// The deck FILE the player brought — <c>sp_Beijing_homecity.xml</c>. <b>The name is where
    /// this stops:</b> the contents live on that player's own machine, and which cards were
    /// actually sent is not in the recording at all — see the card section of
    /// <c>docs/reference/forensic-notes-multiplayer.md</c>.
    /// </param>
    /// <param name="TeamId">
    /// <c>gameplayer{N}teamid</c> — the LOBBY's Team dropdown, <b>not</b> the side the player
    /// actually played on. It is <c>-1</c> whenever nobody picked a team and is often only half
    /// filled (<c>[0,-1]</c>, <c>[0,-1,-1,1]</c> in the measured corpus), which is how the first
    /// competitive 2v2s all went down as "no teams". Kept for diagnostics; read
    /// <see cref="Team"/> for the side.
    /// </param>
    /// <param name="GameTeam">
    /// The side the game ASSIGNED at start, from the map-setup string — see
    /// <see cref="ReadSetupTeams"/>. <c>-1</c> when the string could not be read with certainty.
    /// </param>
    /// <param name="SidesConflict">
    /// The lobby's teams and the game's put different people together — see
    /// <see cref="LobbyContradictsGame"/>. The same on every player of a recording.
    /// </param>
    /// <remarks>
    /// The trailing parameters are <b>optional on purpose</b>: every existing caller and every
    /// existing test constructs this record positionally, and none of them care about fields that
    /// no verdict reads. The three home-city ones are surfaced for the local match list, where
    /// what makes a row recognisable as a game somebody played is exactly this — who, as whom,
    /// with which explorer and which deck — rather than a set of ids.
    /// </remarks>
    public sealed record ReplayPlayer(
        int Slot,
        string Name,
        int Civilization,
        int TeamId,
        uint SlotType,
        string Explorer = "",
        int HomeCityLevel = 0,
        string HomeCityFile = "",
        int GameTeam = -1,
        bool SidesConflict = false)
    {
        public bool IsHuman => SlotType == SlotTypeHuman;

        /// <summary>
        /// The side this player played on, or <c>-1</c> when it is not known.
        ///
        /// <para>The game's own assignment wins, and the lobby's dropdown only fills in when the
        /// setup string could not be read — which keeps every recording that already worked
        /// reading the same. <b>When the two put different people together, the answer is -1</b>,
        /// which refuses the team map: that is not a recording this reading understands.</para>
        /// </summary>
        public int Team => SidesConflict ? -1 : GameTeam >= 0 ? GameTeam : Math.Max(TeamId, -1);
    }

    /// <summary>
    /// Whether the lobby's teams and the game's disagree about WHO PLAYED WITH WHOM.
    ///
    /// <para><b>The numbers themselves mean nothing.</b> The game numbers the sides in slot order,
    /// so a host who picked Team 2 is side 0 in the setup string and 1 in the dropdown, with the
    /// same four people on the same two sides. Comparing the numbers left a real 2v2 without teams
    /// (ESOC_Florida, 2026-12-26), and the room's own teams make that the ordinary case whenever
    /// the host is on Team 2. A player with no lobby team says nothing either way.</para>
    /// </summary>
    internal static bool LobbyContradictsGame(IReadOnlyList<ReplayPlayer> players)
    {
        var both = players.Where(p => p.TeamId >= 0 && p.GameTeam >= 0).ToList();
        return both.Any(a => both.Any(b => (a.TeamId == b.TeamId) != (a.GameTeam == b.GameTeam)));
    }

    /// <summary>
    /// What the pre-game header knows about a match.
    ///
    /// <para><paramref name="MapName"/> is the map that was actually played, which is
    /// <c>gamefilename</c> and NOT <c>gamemapname</c>. On a competitive game the latter
    /// holds the map POOL — a real 2v2 reports <c>gamemapname="ESOC Maps"</c> against
    /// <c>gamefilename="ESOC_Baja California"</c>. They agree on a plain skirmish
    /// (both "amazonia"), which is exactly why picking the wrong one looks right until
    /// it reaches the games people care about. <paramref name="MapPool"/> keeps the
    /// other value rather than throwing it away.</para>
    /// </summary>
    /// <param name="RandomSeed">
    /// The map seed, and with <paramref name="HostTime"/> the closest thing this format
    /// has to an identifier for the MATCH itself.
    ///
    /// <para>It is the number that makes every machine generate the same map, so by
    /// construction both players of one game carry it and two different games do not.
    /// Measured across six real recordings: six different seeds, including two
    /// back-to-back games by the same host on the same evening (22235 and 15346, host
    /// clocks fifteen apart) — which is exactly the case that a name or a timestamp
    /// cannot tell apart.</para>
    ///
    /// <para>Only 15 bits in practice (the largest seen is 32747), so it is never used
    /// alone: paired with the host clock, two distinct matches would have to collide on
    /// both. Zero when the file did not carry it.</para>
    /// </param>
    /// <param name="HostTime">
    /// The host's clock at match start, as the recording records it. Travels with the
    /// seed and is never the sole discriminator.
    ///
    /// <para><b>Unverified across machines.</b> Only one side of each match was available
    /// to measure, so whether the guest's recording carries the same value is plausible
    /// but not established. Nothing is allowed to depend on it until a two-machine test
    /// settles it — see the multiplayer rules.</para>
    /// </param>
    public sealed record ReplayHeader(
        string GameVersion,
        string GameName,
        string MapName,
        string MapPool,
        int PlayerCount,
        IReadOnlyList<ReplayPlayer> Players,
        uint RandomSeed = 0,
        uint HostTime = 0);

    /// <summary>
    /// Unwraps the container: checks the magic, reads the declared decompressed size
    /// and inflates the zlib stream that follows.
    ///
    /// <para>The declared size is verified against what actually came out. That check
    /// is free and it is the cheapest way to notice a truncated or corrupt recording
    /// before spending any effort parsing it.</para>
    ///
    /// <para>Returns null for anything that isn't a readable recorded game. It never
    /// throws: this reads a file written by a 2007 game engine, possibly half-flushed
    /// because the process was killed, and the caller is a best-effort path on the
    /// way out of a match.</para>
    /// </summary>
    public static byte[]? TryReadContainer(byte[] raw)
    {
        if (raw == null || raw.Length < 12) return null;

        for (var i = 0; i < Magic.Length; i++)
        {
            if (raw[i] != Magic[i]) return null;
        }

        try
        {
            var declared = BitConverter.ToUInt32(raw, 4);
            if (declared == 0 || declared > MaxDecompressedBytes) return null;

            using var input = new MemoryStream(raw, 8, raw.Length - 8, writable: false);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream((int)Math.Min(declared, 16 * 1024 * 1024));
            zlib.CopyTo(output);

            var data = output.ToArray();
            // A mismatch means the recording is truncated or the length lied. Either
            // way the offsets below can't be trusted, so refuse rather than parse it.
            if (data.Length != declared) return null;
            return data;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Replay: container unreadable: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Walks the settings dictionary in the decompressed stream.
    ///
    /// <para>Framing, decoded from real files:</para>
    /// <code>
    /// [uint32 nChars][key, UTF-16LE]
    /// [uint32 type]   9 = string -> [uint32 nChars][value, UTF-16LE]
    ///                 2 = int    -> [uint32 value]
    /// </code>
    ///
    /// <para>Anything unrecognised ends the walk instead of trying to resynchronise.
    /// Skipping ahead on a bad length would let the parser wander into the command
    /// stream and report confident nonsense; stopping yields whatever was read
    /// cleanly, which the caller can judge by whether it found any players.</para>
    /// </summary>
    public static ReplayHeader? ParseHeader(byte[] data)
    {
        if (data == null || data.Length < 32) return null;

        var dict = ReadDictionary(data);
        if (dict.Count == 0) return null;

        var players = new List<ReplayPlayer>();
        // 12 covers AoE3's 8 player slots plus the nature/placeholder ones above them.
        for (var slot = 0; slot <= 12; slot++)
        {
            if (!dict.TryGetValue($"gameplayer{slot}name", out var nameObj)) continue;

            var type = GetUInt(dict, $"gameplayer{slot}type");
            if (type == SlotTypeEmpty) continue;          // unfilled slot

            var name = nameObj as string ?? "";
            if (type != SlotTypeHuman && string.IsNullOrEmpty(name)) continue;   // nature slot

            players.Add(new ReplayPlayer(
                Slot: slot,
                Name: name,
                Civilization: unchecked((int)GetUInt(dict, $"gameplayer{slot}civ")),
                TeamId: unchecked((int)GetUInt(dict, $"gameplayer{slot}teamid")),
                SlotType: type,
                // Already in the dictionary this loop walks — nothing new is parsed, three
                // more keys are simply surfaced.
                Explorer: GetString(dict, $"gameplayer{slot}explorername"),
                HomeCityLevel: unchecked((int)GetUInt(dict, $"gameplayer{slot}hclevel")),
                HomeCityFile: GetString(dict, $"gameplayer{slot}hcfilename")));
        }

        var pool = GetString(dict, "gamemapname");
        var file = GetString(dict, "gamefilename");
        var numPlayers = unchecked((int)GetUInt(dict, "gamenumplayers"));
        var seed = GetUInt(dict, "gamerandomseed");

        // The sides the game assigned, which the dictionary above does not carry — teamid is the
        // lobby's dropdown. All-or-nothing: either every player gets the side the string names,
        // or nobody does and Team falls back to the lobby value exactly as before.
        var setupTeams = ReadSetupTeams(data, file, numPlayers, seed, players, out _);
        if (setupTeams != null)
        {
            for (var i = 0; i < players.Count; i++)
                players[i] = players[i] with { GameTeam = setupTeams[players[i].Slot] };

            if (LobbyContradictsGame(players))
                for (var i = 0; i < players.Count; i++)
                    players[i] = players[i] with { SidesConflict = true };
        }

        return new ReplayHeader(
            GameVersion: ReadVersionString(data),
            GameName: GetString(dict, "gamename"),
            // The specific map wins; the pool is the fallback for anything that only
            // records one of the two.
            MapName: file.Length > 0 ? file : pool,
            MapPool: pool,
            PlayerCount: numPlayers,
            Players: players,
            // Already in the dictionary this method walks — nothing new is parsed, two
            // more keys are simply surfaced. See the record's docs for what they buy.
            RandomSeed: seed,
            HostTime: GetUInt(dict, "gamehosttime"));
    }

    /// <summary>Convenience for the whole path: bytes on disk to a parsed header.</summary>
    public static ReplayHeader? TryParse(byte[] raw)
    {
        var data = TryReadContainer(raw);
        return data == null ? null : ParseHeader(data);
    }

    /// <summary>
    /// The side each player was ASSIGNED when the game started, keyed by slot — or <b>null</b>
    /// when that cannot be read with certainty.
    ///
    /// <para><b>Why this exists.</b> The settings dictionary's <c>gameplayer{N}teamid</c> is the
    /// lobby's Team dropdown: <c>-1</c> when nobody touches it, and the first four competitive
    /// 2v2s all carried <c>-1</c> for every player, so the team map refused and the server stored
    /// them as <c>not_1v1</c>. The game writes the real sides in a second place — a
    /// length-prefixed UTF-16 string after the dictionary:</para>
    /// <code>
    /// &lt;gamefilename&gt;/&lt;gamenumplayers&gt;/&lt;gamerandomseed&gt;/0/&lt;team1&gt;/&lt;civ1&gt;/…/&lt;teamN&gt;/&lt;civN&gt;
    /// ESOC_Baja California/4/19762/0/1/35/0/34/1/48/0/4
    /// </code>
    ///
    /// <para><b>Measured, not guessed:</b> over 90 readable recordings — every 1v1, skirmish and
    /// four-player file on the maintainer's disk, one of them Struggle of Indonesia — the string
    /// is present exactly once, every civilization in it equals the header's, and wherever the
    /// lobby did fill <c>teamid</c> the two agree. Every mod runs the same engine build
    /// (<c>6.0108.0321.0137</c>), whose code writes it, so no per-mod rule exists or may be
    /// added.</para>
    ///
    /// <para><b>Searched across the WHOLE stream, byte by byte, never in a window.</b> Its offset
    /// ranged from 19,912 to 48,023 bytes in that corpus and some copies sit at an ODD offset, so
    /// a window would be a guess and a UTF-16-aligned scan would miss real files. That was the
    /// exact mistake the 1v1 trailer made with an 8-byte window, which lost one match in five.</para>
    ///
    /// <para><b>Every check is a refusal and the answer is all-or-nothing.</b> The prefix must
    /// be this file's own map, player count and seed; the occurrence must be the only one; the
    /// token count must be exact; every civilization must equal that slot's header civilization;
    /// every team must be a non-negative number; and the header must describe exactly the
    /// players the string does. A recording that fails any of it keeps the lobby's value, which
    /// is what every recording had before this — it can lose its teams, never get wrong ones.</para>
    /// </summary>
    /// <param name="reason">Why nothing was returned, for a diagnostic line; empty on success.</param>
    internal static IReadOnlyDictionary<int, int>? ReadSetupTeams(
        byte[] data, string mapFile, int numPlayers, uint seed,
        IReadOnlyList<ReplayPlayer> players, out string reason)
    {
        reason = "";
        if (data == null || players == null) { reason = "nothing to read"; return null; }
        if (string.IsNullOrEmpty(mapFile)) { reason = "the header names no map"; return null; }
        if (numPlayers < 1 || numPlayers > 12) { reason = $"implausible player count {numPlayers}"; return null; }

        var prefixText = mapFile + "/"
            + numPlayers.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/"
            + seed.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
        var prefix = Encoding.Unicode.GetBytes(prefixText);

        IReadOnlyDictionary<int, int>? found = null;
        var valid = 0;
        var unrecognised = 0;
        var from = 0;
        while (from < data.Length)
        {
            var hit = data.AsSpan(from).IndexOf(prefix);
            if (hit < 0) break;
            var at = from + hit;
            from = at + 1;

            // A real string carries its own length in the four bytes before it. A hit without a
            // plausible one is the same text inside something else (a chat line, say), which is
            // not the engine's record of the match and is simply not a candidate.
            if (at < 4) continue;
            var chars = BitConverter.ToUInt32(data, at - 4);
            if (chars == 0 || chars > MaxStringChars) continue;
            var bytes = (int)chars * 2;
            if (bytes <= prefix.Length || at + bytes > data.Length) continue;

            var tail = Encoding.Unicode.GetString(data, at + prefix.Length, bytes - prefix.Length);
            var teams = ParseSetupTail(tail, numPlayers, players);
            if (teams == null) { unrecognised++; continue; }

            valid++;
            found = teams;
        }

        if (valid == 1 && unrecognised == 0) return found;

        reason = valid == 0 && unrecognised == 0
            ? "no setup string"
            : $"{valid} valid and {unrecognised} unrecognised setup string(s)";
        return null;
    }

    /// <summary>
    /// What follows the <c>map/players/seed/</c> prefix: one field the game always writes as 0
    /// (not interpreted, only required to be a number), then a team and a civilization per slot,
    /// slot 1 first. Null on the first thing that does not fit.
    /// </summary>
    private static IReadOnlyDictionary<int, int>? ParseSetupTail(
        string tail, int numPlayers, IReadOnlyList<ReplayPlayer> players)
    {
        var parts = tail.Split('/');
        if (parts.Length != 1 + 2 * numPlayers) return null;
        if (!TryParseCount(parts[0], out _)) return null;

        var bySlot = new Dictionary<int, int>();
        for (var k = 0; k < numPlayers; k++)
        {
            if (!TryParseCount(parts[1 + 2 * k], out var team)) return null;
            if (!TryParseCount(parts[2 + 2 * k], out var civ)) return null;

            var slot = k + 1;
            var player = players.FirstOrDefault(p => p.Slot == slot);
            // The civilization is what proves this string describes THIS header's players, slot
            // for slot. A mismatch means the string, the slot numbering or the header reading is
            // not what was measured, and any team read from it would be a guess.
            if (player == null || player.Civilization != civ) return null;
            bySlot[slot] = team;
        }

        // Every player the header describes must be one the string described — never a map that
        // covers three of four people.
        if (players.Count != numPlayers) return null;
        if (players.Any(p => !bySlot.ContainsKey(p.Slot))) return null;
        return bySlot;
    }

    /// <summary>Digits only — no sign, no spaces — into a non-negative int.</summary>
    private static bool TryParseCount(string text, out int value)
        => int.TryParse(text, System.Globalization.NumberStyles.None,
               System.Globalization.CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// One resign command: <paramref name="Sender"/> told the game that <paramref name="Target"/>
    /// is out. <paramref name="Offset"/> is where the 81-byte record starts in the inflated stream.
    ///
    /// <para><b>The target is the player who LOST, never the sender.</b> Usually they are the
    /// same person resigning himself (86 of 90 measured), but a machine also removes somebody
    /// else: the human resigns the defeated AI in a skirmish, and in a four-player game one
    /// player removed two dropped opponents. A removal counts against its target whoever sent
    /// it — the same treatment the 1v1 trailer has always given a drop.</para>
    /// </summary>
    public sealed record ResignRecord(int Offset, int Sender, int Target);

    /// <summary>The fixed opening of a resign record — command 0x10, as bytes.</summary>
    private static readonly byte[] ResignOpening = { 0x01, 0x10, 0x00, 0x00, 0x00, 0x10 };

    /// <summary>A resign record's length, every byte of it accounted for below.</summary>
    internal const int ResignRecordBytes = 81;

    /// <summary>
    /// Where, inside a resign record, the 1v1 "outcome block" begins. That block is not a
    /// separate trailer at all: it is the last 32 bytes of the last resign record, which is why
    /// it sat 81-276 bytes from the end and why an 8-byte window kept missing it.
    /// </summary>
    internal const int ResignBlockOffsetInRecord = 49;

    /// <summary>
    /// Every resign command in the recording, in the order they were given.
    ///
    /// <para><b>The layout, measured on all 90 records in the corpus</b> (offsets from the record
    /// start; little-endian):</para>
    /// <code>
    /// +0   01 10 00 00 00 10        command 0x10
    /// +6   sender (uint32)
    /// +10  FF × 8
    /// +18  3 · 1 · sender · 3       four uint32
    /// +34  00 × 8
    /// +42  2 (uint32)
    /// +46  81, then 00 × 14
    /// +61  FF × 8
    /// +69  TARGET (uint32)          the player who is out
    /// +73  sender again (uint32)
    /// +77  a count that varies (1, 2, 4) and is not read
    /// </code>
    ///
    /// <para><b>The whole stream is scanned, because in a team game the earlier resignations sit
    /// far from the end</b> — 12 KB to 271 KB measured — while only the LAST one is near it.
    /// Reading a window would decide team matches from whichever casualty happened to be last.</para>
    ///
    /// <para>Every byte above is checked, the sender must appear three times, and both slots must
    /// be players this header describes. Anything less is not a record. Whether the target is
    /// human is the caller's question: a skirmish's records are real and worth reading back.</para>
    /// </summary>
    public static IReadOnlyList<ResignRecord> ReadResignations(byte[] data, ReplayHeader? header)
    {
        var found = new List<ResignRecord>();
        if (data == null || header == null || header.Players.Count == 0) return found;

        var slots = new HashSet<int>(header.Players.Select(p => p.Slot));
        var from = 0;
        while (from < data.Length)
        {
            var hit = data.AsSpan(from).IndexOf(ResignOpening);
            if (hit < 0) break;
            var at = from + hit;
            from = at + 1;

            if (!TryReadResignRecord(data, at, out var sender, out var target)) continue;
            if (!slots.Contains(sender) || !slots.Contains(target)) continue;

            found.Add(new ResignRecord(at, sender, target));
            // Two records cannot overlap, so the next one starts after this one at the earliest.
            from = at + ResignRecordBytes;
        }
        return found;
    }

    /// <summary>One record at <paramref name="at"/>, validated byte for byte. See <see cref="ReadResignations"/>.</summary>
    private static bool TryReadResignRecord(byte[] d, int at, out int sender, out int target)
    {
        sender = -1;
        target = -1;
        if (at < 0 || at + ResignRecordBytes > d.Length) return false;

        var s = BitConverter.ToUInt32(d, at + 6);
        if (!AllBytes(d, at + 10, 8, 0xFF)) return false;
        if (BitConverter.ToUInt32(d, at + 18) != 3) return false;
        if (BitConverter.ToUInt32(d, at + 22) != 1) return false;
        if (BitConverter.ToUInt32(d, at + 26) != s) return false;
        if (BitConverter.ToUInt32(d, at + 30) != 3) return false;
        if (!AllBytes(d, at + 34, 8, 0x00)) return false;
        if (BitConverter.ToUInt32(d, at + 42) != 2) return false;
        if (d[at + 46] != 0x81) return false;
        if (!AllBytes(d, at + 47, 14, 0x00)) return false;
        if (!AllBytes(d, at + 61, 8, 0xFF)) return false;
        if (BitConverter.ToUInt32(d, at + 73) != s) return false;

        sender = unchecked((int)s);
        target = unchecked((int)BitConverter.ToUInt32(d, at + 69));
        return true;
    }

    private static bool AllBytes(byte[] d, int start, int count, byte value)
    {
        for (var i = 0; i < count; i++)
            if (d[start + i] != value) return false;
        return true;
    }

    /// <summary>
    /// Whether this file's resign records and its outcome block tell the same story.
    ///
    /// <para><b>This is what makes reading resign records safe for a mod nobody has measured.</b>
    /// The outcome block is what the 1v1 path has always trusted, and it is the tail of the last
    /// resign record — so when a file ends with one, that record must start exactly
    /// <see cref="ResignBlockOffsetInRecord"/> bytes before it and name the same loser. That
    /// proves, inside each file and with no mod consulted, that command 0x10 is the resignation.
    /// A future engine where it meant something else fails here and the match keeps today's
    /// reading; it can never be given a wrong winner.</para>
    ///
    /// <para>A file with no block answers true: there is nothing to contradict, and the records
    /// stand on their byte-exact layout alone. A block that NO record wrote answers false.</para>
    /// </summary>
    public static bool ResignationsAgreeWithOutcome(
        IReadOnlyList<ResignRecord>? records, ReplayOutcome? outcome)
    {
        if (outcome == null || outcome.BlockOffset < 0) return true;
        if (records == null || records.Count == 0) return false;

        var last = records[records.Count - 1];
        return last.Offset + ResignBlockOffsetInRecord == outcome.BlockOffset
            && last.Target == outcome.LoserSlot;
    }

    /// <summary>
    /// The resign list as one line for a diagnostic — "1:El Taita resigned, 2:Kaiser resigned",
    /// or "3:Jeops removed by 4:Geaf_Argento" when somebody else sent it. Never used for a
    /// decision; it is the line anyone disputing a dropped player will need.
    /// </summary>
    public static string DescribeResignations(
        IReadOnlyList<ResignRecord>? records, IReadOnlyList<ReplayPlayer>? players)
    {
        if (records == null || records.Count == 0) return "none";

        string Who(int slot)
        {
            var name = players?.FirstOrDefault(p => p.Slot == slot)?.Name;
            return string.IsNullOrWhiteSpace(name) ? slot.ToString() : $"{slot}:{name}";
        }

        return string.Join(", ", records.Select(r => r.Sender == r.Target
            ? $"{Who(r.Target)} resigned"
            : $"{Who(r.Target)} removed by {Who(r.Sender)}"));
    }

    /// <summary>
    /// Whether this recording is plausibly the match the launcher just watched, rather
    /// than some other file that happens to be newer.
    ///
    /// <para><b>Picking "the newest file" alone is not safe, and the failure is ordinary
    /// rather than exotic.</b> Downloaded replays live in <c>Savegame\</c>, because that
    /// is where the game looks for them, and their timestamp is when they were copied.
    /// On the maintainer's own disk, two replays belonging to other players sat eleven
    /// minutes newer than his own games — so a match started in between would have
    /// selected a stranger's file and reported a result for two people who never
    /// played it.</para>
    ///
    /// <para>Two checks, both from data the launcher already holds:</para>
    /// <list type="bullet">
    ///   <item>the host is among the players — the strong one, since another player's
    ///         replay simply does not contain him;</item>
    ///   <item>the number of humans matches the room's participants.</item>
    /// </list>
    ///
    /// <para><b>There used to be a third — "the slot that recorded the file is the
    /// host's", taken from the trailer's B field — and it REJECTED THE WINNER'S OWN
    /// RECORDING in every multiplayer match.</b> B does not identify the recorder: the
    /// two players' copies of one match are byte-identical for the last 64 bytes, so no
    /// field in there can say which of them wrote it. In multiplayer B is the loser, so
    /// the gate passed only for whoever lost. Combined with <c>HostResultFrom</c> reading
    /// the same field as the host's slot, a match could be rated only when the host LOST;
    /// a host who won had his recording thrown away here with "is not this match". Proven
    /// on three matches with both players' files and both players' logs. See
    /// <see cref="ReadOutcome"/> for what B actually appears to be.</para>
    ///
    /// <para>The host's name comes from his AoE3 profile, so it is compared
    /// case-insensitively and trimmed; anything blank fails, because an unknown host
    /// cannot confirm anything.</para>
    ///
    /// <para><b>An unknown head count fails too</b>, for exactly that reason —
    /// <paramref name="expectedHumans"/> of zero means the room's roster was lost, not that the
    /// check is optional. It used to be skipped instead, which quietly reduced three checks to
    /// two at precisely the moment there was least to go on. The caller announces the recording
    /// separately when it only wants to name the file, so failing here costs nothing but a
    /// result nobody could stand behind.</para>
    /// </summary>
    public static bool LooksLikeThisMatch(
        ReplayHeader? header, string hostProfileName, int expectedHumans)
    {
        if (header == null) return false;

        var humans = header.Players.Where(p => p.IsHuman).ToList();
        if (expectedHumans <= 0 || humans.Count != expectedHumans) return false;

        return FindPlayerSlot(header, hostProfileName) >= 0;
    }

    /// <summary>
    /// The slot of the human called <paramref name="profileName"/>, or <c>-1</c>.
    ///
    /// <para><b>This is the only supported way to learn which slot the local player
    /// occupies.</b> The name comes from his own AoE3 profile, is written into the
    /// recording by the game, and is the one thing in the file that differs between two
    /// people — so it identifies him where the outcome trailer cannot. Matching is
    /// trimmed and case-insensitive; a blank name finds nobody, because an unknown player
    /// cannot confirm anything.</para>
    ///
    /// <para>Extracted so <see cref="LooksLikeThisMatch"/> and the caller that needs the
    /// host's slot for <see cref="HostResultFrom"/> cannot drift apart: they used to
    /// answer "which slot is ours" two different ways, and the other one was wrong.</para>
    /// </summary>
    public static int FindPlayerSlot(ReplayHeader? header, string profileName)
    {
        if (header == null) return -1;
        if (string.IsNullOrWhiteSpace(profileName)) return -1;

        var match = header.Players.FirstOrDefault(p => p.IsHuman
            && string.Equals(p.Name.Trim(), profileName.Trim(), StringComparison.OrdinalIgnoreCase));
        return match?.Slot ?? -1;
    }

    /// <summary>How much the outcome below can be trusted. Two values, not a bool,
    /// so a caller cannot read "I don't know" as "it was a draw".</summary>
    public enum ReplayOutcomeConfidence
    {
        /// <summary>Report a draw. Never guess a winner from this.</summary>
        Ambiguous,
        Confident,
    }

    /// <summary>
    /// Who lost and who won. Slots are -1 when unknown.
    ///
    /// <para><paramref name="SignaturePresent"/> answers a different question from
    /// <paramref name="Confidence"/>, and the caller needs both: false means the recording
    /// ends without the trailer at all — the game was closed before it finished writing
    /// the ending — while an Ambiguous outcome WITH a signature means the trailer was read
    /// and simply did not name a result we can use. Those are different things to tell a
    /// player, which is why they are different fields.</para>
    ///
    /// <para><paramref name="BlockOffset"/> is where the accepted block starts in the stream, or
    /// -1 when none was accepted. It exists for one check:
    /// <see cref="ResignationsAgreeWithOutcome"/>, which proves the block is the tail of the last
    /// resign record.</para>
    /// </summary>
    public sealed record ReplayOutcome(
        ReplayOutcomeConfidence Confidence,
        int LoserSlot,
        int WinnerSlot,
        int TrailerSecondSlot,
        bool SignaturePresent,
        System.Collections.Generic.IReadOnlyList<int>? EliminatedSlots = null,
        int BlockOffset = -1);

    /// <summary>The 12 zero bytes + 8 × 0xFF that precede the trailing triple.</summary>
    private const int OutcomeTrailerBytes = 32;

    /// <summary>
    /// How far back from the end of the file the outcome block may sit.
    ///
    /// <para><b>This was 8, and 8 was losing one competitive match in five.</b> Measured over 20
    /// readable 1v1 recordings: the old bound decided 16 of them, and the four it gave up on had
    /// a perfectly valid block at 78, 79, 135 and 195 bytes from the end. The player saw "the
    /// recording gave no result" and the match went down unrated — which is how it was reported,
    /// by a player whose 21-minute game simply did not count.</para>
    ///
    /// <para><b>The measurement that makes a window this wide safe, because the old comment's
    /// caution was right about the danger and wrong about the remedy.</b> The pattern
    /// <c>00×12 FF×8</c> IS ordinary command-stream data — 3,155 occurrences in the reported
    /// file — so a parser that simply took the nearest hit would be reading noise. Within the
    /// last 512 bytes of those same 20 files there are 26 candidates; exactly 20 pass validation,
    /// <b>one per file, never two</b>, and the 6 rejected are unmistakable rubbish (<c>A = -1</c>
    /// with <c>C = 3212836864</c>, which is the float <c>-1.0</c> repeated). So the safety comes
    /// from validating each candidate, not from the window being small — which is what the old
    /// comment said in its last paragraph while the constant said otherwise.</para>
    ///
    /// <para>512 against a measured maximum of 195: wide enough that the next few bytes of
    /// variation cost nothing, narrow enough that it is still the tail of the file rather than a
    /// search. <b>Do not raise it without repeating the measurement</b> — the density of
    /// accidental signatures is what bounds this, and it grows with the window.</para>
    ///
    /// <para><b>Never do this by trimming trailing zeros instead.</b> The block's own last field
    /// is <c>02 00 00 00</c> — it ENDS in three zeros — so trimming eats the payload. Anchor on
    /// the signature, never on the end of the file.</para>
    /// </summary>
    private const int MaxTrailingSlack = 512;

    /// <summary>The signature at an exact offset: 12 zero bytes then 8 × 0xFF.</summary>
    private static bool HasSignatureAt(byte[] data, int start)
    {
        for (var i = 0; i < 12; i++)
            if (data[start + i] != 0x00) return false;
        for (var i = 12; i < 20; i++)
            if (data[start + i] != 0xFF) return false;
        return true;
    }

    /// <summary>
    /// Every signature in the tail, nearest to the end first.
    ///
    /// <para>It used to return only the nearest one, and <see cref="ReadOutcome"/> gave up if
    /// that one did not validate. <b>That is not enough, and the file that proved it is the one
    /// this change came from:</b> its nearest signature is 12 bytes from the end and is rubbish
    /// (<c>A = -1</c>), while the real block sits at 135. Widening the window alone would still
    /// have thrown that match away. Enumerating is the other half.</para>
    /// </summary>
    private static IEnumerable<int> TrailerCandidates(byte[] data)
    {
        for (var slack = 0; slack <= MaxTrailingSlack; slack++)
        {
            var start = data.Length - OutcomeTrailerBytes - slack;
            if (start < 0) yield break;
            if (HasSignatureAt(data, start)) yield return start;
        }
    }

    /// <summary>
    /// Reads the match outcome from the end of the stream.
    ///
    /// <para>The last 32 bytes of a normally-finished recording are
    /// <c>[00 × 12][FF × 8][A][B][C]</c>, three uint32 where <b>A is the slot that
    /// LOST</b>, C is the number of humans, and <b>B is not understood</b>.</para>
    ///
    /// <para><b>A is measured, then predicted, then confirmed.</b> A is the loser across
    /// five games whose result was known independently: three skirmishes (two resigned,
    /// one won) and two real 1v1s between humans. The rival readings die on the same case
    /// — a game the recorder WON reports A = the opponent's slot, so A is neither the
    /// winner nor the recorder.</para>
    ///
    /// <para><b>B was read as "the slot that recorded the file" and that was WRONG. Never
    /// use it to identify anybody.</b> The evidence for it was two singleplayer files from
    /// the same human, where B pointed at him across different slots — but with one player
    /// and one machine, "the recorder" and "the one who ended the game" cannot be told
    /// apart. Three multiplayer matches captured from BOTH players settle it: the two
    /// copies of a match are byte-identical for the last 64 bytes, so B cannot name which
    /// machine wrote one, and in all six copies B equals the loser. The consequence was
    /// severe — see <see cref="LooksLikeThisMatch"/>.</para>
    ///
    /// <para>What fits all eight observations is <i>the slot that ENDED the game</i>: the
    /// human who destroyed the AI in the singleplayer files, the player who resigned in
    /// the multiplayer ones. That is a hypothesis, not a reading — nothing depends on it,
    /// and nothing should. Use <see cref="FindPlayerSlot"/> to find the local player.</para>
    ///
    /// <para><b>Two of seven recordings have no trailer at all</b> — games that ended
    /// abnormally. That is why this checks for the signature instead of assuming it, and
    /// why the enum exists: no trailer means no answer, not a draw that happens to be
    /// reported as one.</para>
    ///
    /// <para><b>And some carry it with a byte or two of slack after it</b>, which used to read as
    /// "no trailer" and cost the loser's reading of a match both players had recorded correctly.
    /// See <see cref="MaxTrailingSlack"/> — including why this is not the tolerant backwards
    /// search the format notes forbid.</para>
    ///
    /// <para>Confident requires everything to line up: the exact signature, an A that
    /// names a slot the header actually has, exactly two players, and <b>no AI among
    /// them</b>. Anything else is Ambiguous, which the caller must report as a draw:
    /// this feeds a rating, and an invented winner takes points from someone silently.</para>
    ///
    /// <para><b>The AI check is defence in depth, not the main gate.</b> Reporting
    /// already cannot include a skirmish — <c>TryReportMatchAsync</c> needs a lobby and
    /// two participants drawn from the room's members, and an AI is never a room member.
    /// But the replay is chosen as "newest file written after the match started", so a
    /// stray skirmish recording could reach this method, and a verdict derived from one
    /// would look exactly as trustworthy as a real one. Cheap to refuse, expensive to
    /// notice later.</para>
    ///
    /// <para>Note what this does NOT prevent: two real people agreeing on a result. That
    /// replay is genuine — two humans, a real loser — and belongs to rate-limiting and
    /// repeat-pairing checks on the backend, not here.</para>
    /// </summary>
    public static ReplayOutcome ReadOutcome(byte[] data, ReplayHeader? header)
    {
        var noSignature = new ReplayOutcome(ReplayOutcomeConfidence.Ambiguous, -1, -1, -1, false);
        if (data == null || header == null || data.Length < OutcomeTrailerBytes) return noSignature;

        // How many of the header's slots are people. The block's THIRD field equals this in
        // every 1v1 ever measured (48 of 48), which makes it a second, independent way to tell
        // this match's block from an accidental one in the command stream.
        //
        // It is a PREFERENCE and not a requirement, and a four-player recording is why: its
        // blocks read C = 1 with four humans, so "C == humans" is a property of the 1v1 and not
        // of the format. Requiring it would make that match unreadable.
        var humans = header.Players.Count(p => p.IsHuman);

        var first = -1;     // the nearest signature, whatever it turned out to say
        var strong = -1;    // nearest one whose loser AND head count describe this match
        var weak = -1;      // nearest one whose loser does, on its own

        // Every block that names a real slot, nearest-to-the-end FIRST. A match of more than two
        // players writes one per elimination — measured on a four-player game carrying two, at
        // 0 and 81 bytes out, naming two different slots — so this is the elimination sequence in
        // reverse. Diagnostic only: the DECISION is the first entry, which is what LoserSlot
        // already was, because a team game ends when the last member of a side falls.
        var eliminated = new System.Collections.Generic.List<int>();

        foreach (var start in TrailerCandidates(data))
        {
            if (first < 0) first = start;

            var a = unchecked((int)BitConverter.ToUInt32(data, start + 20));
            if (header.Players.All(p => p.Slot != a)) continue;

            if (!eliminated.Contains(a)) eliminated.Add(a);

            var c = unchecked((int)BitConverter.ToUInt32(data, start + 28));
            // Not a break, which it used to be: the walk continues to the end of the window so
            // the elimination list is complete even after the decision is settled. Both picks
            // are taken once, by the nearest candidate that qualifies.
            if (c == humans && strong < 0) strong = start;
            else if (weak < 0 && strong < 0) weak = start;
        }

        if (first < 0) return noSignature;

        // The head count is a PREFERENCE, never a refusal, and that asymmetry is deliberate.
        // The two fixtures this parser is tested against are real skirmishes whose block says
        // C = 1; the tests relabel their AI as human to exercise the 1v1 path, so demanding
        // C == humans would reject genuine files over a doctored header. Preferring it costs
        // nothing when there is one candidate and settles it when there are several — which is
        // the only case a 512-byte window introduces.
        var chosen = strong >= 0 ? strong : weak;
        if (chosen < 0)
        {
            // A signature was there and named nobody we recognise. Different from "the game
            // never wrote its ending", which is why SignaturePresent is a separate field.
            return new ReplayOutcome(
                ReplayOutcomeConfidence.Ambiguous, -1, -1,
                unchecked((int)BitConverter.ToUInt32(data, first + 24)), true, eliminated);
        }

        if (strong < 0)
        {
            DiagnosticLog.Write(
                "Replay: outcome block accepted on its loser slot alone — its head count " +
                $"({unchecked((int)BitConverter.ToUInt32(data, chosen + 28))}) disagrees with the " +
                $"header's {humans}.");
        }

        var loser = unchecked((int)BitConverter.ToUInt32(data, chosen + 20));
        var second = unchecked((int)BitConverter.ToUInt32(data, chosen + 24));

        // Past the signature, so the trailer exists whatever it turns out to say.
        var unknown = new ReplayOutcome(
            ReplayOutcomeConfidence.Ambiguous, -1, -1, second, true, eliminated, chosen);

        // Beyond a 1v1, "X lost" doesn't name a winner: the others may have lost too,
        // and nothing here says in what order. Those stay draws until the room state
        // can identify every player.
        //
        // The loser slot is still handed back on both this path and the AI one below —
        // it was read correctly and is worth having in a diagnostic bundle. What the
        // caller loses is permission to treat it as a result. In a team game it is only the
        // LAST casualty: MatchResultResolver.ResolveTeamResultsBySlot decides from every
        // resign record (ReadResignations) and uses this slot as a cross-check — and as the
        // fallback when a copy holds only one resignation.
        if (header.Players.Count != 2)
            return unknown with { LoserSlot = loser };

        // A skirmish is not a match, whoever the trailer says lost it.
        if (header.Players.Any(p => !p.IsHuman))
            return unknown with { LoserSlot = loser };

        var winner = header.Players.First(p => p.Slot != loser).Slot;
        return new ReplayOutcome(
            ReplayOutcomeConfidence.Confident, loser, winner, second, true, eliminated, chosen);
    }

    /// <summary>
    /// Turns an outcome into the host's score — <c>1.0</c> won, <c>0.0</c> lost — or
    /// <b>null</b> when the recording does not say.
    ///
    /// <para>Null is the answer for everything that is not a clean, confident 1v1 the host
    /// played in: an ambiguous outcome, a host whose slot is neither of the two named. The
    /// caller turns null into the 0.5 draw that reporting used before any of this existed,
    /// so the failure mode is "no worse than before" rather than a wrong winner.</para>
    ///
    /// <para><b><paramref name="hostSlot"/> must come from <see cref="FindPlayerSlot"/>,
    /// never from the trailer.</b> It was fed the trailer's B field, which in multiplayer
    /// is the loser — so this method could only ever return 0.0, and no host ever
    /// registered a win.</para>
    ///
    /// <para>Kept here, pure, rather than in the caller: <c>MultiplayerTab</c> is WPF and
    /// cannot be tested, and this is the one line where a mistake silently moves rating
    /// points between two real people.</para>
    /// </summary>
    public static double? HostResultFrom(ReplayOutcome? outcome, int hostSlot)
    {
        if (outcome == null || outcome.Confidence != ReplayOutcomeConfidence.Confident) return null;
        if (hostSlot < 0) return null;

        if (hostSlot == outcome.WinnerSlot) return 1.0;
        if (hostSlot == outcome.LoserSlot) return 0.0;

        // The host is not one of the two the trailer named. Either the wrong recording was
        // picked or the slots do not mean what we think; both are reasons to say nothing.
        return null;
    }

    private static uint GetUInt(IReadOnlyDictionary<string, object> dict, string key)
        => dict.TryGetValue(key, out var v) && v is uint u ? u : 0;

    private static string GetString(IReadOnlyDictionary<string, object> dict, string key)
        => dict.TryGetValue(key, out var v) && v is string s ? s : "";

    /// <summary>
    /// The executable version ("age3y.exe 6.0108.0321.0137") sits near the start as a
    /// plain UTF-16 run, before the dictionary proper. Read leniently — it is
    /// informational, and a miss must not cost the rest of the header.
    /// </summary>
    private static string ReadVersionString(byte[] data)
    {
        const int scanLimit = 512;
        var end = Math.Min(scanLimit, data.Length - 1);
        var sb = new StringBuilder();

        for (var i = 0; i < end - 1; i++)
        {
            if (data[i] < 32 || data[i] >= 127 || data[i + 1] != 0) continue;

            sb.Clear();
            var j = i;
            while (j < end - 1 && data[j] >= 32 && data[j] < 127 && data[j + 1] == 0)
            {
                sb.Append((char)data[j]);
                j += 2;
            }
            if (sb.Length >= 8 && sb.ToString().Contains(".exe", StringComparison.OrdinalIgnoreCase))
                return sb.ToString();
            i = j;
        }
        return "";
    }

    private static Dictionary<string, object> ReadDictionary(byte[] data)
    {
        var dict = new Dictionary<string, object>(StringComparer.Ordinal);

        // Start after the version run rather than at 0: the bytes before it are fixed
        // fields, and feeding them to the walker would just be noise.
        var pos = FindDictionaryStart(data);

        while (pos + 8 <= data.Length)
        {
            if (!TryReadString(data, ref pos, out var key)) break;
            if (key.Length == 0) break;

            if (pos + 4 > data.Length) break;
            var type = BitConverter.ToUInt32(data, pos);
            pos += 4;

            if (type == TypeString)
            {
                if (!TryReadString(data, ref pos, out var value)) break;
                dict.TryAdd(key, value);
            }
            else if (type == TypeInt)
            {
                if (pos + 4 > data.Length) break;
                dict.TryAdd(key, BitConverter.ToUInt32(data, pos));
                pos += 4;
            }
            else if (type == TypeFloat)
            {
                if (pos + 4 > data.Length) break;
                dict.TryAdd(key, BitConverter.ToSingle(data, pos));
                pos += 4;
            }
            else if (type == TypeBool)
            {
                if (pos + 1 > data.Length) break;
                dict.TryAdd(key, data[pos] != 0);
                pos += 1;
            }
            else
            {
                // Unknown tag, or the 0xFFFFFFFF terminator that closes the dictionary.
                // Either way the settings are over: keep what was read and stop rather
                // than resynchronise into the command stream and report nonsense.
                break;
            }
        }

        return dict;
    }

    /// <summary>
    /// Finds the first plausible <c>[len][key]</c> pair. The dictionary begins right
    /// after the version string, but its exact offset shifts with the version's
    /// length, so it is located rather than hardcoded.
    /// </summary>
    private static int FindDictionaryStart(byte[] data)
    {
        var limit = Math.Min(4096, data.Length - 8);
        for (var i = 0; i < limit; i++)
        {
            var len = BitConverter.ToUInt32(data, i);
            if (len is < 4 or > 64) continue;
            if (i + 4 + (int)len * 2 > data.Length) continue;

            var probe = i;
            if (!TryReadString(data, ref probe, out var candidate)) continue;
            // Every settings key in a real file starts with "game".
            if (candidate.StartsWith("game", StringComparison.Ordinal)) return i;
        }
        return 0;
    }

    private static bool TryReadString(byte[] data, ref int pos, out string value)
    {
        value = "";
        if (pos + 4 > data.Length) return false;

        var chars = BitConverter.ToUInt32(data, pos);
        if (chars > MaxStringChars) return false;

        var bytes = (int)chars * 2;
        if (pos + 4 + bytes > data.Length) return false;

        value = chars == 0 ? "" : Encoding.Unicode.GetString(data, pos + 4, bytes);
        pos += 4 + bytes;
        return true;
    }
}
