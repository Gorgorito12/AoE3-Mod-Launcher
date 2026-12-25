# Multiplayer rating (ELO) · La puntuación (ELO) del multijugador

> **La versión en español está más abajo, en este mismo documento.** ·
> *The Spanish version is further down, in this same document.*
>
> **Short link to share:** pin this page and link it whenever somebody asks why
> their match didn't count. · *Fija esta página en tu servidor de Discord y
> enlázala cuando alguien pregunte por qué su partida no sumó.*

---

## English

### The short version

- **There are two ladders: 1v1 and Teams** (2v2 and 3v3 share one). What happens in one never
  touches the other.
- **Everybody starts at 1500**, and the system starts out unsure of you. The less sure it is,
  the more each match moves you.
- **Your first matches place you**: 10 in 1v1, 5 in Teams. Until then your rating carries a
  **"?"**, you are not on the table yet, and **only you can see the number** — everybody else
  sees "In placement 3/10".
- **The table is ordered by rating**, highest first. Sixty days without a rated match take you off it
  until your next one; you keep your rating.
- **Competitive rooms on every mod count, the base game included, all on the same ladder**, and
  only with a recording that says who won. Keep **"Record Game"** ticked on the game's setup screen,
  every match.
- **Beating the same opponent over and over is worth less and less** (from the third win in a
  row). That is the anti-farm rule; the result card tells you when it applied.
- **In Teams you pick your side in the room**, and you have to play the same sides in the game.
- **If a cheater is banned, you get back the points you lost to them.** The launcher tells you
  once.
- **There are no resets.** One continuous ladder, no seasons. Not playing never lowers your
  rating.
- **Want the exact numbers?** [Technical details](#technical-details) has the formulas, every
  constant, a worked example, a calculator and the exact rules, at the end of the English half.

### Points and uncertainty

Your rating is two things: a number (your ELO) and how sure the system is about it.

- **The less sure it is, the bigger the swings.** A newcomer can move a hundred points or more in
  one match. Someone with fifty matches moves a handful. It is the same rule in both cases, not a
  cap that kicks in later.
- **Every match makes it surer.** That is why your swings shrink as you play.
- **Time without playing makes it less sure.** If you come back after months away, your first
  matches move you more than usual for a while, so you settle quickly wherever you are now.
- **Your rating never drops on its own.** Not playing only makes the next match move you more,
  in either direction.

How much a match moves you also depends on who you play: beating someone rated well above you
pays a lot, beating someone well below you pays little. And there are two safety rails: no single
match can move anyone more than 700 points, and nobody goes below 400.

**Only who won counts.** The length of the match, the score screen, the civilization, the map and
the mod never change the points.

**How many points, in practice.** Every figure here was computed with the server's own rating code.
First, what one match is worth against somebody of your own rating, as you play more:

| Your match | Against a settled player | Against somebody as new as you |
|---|---|---|
| 1st | ±236 | ±242 |
| 2nd | ±142 | ±187 |
| 3rd | ±101 | ±148 |
| 6th | ±55 | ±82 |
| 11th | ±31 | ±43 |
| 31st | ±13 | ±14 |
| 101st | ±7 | ±7 |

It is a 1v1 between players who play about one rated match a day, winning and losing in turns,
with no anti-farm discount. "Settled" means about 30 matches played.

Then, what the rating gap does. Both players are settled:

| Situation | You win | You lose |
|---|---|---|
| Heavy favourite (1700 vs 1300) | +2 | −23 |
| Favourite (1600 vs 1400) | +6 | −19 |
| Same rating | +13 | −13 |
| Underdog (1400 vs 1600) | +19 | −6 |
| Clear underdog (1300 vs 1700) | +23 | −2 |
| Same rating, against a newcomer | +7 | −7 |
| Same rating, back after 6 months away | +36 | −36 |
| Same rating, back after a year away | +56 | −56 |

[Points by rating gap](#points-by-rating-gap) has the full table, and the formulas behind every row
are in [Technical details](#technical-details).

Three things that surprise people and are correct:

- **Your first matches move enormously, on purpose.** A newcomer starts with the widest
  uncertainty there is, and each match narrows it. By ten matches the swings are around ±30; by
  thirty, around ±13.
- **Beating the favourite pays about ten times more** than winning what was expected of you. A
  1700 who beats a 1300 gains 2; losing that same match costs 23.
- **It is not zero-sum.** In the same match one player can gain 7 points while the other loses
  236: a settled player against a newcomer. Each side moves by how sure the system is about
  *their* level, not by what happened to the other.

**Why it sometimes only moves a few points.** The system stores how sure it is about your rating
(the *RD*, see [Technical details](#technical-details)). Playing about once a day, it settles
around 50 after a hundred matches and never quite reaches its floor of 45, because every day away
adds a little uncertainty back. That is why a veteran's match moves single digits and a returning
player's moves dozens: the same rule, not a cap that kicks in later.

**Win probability.** Once you are inside a competitive room, the launcher shows each side's chance
of winning; the list of rooms does not. The **server** works it out from both sides' ratings and how
sure it is about each, and the launcher only displays it. It is a guide, not a promise: two settled
players 100 points apart are 63 % against 37 %, 400 points apart 90 % against 10 %. It is **not shown
while anybody in the room is still in placement or keeps their rating private**: the percentage
would give away a number that is not shown.

### Placement

Your first **10 rated matches in 1v1** (or **5 in Teams**) are placement matches.

- During placement **only you see your rating**, with a **"?"** (for example **1580?**), and your
  profile shows how many matches you have left.
- **Everybody else sees "In placement 3/10"** instead of your number: in rooms, the players list,
  the Ranking, the History and the result card. A number from three matches says very little,
  and nobody should be judged on it. The moment you finish, your number shows for everyone, on
  your old matches too.
- You are **not on the table yet**. Your rank badge is **Nomad** until your first rated match on
  that ladder and **Discovery** from then until you finish. The ranking lists players in placement
  separately, at the bottom.
- The matches count exactly like any other: they move your rating, they count for streaks and the
  anti-farm rule applies to them too.
- When you finish, the result card tells you **which place you entered the table at**.

### The table and inactive players

- **The table is ordered by rating**, highest first. The number you see beside a name is the
  number that decides the order.
- **Rank badges** (the shield on the edge of a player's picture) depend on your rating: each age is
  a fixed range of ELO. The mark inside the shield is the age's (I to V, a star for Sovereign), not
  your place, which is written beside it. See [Your rank badges](#your-rank-badges).
- **Sixty days without a rated match** take you **off the public table**: no place and no
  badge until your next rated match, which puts you straight back. You keep your rating and you
  still see it; the Ranking tab tells you so, and the table says how many players are hidden.
- **Before a competitive match the room says what is at stake**: "If you win +22 · If you lose −5",
  computed by the same function that rates the match, so the result card shows the same figure
  (a long match can move it by a point). When the win would be reduced by anti-farm, an amber line
  says so. While another player is being placed or keeps their rating private, the figures are not
  shown: they would give that number away.
- **After the match the result card says why**: "+6: you were the favourite (72%)", "you won
  without being the favourite", "an even match". The percentage is the server's, from when it
  rated the match.
- **"23 points to Imperial"**: once you are on the table, **Your position** and your profile say how
  far you are from the next badge, with a bar of how far you are through your current one.
- Beside each rating the table shows that player's **peak**: the highest rating they have reached
  on that ladder since finishing placement. Your own record (wins, losses and win percentage) is
  on your **Profile**, not in the table.
- **The win percentage only appears from 5 decided matches onwards.** With fewer it would not be
  a rate: a 0 % off a single loss says nothing about anybody. The decided count is always shown.
- The ranking lives in the **Ranking** tab. On the **Rooms** tab, **Community activity** shows the
  top five once you press **Show**, with a **See all** link.

### Your rank badges

You have **one badge per ladder**, and each comes from your rating on that ladder:

| Badge | Mark | ELO |
| --- | --- | --- |
| **Sovereign** | ★ | 1800 or more |
| **Imperial** | V | 1600–1799 |
| **Industrial** | IV | 1400–1599 |
| **Fortress** | III | 1200–1399 |
| **Colonial** | II | below 1200 |
| **Discovery** | I | in placement |
| **Nomad** | none | no rated match yet |

Your badge only moves when your rating does, never because somebody else passed you. Several
players can be Sovereign, and sometimes nobody is.

- **The 1v1 badge is one shield; the Teams badge is two shields** of the same age.
- **A badge carries its age's mark, never your place.** Where the place matters it is written
  beside the badge (the Ranking table, the podium), and holding the pointer over any badge says it.
- **Inside a room, the room decides**: a 1v1 room shows everybody's 1v1 badge, and a 2v2 or 3v3
  room everybody's Teams badge.
- **Everywhere else you choose**: in the chat, the players list, your account and casual
  rooms. On your **Profile**, press **Customize** and, under **Badge next to your name**, pick
  **Highest** (the default), **1v1** or **Teams**. *Highest* shows whichever badge has the higher
  age; if both are the same age, the 1v1 one. **Teams** unlocks once you have played a team match.
- **The rating beside a badge belongs to that ladder**: next to a Teams badge you see your team
  rating.
- **How ranks work**, in your account menu, explains every age, with a 1v1 tab and a Teams tab.

### Teams

2v2 and 3v3 score on the **Teams** ladder, which is separate from 1v1.

- **You choose your side in the room.** Each player picks **1** or **2**; the host can move
  anybody. Players who haven't picked wait in a **No team** box.
- **A competitive team room only starts when it is complete**: every seat taken, everyone on a
  team, and the same number on both sides. If not, the **Start** button stays locked and says why.
- **Play the same sides in the game.** Teams are set inside Age of Empires III too. If the sides
  the game recorded don't match the room's, **the match doesn't count**, and the result card says
  which sides the game had.
- **Everyone's change comes from the two teams' averages.** Your own certainty decides how much
  you move: a player still placing moves more than a teammate with a hundred matches.
- **It needs the other side's confirmation.** A team match is rated when someone on the other
  team also reads the recording and both readings agree. Nothing for you to do — one of them
  closing the game is enough. Until then it shows as pending.

### Streaks

- From **3 wins in a row** a 🔥 appears beside your name in the table, with the number.
- A streak **ends when you lose**, or after **14 days without a rated match**.
- Your **longest win streak** and your **longest losing streak** are kept on your profile.

### Anti-farm

Beating the same opponent again and again is worth less and less. It stops two accounts from
feeding each other points, and it costs nothing to normal players, who change opponents.

- **The 1st and 2nd win in a row** over the same opponent count in full.
- **From the 3rd** each one is worth a little less: 90 %, 80 %, 70 %… down to **20 %** from the
  10th win in a row.
- **It goes back to normal** the moment the other player wins one, and it recovers a step for
  every full day the two of you go without playing each other.
- **Both players are affected**: the winner gains less and the loser also loses less.
- **In Teams** it applies only when the **exact same line-up** plays again (the same players on
  each side).
- It applies **during placement too**, and **never in tournaments**.
- **You see it before and after.** In the room, an amber line under what is at stake says how much
  the win or the loss would be reduced. Afterwards, the result card and your History show the
  percentage that applied (for example "+5 · 40%").

### Tick "Record Game". Every match.

The result is read from the game's own recording. With no recording nobody knows who won: not the
launcher, not the server.

- **In a competitive room the launcher ticks "Record Game" for the host** before the game opens.
  The host's box is the one that counts, for every player. **Leave it ticked.**
- **If the launcher could not tick it, or your last match left no recording, it tells you** before
  the countdown. Then tick it yourself on the game's setup screen.
- **Each player's PC writes its own recording.** If none of them survives, the result is lost for
  everybody. If one does, the match can still be saved: see
  [If your opponent recorded and you didn't](#if-your-opponent-recorded-and-you-didnt).
- **Leave the match to the main menu before closing AoE3.** Closing the game in the middle can cut
  the recording before its ending, which is the part that says who lost.

The launcher deletes old automatic recordings and keeps the 10 most recent; any you renamed are
never touched.

### Matches that don't count

The server decides whether a match counts and **says why**; the launcher shows that reason on the
end-of-match card and, in fewer words, in your History. In every case **the match stays in your
history**: only the rating change doesn't happen.

| What you see | What happened | What to do |
|---|---|---|
| "This room wasn't a competitive one" | The room was created without ticking **Competitive room** | Tick the box when you create the room |
| "Only 1v1, 2v2 and 3v3 with equal sides count towards the rating" | A free-for-all, or uneven teams | Play one of those three formats |
| "The in-game teams didn't match the room's" | The sides played weren't the ones chosen in the room | Pick the same sides in the game as in the room |
| "The result is in, but the team ladder also needs a reading from the other side" | A team match your side has reported | Nothing. It counts when the other side confirms |
| "The match was not recorded" | No recording of that match turned up | Leave "Record Game" ticked |
| "This match WAS recorded, but the game closed before it finished writing the ending" | The recording has no ending | **Leave the match to the main menu before closing AoE3** |
| "The recording of this match could not be read" | The file was cut short or damaged | The same |
| "The recording does not say who won" | It can be read, but names no loser | The same |
| "Your recording has not been read yet" | Your AoE3 is still open | Close the game: it is read then, and the match can still count |
| "Recordings were found, but none of them has you among its players" | Your AoE3 profile name isn't the one you play under | Check your profile name |
| "Your AoE3 profile name could not be read" | The launcher could not find you in the recording | Open AoE3 once and check your profile |
| "The room was already gone when the match ended" | There was no player list to check the recording against | Stay in the room until the match ends |
| "Someone in this report was not in the room when the game started" | Somebody joined after it began | Have everyone in the room before starting |
| "This match was reported without a room" | Nobody can check who played | Play from a room |
| "The times reported for this match don't add up" | It ran under 3 minutes, or the clocks disagree | Nothing, other than playing real games |
| "This recording had already been reported" | That match had already been counted | Nothing |
| "This match didn't count for ELO (new account and a very short match)" | An account under 7 days old, a match under 10 minutes, and both players on the same network | Nothing. Real games count normally |
| "The loser's game crashed… this match was voided automatically" | Windows recorded the fault | Nothing. Forgiven once a day per player |
| "A later reading of the same game said the opposite" | The server had worked the result out from one player's recording, and another contradicted it | Nothing. It counts for neither |

Two more only appear on old matches: "This mod wasn't on the ladder when the match was played" (only
Wars of Liberty was rated until October 2026) and "This match's result arrived after its rating
season had ended" (from when the server still had seasons).

### Walking out of a competitive match

In a **1v1** competitive room, after the match has been going **five minutes** (counted from
when the host pressed Start), leaving and not coming back counts as a **loss**.

- **Leaving means dropping the connection**: leaving the room, or **quitting** the launcher.
  **Hiding it to the tray with the ✕ is not leaving.** If the launcher closes on its own,
  reopening it picks the match back up.
- **Closing only the game is not leaving either.** What decides then is your opponent's recording,
  which names the loser.
- **If you both drop, nobody wins.**
- **A recording that names a winner always wins** over this rule.
- It does not apply to team rooms.

### If the game crashes

When the game really crashes, Windows records it, and the launcher checks it. If the player who
crashed was losing, the match is **voided**: nobody gains or loses points. This is forgiven
**once a day per player**; from the second crash in 24 hours it counts as a loss again. Closing
the game from Task Manager is not a crash. Tournament matches are never voided.

### A match can be rated later

The result is saved straight away and the recording is read in the background. A match showing
"no result" is **not closed**: if a reading turns up afterwards — yours when you close the game,
or your opponent's — it is rated all the same, even after the room is gone. You get a
notification when that happens.

### If your opponent recorded and you didn't

When a match ends, the player who isn't the host also sends their own reading of the recording,
automatically. If the match had been stored without a winner and the other player's recording
names one, that reading decides it. To stop invented results: **you can always concede your own
defeat; your recording only gives you a win when it matches the match already stored.**

### Points given back

If a player is **banned for cheating**, everyone who lost rated matches to them **gets those
points back**.

- You get **one notification**, and a notice at the top of your profile until you close it.
- If you lost several matches to them, it is all **added up in one notice** per ladder.
- **The banned player is never named.**

### No resets

There is **one continuous ladder**. There are no seasons and no date on which everybody starts
again. Your rating, your place and your record carry on for as long as you play.

When this system arrived, in October 2026, every rated match already played was recalculated with
these rules, so your rating and your placement already reflect them.
[How the rules have changed](#how-the-rules-have-changed) lists every change since, with its date.

### Tournaments

A tournament game rates like any other competitive game, **always at full value**: the anti-farm
rule never applies there, because the bracket decides who plays whom. A walkover or a
disqualification moves nobody's rating. A team tournament match needs the other side's
confirmation, like any team match, and **the bracket waits for it too**: the winners move on only
once a player of the losing team has confirmed the result from their own launcher, so keep the
launcher open when the game ends. In a tournament room each team is seated on its own side and
the sides cannot be changed; pick the same sides in the game. A game played with other sides, or
by anybody other than the two registered line-ups, neither counts nor moves the bracket.

**Performance.** Once your run is over, your entry shows the level you played at ("Perf. 1712"):
the rating at which your results are exactly what was expected against your rivals' ratings at the
time. Only games played and rated count (never a walkover, a disqualification or an organiser's
decision), and it needs two of them. A perfect run is capped at your rivals' average + 400 and
shown as "1986+". The tooltip names your best win. While a rival you played is still being placed,
or keeps their rating private, it is not shown: it would give their number away.
[Tournament performance, exactly](#tournament-performance-exactly) has the maths.

Everything else about tournaments (entering, seeds, the bracket, playing your match, organising
one) is in [TOURNAMENTS.md](TOURNAMENTS.md).

### Monthly highlights

There are seven:

- who climbed the most (with the ladder; only players with at least 5 rated matches that month
  after finishing placement);
- who won the most rated matches (a tie goes to whoever played fewer);
- who played the most rated matches;
- the best streak of the month;
- the best win rate (only players with at least 10 rated matches that month);
- the biggest upset: the win against the side with the most rating above;
- the civilization of the month (the most picked one, at least 3 times).

On the **Ranking** tab, **Highlights** (beside 1v1 and Teams) shows all seven in depth: the top
five of each, with how much they climbed, how many they won, and so on. The climb and the streak
can be seen for 1v1 or for Teams.

On the **Rooms** tab, the **Community activity** line shows three of them (who climbed the
most, who played the most and the best streak) beside the community's own figures (matches,
players, the most played map), as many as fit your window. **See November** shows last month's
instead.

Players still in placement don't count for the climb, and a match where someone was still in
placement is not an upset. On the 1st, the previous month's climb, most matches and best streak
are also posted to Discord.

### Where you see your rating

- On **your account**, top right.
- On your **Profile**: the header has your badge, your place and how far the next badge is. Under it,
  the **ELO** card, with a 1v1 / Teams switch, has your rating's curve, your peak and low, your
  record and your streaks. **Rivals** says how you do against each opponent.
- In the **rooms list**, next to the host, and in a room's **player list**.
- In the **Players** panel beside the chat, and in the **Ranking** tab.
- On the **result card** when a match ends, and in your profile's **History**.

### Keeping your rating private

In **Settings › Games**, turn off **Show my rating to other players**.

- **You leave the public ranking**, and everybody else sees **"Hidden"** instead of your number and
  no badge. You still see your own.
- **It changes nothing else.** Your matches rate the same, and your record and your history stay
  public.
- **A room you are in shows no chance of winning and no points at stake to the others**: from those
  figures anybody could work your rating out.
- Turn it on again whenever you like. You come back with the rating you have then.

### FAQ

**Why does my rating have a "?"?**
You are still placing: 10 rated matches in 1v1, 5 in Teams. It goes once you finish.

**Why do I see "In placement 3/10" instead of another player's rating?**
That player is still placing, and a placing rating is shown only to its owner. You see their
number once they finish. For the same reason a room shows no win probability while anybody in it
is placing.

**And why "Hidden"?**
That player keeps their rating private. See [Keeping your rating private](#keeping-your-rating-private).

**I won and only got a few points. Why?**
Either your opponent was rated well below you, or you have many matches and the system is already
sure of you, or the anti-farm rule applied (the card says so, with the percentage).

**My opponent lost a lot more than I won. Is that a mistake?**
No. Each player moves by their own uncertainty. See
[Rounding, and why it is not zero-sum](#rounding-and-why-it-is-not-zero-sum).

**The card says +6 and my rating went up 7. Why?**
Your rating is stored with decimals, and each figure is rounded on its own. 1500.4 + 6.2 = 1506.6:
you read 1500, +6 and 1507.

**Does winning fast, or with a weak civilization, pay more?**
No. Only who won, both ratings and how sure the system is about each.

**Is it better to play strong rivals or weak ones?**
Neither gives points away. The points already include how likely you were to win, so on average you
stay where you are if you play at your level, whoever you face. Close matches are the ones that teach
the system most about you.

**I haven't played in months. Did I lose points?**
No. Your rating never drops on its own. Your next matches just move you more than usual for a
while.

**Why am I not on the table any more?**
Sixty days without a rated match, or you turned off **Show my rating to other players**. You keep your
rating; in the first case, one rated match puts you back.

**I played a whole match and got nothing.**
The end-of-match card and your History say why. Most often: the room wasn't competitive, or
there is no recording.

**What about draws?**
There are none. A match whose result couldn't be read is **not a draw**; it simply moves nobody's
rating.

**Can I report the same match twice?**
No. The server recognises the recording and the match; the second attempt doesn't count.

**Is my recording uploaded anywhere?**
**From a competitive room, yes.** The result is read on your own PC, and the launcher of whoever
reports the match (the host) also uploads the recording. Any signed-in player can download it, and
it is deleted after a year. It holds every player's in-game name, civilization and orders; not your
Discord account or your address. Recordings of casual rooms never leave your PC. To stop uploading
yours, turn off **Settings › Games › Upload my competitive recordings**: that covers the matches
you report; in the others, the host's setting decides. All of it is in
[PRIVACY.md](../PRIVACY.md).

**My profile counts more "decided" matches than "rated" ones. Why?**
They count different things. **Rated** matches are the ones that moved your rating. **Decided**
matches are every match where a winner is known, including ones that didn't count for some other
reason (a casual room, an older match of a mod that wasn't on the ladder yet). Decided is always
equal or higher.

### Technical details

Everything in this section comes from the server's own rating code, which is public
([Where the code is](#where-the-code-is)), and every number in this document was computed with that
same code. If a constant changes there, this section changes with it.

#### The engine

**Glicko-2** (Mark Glickman, 2013), run the way Lichess runs it: each match is its own update, and the
time between matches is a fraction of a rating period. On each ladder you have three values:

- **rating**: the number you see;
- **RD** (rating deviation): how unsure the system is about your rating; smaller means surer. Your
  real level is within about 2 RD of your rating 95 % of the time;
- **volatility** (σ): how erratic your results have been.

| Constant | Value | What it does |
|---|---|---|
| Starting rating | `1500` | What a player with no rated match is worth |
| Starting RD | `500` | The widest uncertainty there is |
| Starting volatility | `0.09` | |
| τ (system constant) | `0.75` | How fast volatility is allowed to change |
| RD range | `45` – `500` | Clamped after every match |
| Volatility cap | `0.1` | |
| Uncertainty regrowth | `0.21436` rating periods per day | How fast RD grows while you don't play |
| Rating floor | `400` | Nobody goes below it |
| Maximum change in one match | `±700` | |
| Scale | `173.7178` | Turns ELO points into Glicko-2 units (400 / ln 10) |

1v1 and Teams each keep their own three values; they never mix. Every mod shares the same two
ladders.

**RD grows with time, not with matches.** Just before a match, your RD is grown by the time since
your last rated match on that ladder:

```
φ  = RD / 173.7178
t  = 0.21436 × days since your last rated match on this ladder
φ* = √(φ² + t·σ²)              then back to the RD scale, clamped to 45–500
```

The days are not rounded: three hours are 0.125. After the match there is no extra growth
(Glickman's step 6 is skipped), so the RD the server stores is exactly the one your next match
starts from.

#### One match, step by step

Ratings are moved onto the Glicko-2 scale, the update is Glickman's, and the result is moved back:

```
μ    = (rating − 1500) / 173.7178          φ = RD / 173.7178   (RD after the time growth above)

g(φ) = 1 / √(1 + 3·φ² / π²)
E    = 1 / (1 + exp(−g(φ_opp) · (μ − μ_opp)))       your expected score
v    = 1 / (g(φ_opp)² · E · (1 − E))
Δ    = v · g(φ_opp) · (s − E)                       s = 1 if you won, 0 if you lost
σ′   = new volatility (next section), at most 0.1
φ′   = 1 / √(1/φ² + 1/v)
μ′   = μ + φ′² · g(φ_opp) · (s − E)

raw new rating = 1500 + 173.7178 · μ′
new RD         = 173.7178 · φ′               clamped to 45–500
```

Then three limits, always in this order:

```
change = (raw new rating − old rating) × anti-farm factor
change = clamp(change, −700, +700)
final  = max(400, old rating + change)
```

- `s − E` is the surprise: how far the result was from what was expected of you.
- `φ′²` is the step size, and it comes almost only from **your own** uncertainty. That is why the same
  surprise moves a newcomer 236 points and a veteran 7.
- φ′ uses your volatility from **before** the match. The new one, σ′, only shows in how fast your RD
  grows until the next.
- The anti-farm factor scales the rating change only: your RD and volatility update in full.
- The cap is not theoretical: a brand-new player who beats a settled 2400 would gain far more than
  700 on the raw formula, and gets +700.

#### The new volatility

Glickman's step 5. Look for the `x` at which this function is 0:

```
a    = ln(σ²)
f(x) = eˣ · (Δ² − φ² − v − eˣ) / (2 · (φ² + v + eˣ)²)  −  (x − a) / τ²
```

The two starting points:

```
A = a
B = ln(Δ² − φ² − v)                       if Δ² > φ² + v   (a result bigger than expected)
B = a − k·τ, with the first k = 1, 2, 3… for which f(B) ≥ 0      otherwise
```

Then the Illinois algorithm, until A and B are closer than 0.000001:

```
C = A + (A − B) · f(A) / (f(B) − f(A))
if f(C) · f(B) ≤ 0:   A = B, f(A) = f(B)        otherwise:   f(A) = f(A) / 2
B = C, f(B) = f(C)
```

The answer is `σ′ = min(0.1, e^(A/2))`. In practice volatility hardly moves: between two settled
players one match changes it in the fifth decimal, and the cap of 0.1 is very close to the starting
0.09. What moves your points is the RD.

#### A worked example

You are at **1500** with an RD of **68** and last played three days ago. Your opponent is at **1600**
with an RD of **80**, already grown. Both volatilities are 0.09.

| Step | Value |
|---|---|
| Your RD today, φ* = √(0.3914² + 0.21436·3·0.09²) | 0.39804, an RD of **69.15** |
| μ (you) and μ (opponent) | 0 and 0.57565 |
| φ (opponent) = 80 / 173.7178 | 0.46052 |
| g(φ_opp) | 0.96925 |
| E, your expected score | 0.36402 |
| v | 4.59791 |
| φ′, your RD after the match | 0.39135, an RD of **67.98** |

| | You win (s = 1) | You lose (s = 0) |
|---|---|---|
| s − E | +0.63598 | −0.36402 |
| Δ | 2.83424 | −1.62227 |
| σ′ | 0.090015 | 0.089990 |
| Change = 173.7178 · φ′² · g · (s − E) | **+16.40** | **−9.39** |
| Your rating | 1516.4, shown as **1516** | 1490.6, shown as **1491** |
| Your opponent, by their own numbers | −21.90 | +12.48 |

The room showed **37 %** for you, not 36.4 %: see [Win probability](#win-probability). If it had been
your 4th win in a row over that opponent, both changes would be multiplied by 0.8: +13.1 for you,
−17.5 for them.

#### Points by rating gap

What you win / what you lose against a **settled** opponent (RD 68), by your own RD and how far above
or below them you are:

| Your RD | 400 below | 200 below | Equal | 200 above | 400 above |
|---|---|---|---|---|---|
| 50 (very settled) | +13 / −1 | +10 / −3 | +7 / −7 | +3 / −10 | +1 / −13 |
| 68 (settled) | +23 / −2 | +19 / −6 | +13 / −13 | +6 / −19 | +2 / −23 |
| 100 | +50 / −5 | +40 / −13 | +26 / −26 | +13 / −40 | +5 / −50 |
| 150 | +108 / −11 | +84 / −27 | +54 / −54 | +27 / −84 | +11 / −108 |
| 250 | +272 / −29 | +194 / −63 | +118 / −118 | +63 / −194 | +29 / −272 |
| 500 (first match) | +700 / −80 | +431 / −140 | +236 / −236 | +140 / −431 | +80 / −700 |

#### How fast the uncertainty moves

**It falls as you play.** One match a day against settled opponents of your rating:

| Before your match | 1st | 2nd | 3rd | 6th | 11th | 21st | 31st | 51st | 101st |
|---|---|---|---|---|---|---|---|---|---|
| RD | 500 | 290 | 225 | 152 | 111 | 81 | 68 | 58 | 52 |

**It grows while you don't.** From an RD of 68:

| Days away | 0 | 30 | 90 | 180 | 365 | 730 |
|---|---|---|---|---|---|---|
| RD | 68 | 79 | 97 | 119 | 154 | 207 |
| Next match against an equal | ±13 | ±17 | ±25 | ±36 | ±56 | ±90 |

**Where it settles depends on how often you play.** In the long run, against
settled equals and with the starting volatility:

| You play | RD before each match | Each match |
|---|---|---|
| 5 a day | 45 (the floor) | ±6 |
| 1 a day | 51 | ±7 |
| 1 a week | 84 | ±19 |
| 1 a month | 122 | ±37 |

So whoever plays once a month swings five times more than whoever plays every day, and neither has an
edge: both win and lose by the same step.

#### A calculator in Python

It gives the same numbers as the server: it was compared with the server's code over 20,000 random
matches (1v1 and teams, with the anti-farm rule, the cap and the floor), and the largest difference
was 0.000000000002. Save it as `elo.py` and run `python elo.py`.

```python
from math import exp, log, pi, sqrt

SCALE, TAU = 173.7178, 0.75

def g(phi):
    return 1 / sqrt(1 + 3 * phi**2 / pi**2)

def grow(rd, vol, days):
    """RD after `days` without a rated match on that ladder."""
    phi = sqrt((rd / SCALE)**2 + 0.21436 * days * vol**2)
    return min(500, max(45, phi * SCALE))

def new_volatility(phi, vol, v, delta):
    a = log(vol**2)
    def f(x):
        e = exp(x)
        return (e * (delta**2 - phi**2 - v - e) / (2 * (phi**2 + v + e)**2)
                - (x - a) / TAU**2)
    A = a
    if delta**2 > phi**2 + v:
        B = log(delta**2 - phi**2 - v)
    else:
        k = 1
        while f(a - k * TAU) < 0:
            k += 1
        B = a - k * TAU
    fA, fB = f(A), f(B)
    while abs(B - A) > 1e-6:
        C = A + (A - B) * fA / (fB - fA)
        fC = f(C)
        if fC * fB <= 0:
            A, fA = B, fB
        else:
            fA /= 2
        B, fB = C, fC
    return min(0.1, exp(A / 2))

def rate(me, mates, rivals, won, factor=1.0):
    """Each player is (rating, RD, volatility), with the RD already grown.
    mates: your teammates, [] in a 1v1. Returns your new three values."""
    rating, rd, vol = me
    mean = lambda side: sum(p[0] for p in side) / len(side)
    phi = rd / SCALE
    phi_opp = sqrt(sum(p[1]**2 for p in rivals) / len(rivals)) / SCALE
    gap = (mean([me] + mates) - mean(rivals)) / SCALE
    E = 1 / (1 + exp(-g(phi_opp) * gap))
    v = 1 / (g(phi_opp)**2 * E * (1 - E))
    surprise = g(phi_opp) * (won - E)
    vol2 = new_volatility(phi, vol, v, v * surprise)
    phi2 = 1 / sqrt(1 / phi**2 + 1 / v)
    change = phi2**2 * surprise * SCALE * factor
    change = min(700, max(-700, change))
    return max(400, rating + change), min(500, max(45, phi2 * SCALE)), vol2

if __name__ == "__main__":
    # You: 1500, RD 68, three days without playing. Your rival: 1600, RD 80.
    me = (1500, grow(68, 0.09, 3), 0.09)
    rival = (1600, 80, 0.09)
    for won in (1, 0):
        r, rd, vol = rate(me, [], [rival], won)
        print("win " if won else "loss", round(r - me[0], 2), round(rd, 2), round(vol, 6))
```

It prints the worked example:

```
win  16.4 67.98 0.090015
loss -9.39 67.98 0.08999
```

You know your rating and you can work your RD out with `grow` and the tables above; the launcher does
not show it.

#### Win probability

The server sends each side's chance; the launcher only displays it.

```
P(A wins) = 1 / (1 + exp(−g(√(φA² + φB²)) · (μA − μB)))
```

`μA` and `μB` are each side's mean rating, `φA` and `φB` each side's combined RD (see
[Teams, exactly](#teams-exactly)). The result is rounded to a whole percent and kept between 1 %
and 99 %.

**It is not the E that shares out the points.** P uses the uncertainty of **both** sides; your E uses
only your opponent's, which is how Glicko-2 rates a match. Between settled players they are nearly the
same; with newcomers they are not:

| Match | Chance shown | E of the favourite | E of the other |
|---|---|---|---|
| 1600 vs 1500, both settled (RD 68) | 63 % | 63.7 % | 36.3 % |
| 1700 vs 1500, both settled | 75 % | 75.5 % | 24.5 % |
| 1900 vs 1500, both settled | 90 % | 90.5 % | 9.5 % |
| 1600 vs 1500, both new (RD 500) | 56 % | 57.6 % | 42.4 % |
| 1900 vs 1500, both new | 72 % | 77.3 % | 22.7 % |
| Settled 1600 vs new 1500 | 58 % | 57.6 % | 36.3 % |

In the last row the two E's add up to 94 %: each player looks at the other through a different
uncertainty.

When any other player in the room is still in placement on the room's ladder, or keeps their rating
private, the server sends no figure at all, only the reason: it is computed from ratings that are not
shown, so showing it would reveal them.

#### Rounding, and why it is not zero-sum

- **The server keeps every decimal**, of the rating, the RD and the volatility. Only the screen rounds.
- The launcher rounds each figure on its own: the rating before, the rating after and the change. That
  is why 1500 +6 can read 1507.
- **Your badge is judged on the rounded number**: 1599.6 reads 1600 and is Imperial.
- **A match only adds up to zero when both players have the same RD.** Points are not taken from one
  player and given to the other: each rating is corrected by itself. The table's average is not fixed
  at 1500 either.

#### Teams, exactly

2v2 and 3v3 share the Teams ladder, and a team match is rated side against side:

- your **expected score** comes from **your side's mean rating** against **the other side's mean
  rating**, so teammates face the same odds;
- the other side's uncertainty is the **root mean square** of its RDs, `√(mean of RD²)`: not the
  plain mean, which under-weights one newcomer among veterans, and not `√(ΣRD²)/n`, which shrinks
  with team size and would read differently in a 2v2 and a 3v3 on the same ladder;
- **how far you move** comes from your **own** RD and volatility.

A 2v2 in which side A wins:

| Player | Before | RD | Change |
|---|---|---|---|
| A, newcomer | 1500 | 500 | +236 |
| A, veteran | 1600 | 68 | +13 |
| B, veteran | 1550 | 68 | −9 |
| B, veteran | 1550 | 68 | −9 |

Both A players won the same match and move the same way, but the newcomer moves nearly twenty times
more. The B players lose less than a usual settled loss (−13) because side A's combined RD is large,
√((500² + 68²) / 2) ≈ 357: the system cannot be sure how strong side A really was.

**Evidence.** A team match is rated only when, besides the side that reported it, at least one
player of the **other** side has sent a reading that agrees, from the same game (the same recording
fingerprint). Three readings from the winning side are one claim made three times; one from the
losing side is what makes it believable. The sides in the recording must also be the ones frozen
in the room when the host pressed Start, or the match is stored as a teams mismatch.

#### Anti-farm, exactly

| Wins in a row by the same side over the same opponent | Factor |
|---|---|
| 1st, 2nd | 100 % |
| 3rd | 90 % |
| 4th | 80 % |
| 5th | 70 % |
| 6th | 60 % |
| 7th | 50 % |
| 8th | 40 % |
| 9th | 30 % |
| 10th and later | 20 % |

- "The same opponent" means the same **matchup**: the same ladder and exactly the same players on
  each side, in any order.
- The run drops **one step for every full 24 hours** the two go without playing each other (never
  below the 1st), and starts again the moment the other side wins one.
- **Both sides** are scaled by the same factor. Between two settled, equal players: at 100 % the
  winner gets +12.6 and the loser −12.6; at 40 %, +5 and −5.
- Only the rating change is scaled; the RD still drops as after any match.
- Tournament games are invisible to it: they never count towards a run, never break one, and are
  always at 100 %.

#### Ranking, placement and badges, exactly

- **Placement:** you enter a ladder's table after **10 rated matches in 1v1** or **5 in Teams**.
  Your rating moves from the very first one; placement only decides whether you are *shown* in
  the table.
- **Who sees a placing rating:** with fewer than 10 matches (1v1) or 5 (Teams) on a ladder, the
  server sends that ladder's rating and RD **only to their owner**, and leaves them out of
  everything other players receive: room lists, the players list, room updates, someone else's
  profile, match lists and result cards, which carry "in placement" and the count instead. It is
  decided by the player's state **now**, so a finished player's old matches show their number again.
  With no rated match at all the starting 1500 is hidden too: others see "In placement 0/10".
- **A private rating** is left out the same way, for as long as the player keeps it private.
- **Order:** by rating, highest first.
- **Inactive:** more than **60 days** since your last rated match on that ladder. You leave the
  public table and come back with your next rated match. It is not a penalty: you keep your rating.
- **Badges** come from your **rating**, rounded as you see it: **Sovereign** from 1800,
  **Imperial** from 1600, **Industrial** from 1400, **Fortress** from 1200, **Colonial** below
  that. The cuts are the same on both ladders. **Discovery** means "in placement" and **Nomad** "no
  rated match on this ladder yet".
- **Medals that ask for a rating:** Industrial (1400), Imperial (1600) and Sovereign (1800), in 1v1
  and in Teams, and Grandmaster (1900 in 1v1). You earn one by **winning** a rated match that leaves
  you at that rating or above, from the one that ends your placement on. The medal belongs to the mod
  you played it with, and you keep it if you drop later.
- **Streaks:** wins in a row on one ladder, broken by a loss or by more than **14 days** between
  two rated matches. The 🔥 shows from 3.
- **Win percentage:** wins ÷ (wins + losses), shown from **5 decided matches**, on your Profile.
- **Peak in the table:** the highest rating reached on that ladder after placement, counting
  refunds: the same figure as the peak on that player's Profile.

#### When a match is rated, exactly

The server checks in this order and stops at the first check that fails — that one is the reason
you see:

1. **The mod is on the ladder.** Every mod is, the base game included.
2. **The room was created competitive.**
3. **A shape with a readable winner:** a 1v1, or two equal sides of 2 or 3. A free-for-all or
   uneven sides are not rated.
4. **There was a room**, and **everyone in the report was in it** when the game started.
5. **The times add up:** the match lasted at least **3 minutes**; the reported duration is within
   **2 minutes** of the start and end times; the start is no more than **5 minutes** in the future;
   the report is at most **7 days** old.
6. **Somebody won:** a result of 1 or 0 for some player (stored as ≥ 0.999 or ≤ 0.001). A 0.5
   means "could not be read", never a draw.

After those, four more gates: the same recording can never rate twice (it is recognised by its
fingerprint); the **new-account** rule withholds the rating when **all three** hold — one of the two
accounts is under **7 days** old, the match lasted under **10 minutes**, and the two opponents share
a network (compared through a one-way hash of the address, kept 30 days; see `PRIVACY.md`),
teammates never count; the sides played must match the room's; and a team match waits for the
other side's reading.

#### Which clock counts

- **A match's date is the moment its report reached the server**, not when it began or ended. That
  date decides how much your RD had grown, the anti-farm days, the streaks and the order of the
  history.
- **A match rated late keeps its own date but starts from the rating you have now.** If you played
  another in between, the two were applied in the other order, which can change a few points. The
  inactivity clock never goes back: it keeps your most recent match.
- **What is at stake in the room uses the RD of that moment.** Your RD goes on growing while you play:
  in a long match the final figure can differ by a point.

#### Walking out, exactly

Only in a **1v1** competitive room, and only when the recording could not name a winner — a
recording that does always wins. A walkout decides the match when **all** of these hold:

- the player's connection to the room dropped at least **5 minutes** after the host pressed Start,
  never came back, and had been gone for at least **90 seconds** when the result came in (the
  launcher reconnects on its own; a blip is not a departure);
- the other player stayed;
- some reading of that match carries a **recording fingerprint** — with no real recording
  anywhere nothing is decided, which is what stops matches being invented by opening a room and
  waiting;
- the same two players haven't had another match decided this way in the last **24 hours**.

Closing only the game never decides anything: in a 1v1 both games end together, so the timing looks
the same after a dodge and after an ordinary ending.

#### Crashes, exactly

A crash voids a rated 1v1 when the **loser's** game crashed and the launcher verified it with four
signals:

1. Windows logged an **Application Error** (event 1000) for the game inside the match's time
   window;
2. the loser's own recording has **no ending**;
3. the launcher did not stop the game itself;
4. the exit code, when it can be read, is a **failure status** (`0xC0000000` or above, except
   `0xFFFFFFFF`, which is what a forced kill leaves).

It only ever voids — nobody wins on a crash — **once per player per 24 hours**, never in a
tournament. If the winner crashes, nothing changes.

#### Matches decided after the fact

- A match stored with no result can be decided later by **either player's own reading**, even after
  the room is gone. You can always concede your own defeat; a reading only gives you a **win** if
  its recording fingerprint matches the one already stored for that match.
- If the host never reported at all (they quit everything mid-match), the server can **found**
  the match from the players' own readings. Conceding your defeat is enough; claiming a win needs a
  second witness — the server must have seen your opponent walk out past the thresholds above. A
  founded match is marked as an inference and is **undone** if a fingerprinted recording of that
  game later says the opposite.

#### Refunds and recalculation

- When a player is banned with a refund, the points you lost to them in rated matches come back,
  summed per ladder, in one notice. Only your **rating** moves: your RD and your match count stay as
  they were.
- It covers opponents, not the banned player's teammates, and what you won against them is not taken
  away. Two bans of the same account never pay the same match twice.
- **Every rating is deterministic**: the server can replay the whole history from the stored
  matches, in order of date, and reach exactly the same numbers. That is how every past match was
  recalculated once when this system arrived.
- **Undoing one match means replaying them all.** A rating update has no inverse, so when a result is
  corrected or voided the server recalculates the whole ladder in order. Every rating after that match
  can move a little, also of players who were not in it.

#### Tournament performance, exactly

The rating R at which your expected scores add up to the score you made:

```
Σ E(R, opponent i) = your wins            E as in "One match, step by step",
                                          with each opponent's rating and RD at that match
```

There is no direct formula, so the server finds R by halving an interval 60 times, between your
opponents' average − 400 and + 400. Example, all with an RD of 70: you beat a 1600 and a 1700 and lose
to a 1750. Your performance is **1810**: at that rating, 2 wins in 3 is exactly what is expected.

- If you won them all there is no answer (no rating expects 100 %), so it is the average + 400, shown
  with a "+". Three wins over 1550, 1620 and 1588 give **1986+**. If you lost them all, the average
  − 400.
- In a team tournament each opponent is the other side: its mean rating and its combined RD.

#### Highlights, exactly

- **The month** runs from the 1st at 06:00 UTC to the 1st of the next at 06:00 UTC, so that the
  last evening of the month in the Americas counts in it.
- Only **rated** matches count, on both ladders. The climb and the streak are kept per ladder.
- **The climb** is your rating after your last match of the month minus your rating before the first,
  counting only matches played after placement. It needs 5 of them. A player who keeps their rating
  private is not in it.
- **The upset** compares both sides' mean ratings before the match, and needs everybody in it to have
  finished placement.
- Each card keeps the top five.

#### Quick match: who you are paired with

Quick match looks at your 1v1 rating, also in casual searches, and at what you asked for (rated,
casual or either), your mod and its version.

| You have waited | Opponents you accept |
|---|---|
| 0–30 s | ±150 ELO |
| 30–60 s | ±250 |
| 60–90 s | ±350 |
| 90–120 s | ±450 |
| over 2 min | anybody |

- **Both have to accept the gap**, each by their own waiting time. Whoever is in placement accepts
  anybody from the start.
- Among the pairs that fit, the smallest gap is paired first; if two are equal, whoever has waited
  longest.
- A rated quick match is a normal competitive 1v1: same points, same rules.

#### How the rules have changed

| Date | Launcher | Change |
|---|---|---|
| 3 October 2026 | 1.0.15 | This system: placement, a separate Teams ladder, anti-farm and refunds. Every past match recalculated |
| 6 October 2026 | 1.0.15h | Every mod counts, the base game included. Before, only Wars of Liberty |
| 9 October 2026 | 1.0.16 | Recordings of competitive matches are uploaded, to be downloaded for a year |
| 19 November 2026 | 1.1.0 | The room says what is at stake and the result says why. A placing rating is shown only to its owner, and yours can be private. Inactive players leave the table after 30 days. Tournament performance |
| 21 December 2026 | 1.2.0 | A badge is a fixed range of ELO. Before, it was a share of the table (the top 10 % were Sovereign, up to 25 % Imperial, 45 % Industrial, 70 % Fortress), so it moved when others played. Inactive players leave the table after 60 days. Medals |

The formulas and the constants of the engine have not changed since 3 October 2026.

#### Where the code is

The server is public: [wol-launcher-lobby-node](https://github.com/Gorgorito12/wol-launcher-lobby-node).
Each rule is in its own file, with its tests beside it:

| Rule | File |
|---|---|
| The formulas and constants | [`src/elo/glicko2.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/glicko2.ts) |
| One match: engine, anti-farm and limits together | [`src/elo/outcome.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/outcome.ts) |
| Anti-farm | [`src/elo/antifarm.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/antifarm.ts) |
| What is read and stored for each match | [`src/elo/ladder.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/ladder.ts) |
| Recalculating everything | [`src/elo/replay.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/replay.ts) |
| Which matches count | [`src/elo/ratability.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/ratability.ts) |
| Placement, badges and streaks | [`placement.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/placement.ts), [`ages.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/ages.ts), [`streaks.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/streaks.ts) |
| What is at stake in the room | [`src/elo/stake.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/stake.ts) |
| Tournament performance | [`src/tournaments/performance.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/tournaments/performance.ts) |
| Highlights | [`src/stats/highlights.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/stats/highlights.ts) |
| Quick match | [`src/matchmaking/pairing.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/matchmaking/pairing.ts) |

The launcher never computes a rating: it shows what the server sends.

---

## Español

### Lo esencial

- **Hay dos tablas: 1v1 y Equipos** (2v2 y 3v3 comparten una). Lo que pasa en una no toca la otra.
- **Todos empiezan en 1500**, y al principio el sistema no está seguro de tu nivel. Cuanto menos
  seguro está, más te mueve cada partida.
- **Tus primeras partidas te posicionan**: 10 en 1v1 y 5 en Equipos. Mientras tanto tu puntuación
  lleva un **«?»**, todavía no estás en la tabla y **solo tú ves el número**: los demás ven «En
  posicionamiento 3/10».
- **La tabla se ordena por ELO**, de mayor a menor. Sesenta días sin una partida puntuada te sacan
  de ella hasta la siguiente; conservas tu ELO.
- **Cuentan las salas competitivas de todos los mods, también el juego base, en la misma
  tabla**, y solo con una grabación que diga quién ganó. Deja marcada **«Record Game»** en la
  pantalla de configuración del juego, en cada partida.
- **Ganarle una y otra vez al mismo rival vale cada vez menos** (desde la tercera victoria
  seguida). Es el antifarmeo; la tarjeta de resultado te avisa cuando se aplicó.
- **En Equipos eliges tu lado en la sala**, y tienes que jugar los mismos equipos dentro del juego.
- **Si sancionan a un tramposo, recuperas los puntos que perdiste contra él.** El launcher te avisa
  una vez.
- **No hay reinicios.** Una sola tabla continua, sin temporadas. No jugar nunca te baja la
  puntuación.
- **¿Quieres los números exactos?** [Los detalles técnicos](#los-detalles-técnicos) tienen las
  fórmulas, todas las constantes, un ejemplo resuelto, una calculadora y las reglas exactas, al final
  de esta mitad en español.

### Puntos e incertidumbre

Tu puntuación son dos cosas: un número (tu ELO) y cuánta confianza le tiene el sistema.

- **Cuanta menos confianza, más grandes los cambios.** Alguien nuevo puede moverse cien puntos o
  más en una partida. Alguien con cincuenta partidas se mueve muy poco. Es la misma regla en los
  dos casos, no un tope que aparece después.
- **Cada partida le da más confianza.** Por eso los cambios se achican a medida que juegas.
- **El tiempo sin jugar le quita confianza.** Si vuelves después de meses, tus primeras partidas
  te mueven más de lo normal durante un tiempo, para que te acomodes rápido a tu nivel actual.
- **Tu ELO nunca baja solo.** No jugar solo hace que la próxima partida te mueva más, para arriba o
  para abajo.

Cuánto te mueve una partida también depende de contra quién juegas: ganarle a alguien con mucho
más ELO paga mucho; ganarle a alguien con mucho menos paga poco. Y hay dos límites de seguridad:
ninguna partida puede mover a nadie más de 700 puntos, y nadie baja de 400.

**Solo cuenta quién ganó.** La duración de la partida, la pantalla de puntuación, la civilización, el
mapa y el mod nunca cambian los puntos.

**Cuántos puntos, en la práctica.** Todas las cifras se calcularon con el propio código de puntuación
del servidor. Primero, lo que vale una partida contra alguien de tu mismo ELO, según cuántas lleves:

| Tu partida | Contra alguien asentado | Contra alguien tan nuevo como tú |
|---|---|---|
| 1.ª | ±236 | ±242 |
| 2.ª | ±142 | ±187 |
| 3.ª | ±101 | ±148 |
| 6.ª | ±55 | ±82 |
| 11.ª | ±31 | ±43 |
| 31.ª | ±13 | ±14 |
| 101.ª | ±7 | ±7 |

Es un 1v1 entre jugadores que juegan más o menos una partida puntuada por día, ganando y perdiendo por
turnos, sin descuento de antifarmeo. «Asentado» quiere decir unas 30 partidas jugadas.

Después, lo que hace la diferencia de ELO. Los dos jugadores están asentados:

| Situación | Si ganas | Si pierdes |
|---|---|---|
| Gran favorito (1700 contra 1300) | +2 | −23 |
| Favorito (1600 contra 1400) | +6 | −19 |
| Mismo ELO | +13 | −13 |
| Desvalido (1400 contra 1600) | +19 | −6 |
| Claro desvalido (1300 contra 1700) | +23 | −2 |
| Mismo ELO, contra un recién llegado | +7 | −7 |
| Mismo ELO, de vuelta tras 6 meses sin jugar | +36 | −36 |
| Mismo ELO, de vuelta tras un año sin jugar | +56 | −56 |

[Puntos según la diferencia de ELO](#puntos-según-la-diferencia-de-elo) tiene la tabla completa, y las
fórmulas detrás de cada fila están en [Los detalles técnicos](#los-detalles-técnicos).

Tres cosas que sorprenden y son correctas:

- **Tus primeras partidas mueven muchísimo, a propósito.** Alguien nuevo empieza con la mayor
  incertidumbre posible, y cada partida la achica. A las diez partidas los saltos andan por ±30; a
  las treinta, por ±13.
- **Ganarle al favorito paga unas diez veces más** que ganar lo que se esperaba de ti. Un 1700 que
  le gana a un 1300 suma 2; perder esa misma partida le cuesta 23.
- **No es de suma cero.** En la misma partida uno puede sumar 7 puntos y el otro perder 236: un
  jugador asentado contra alguien nuevo. Cada uno se mueve según lo seguro que esté el sistema de
  *su* nivel, no según lo que le pasó al otro.

**Por qué a veces solo se mueven unos pocos puntos.** El sistema guarda cuánta confianza le tiene a
tu puntuación (el *RD*, mira [Los detalles técnicos](#los-detalles-técnicos)). Jugando más o menos
una vez por día, se asienta alrededor de 50 después de cien partidas y nunca llega del todo a su
mínimo de 45, porque cada día sin jugar le devuelve un poco de incertidumbre. Por eso la partida de
un veterano mueve pocos puntos y la de alguien que vuelve mueve decenas: es la misma regla, no un
tope que aparece después.

**Probabilidad de victoria.** Una vez dentro de una sala competitiva, el launcher muestra la
probabilidad de ganar de cada lado; la lista de salas no. La calcula el **servidor** con la puntuación
de los dos lados y la confianza que le tiene a cada uno; el launcher solo la muestra. Es una
orientación, no una promesa: dos jugadores asentados con 100 puntos de diferencia quedan 63 % contra
37 %, y con 400 puntos, 90 % contra 10 %. **No se muestra mientras alguien de la sala siga en
posicionamiento o tenga su ELO en privado**: el porcentaje delataría un número que no se muestra.

### Posicionamiento

Tus primeras **10 partidas puntuadas en 1v1** (o **5 en Equipos**) son de posicionamiento.

- Durante el posicionamiento **solo tú ves tu puntuación**, con un **«?»** (por ejemplo **1580?**),
  y tu perfil muestra cuántas partidas te faltan.
- **Los demás ven «En posicionamiento 3/10»** en lugar de tu número: en las salas, la lista de
  jugadores, la clasificación, el historial y la tarjeta de resultado. Un número de tres partidas
  dice muy poco, y nadie debería ser juzgado por él. En cuanto terminas, tu número se muestra para
  todos, también en tus partidas anteriores.
- **Todavía no estás en la tabla.** Tu insignia es **Nómada** hasta tu primera partida puntuada en esa
  tabla, y **Descubrimiento** desde ahí hasta que termines. La clasificación muestra a los jugadores en
  posicionamiento aparte, al final.
- Las partidas cuentan como cualquier otra: mueven tu puntuación, cuentan para las rachas y el
  antifarmeo también se aplica.
- Cuando terminas, la tarjeta de resultado te dice **en qué puesto entras en la tabla**.

### La tabla y los inactivos

- **La tabla se ordena por ELO**, de mayor a menor. El número que ves al lado de cada nombre es el
  que decide el orden.
- **Las insignias de rango** (el escudo en el borde de la foto de cada jugador) dependen de tu ELO:
  cada edad es un rango fijo. La marca dentro del escudo es la de la edad (I a V, una estrella para
  Soberano), no tu puesto, que va escrito al lado. Mira
  [Tus insignias de rango](#tus-insignias-de-rango).
- **Sesenta días sin una partida puntuada** te sacan **de la tabla pública**: sin puesto y sin
  insignia hasta tu próxima partida puntuada, que te devuelve al instante. Conservas tu ELO y lo
  sigues viendo; la pestaña Clasificación te lo dice, y la tabla dice cuántos jugadores no se
  muestran.
- **Antes de una partida competitiva la sala dice qué te juegas**: «Si ganas +22 · Si pierdes
  −5», calculado con la misma función que puntúa la partida, así que la tarjeta de resultado
  muestra la misma cifra (una partida larga puede moverla un punto). Si el antifarmeo reduciría la
  victoria, una línea ámbar lo dice. Mientras otro jugador esté en posicionamiento o tenga su ELO en
  privado, las cifras no se muestran: revelarían su número.
- **Después de la partida la tarjeta de resultado dice por qué**: «+6: eras el favorito (72 %)»,
  «ganaste sin ser el favorito», «partida pareja». El porcentaje es el del servidor, de cuando
  puntuó la partida.
- **«Te faltan 23 puntos para Imperial»**: estando en la tabla, **Tu posición** y tu perfil dicen
  cuánto te falta para la siguiente insignia, con una barra de lo avanzado que vas en la actual.
- Junto a cada puntuación la tabla muestra el **máximo** de ese jugador: la puntuación más alta que
  alcanzó en esa tabla desde que terminó el posicionamiento. Tu récord (victorias, derrotas y
  porcentaje) está en tu **Perfil**, no en la tabla.
- **El porcentaje de victorias aparece a partir de 5 partidas decididas.** Con menos no sería un
  porcentaje: un 0 % por una sola derrota no dice nada de nadie. El número de partidas decididas se
  muestra siempre.
- La clasificación está en la pestaña **Clasificación**. En la pestaña **Salas**, **Actividad de la
  comunidad** muestra los cinco primeros al presionar **Mostrar**, con el enlace **Ver todo**.

### Tus insignias de rango

Tienes **una insignia por cada tabla**, y cada una sale de tu ELO en esa tabla:

| Insignia | Marca | ELO |
| --- | --- | --- |
| **Soberano** | ★ | 1800 o más |
| **Imperial** | V | 1600–1799 |
| **Industrial** | IV | 1400–1599 |
| **Fortalezas** | III | 1200–1399 |
| **Colonial** | II | menos de 1200 |
| **Descubrimiento** | I | en posicionamiento |
| **Nómada** | ninguna | todavía sin partidas puntuadas |

Tu insignia solo se mueve cuando se mueve tu ELO, nunca porque otro te adelante. Puede haber varios
Soberanos, y a veces ninguno.

- **La insignia de 1v1 es un escudo; la de Equipos son dos escudos** de la misma edad.
- **Una insignia lleva la marca de su edad, nunca tu puesto.** Donde el puesto importa va escrito al
  lado (la tabla de la clasificación, el podio), y al dejar el puntero sobre cualquier insignia lo
  dice.
- **Dentro de una sala, decide la sala**: una sala 1v1 muestra la insignia de 1v1 de todos, y una
  sala 2v2 o 3v3 la de Equipos de todos.
- **En todo lo demás eliges tú**: en el chat, la lista de jugadores, tu cuenta y las salas casuales. En
  tu **Perfil**, presiona **Personalizar** y, en **Insignia junto a tu nombre**, elige **La más alta**
  (la opción por defecto), **1v1** o **Equipos**. *La más alta* muestra la insignia de mayor edad; si
  las dos tienen la misma edad, la de 1v1. **Equipos** se habilita cuando ya jugaste una partida en
  equipo.
- **La puntuación junto a una insignia es la de esa tabla**: al lado de la insignia de Equipos ves
  tu puntuación de equipos.
- **Cómo funcionan los rangos**, en el menú de tu cuenta, explica cada edad, con una pestaña de
  1v1 y otra de Equipos.

### Equipos

Las partidas 2v2 y 3v3 puntúan en la tabla de **Equipos**, separada de la de 1v1.

- **Eliges tu lado en la sala.** Cada jugador elige **1** o **2**; el anfitrión puede mover a
  cualquiera. Quien todavía no eligió espera en la caja **Sin equipo**.
- **Una sala competitiva de equipos solo empieza cuando está completa**: todos los asientos
  ocupados, todos con equipo y la misma cantidad en cada lado. Si no, el botón **Empezar** queda
  bloqueado y dice por qué.
- **Jueguen los mismos equipos dentro del juego.** Los equipos también se eligen dentro de Age of
  Empires III. Si los lados que grabó el juego no coinciden con los de la sala, **la partida no
  cuenta**, y la tarjeta de resultado dice qué equipos tenía el juego.
- **El cambio de cada uno sale de la media de los dos equipos.** Tu propia confianza decide cuánto
  te mueves: alguien en posicionamiento se mueve más que un compañero con cien partidas.
- **Necesita la confirmación del otro lado.** Una partida de equipos puntúa cuando alguien del otro
  equipo también lee la grabación y las dos lecturas coinciden. No tienes que hacer nada: basta con
  que uno de ellos cierre el juego. Mientras tanto aparece como pendiente.

### Rachas

- Desde **3 victorias seguidas** aparece un 🔥 junto a tu nombre en la tabla, con el número.
- La racha **se corta cuando pierdes**, o después de **14 días sin una partida puntuada**.
- Tu **racha de victorias más larga** y tu **racha de derrotas más larga** quedan guardadas en tu
  perfil.

### Antifarmeo

Ganarle una y otra vez al mismo rival vale cada vez menos. Así dos cuentas no pueden regalarse
puntos, y a un jugador normal, que cambia de rival, no le cuesta nada.

- **La 1.ª y la 2.ª victoria seguidas** contra el mismo rival cuentan enteras.
- **Desde la 3.ª** cada una vale un poco menos: 90 %, 80 %, 70 %… hasta **20 %** desde la 10.ª
  victoria seguida.
- **Vuelve a la normalidad** en cuanto el otro jugador gana una, y se recupera un paso por cada día
  completo que pasen sin jugar entre ustedes.
- **Afecta a los dos jugadores**: el que gana suma menos y el que pierde también pierde menos.
- **En Equipos** se aplica solo cuando se repite **exactamente el mismo enfrentamiento** (los mismos
  jugadores en cada lado).
- Se aplica **también durante el posicionamiento** y **nunca en los torneos**.
- **Lo ves antes y después.** En la sala, una línea ámbar debajo de lo que te juegas dice cuánto se
  reduciría la victoria o la derrota. Después, la tarjeta de resultado y tu Historial muestran el
  porcentaje que se aplicó (por ejemplo «+5 · 40 %»).

### Marca «Record Game». Cada partida.

El resultado se lee de la grabación del propio juego. Sin grabación nadie sabe quién ganó: ni el
launcher ni el servidor.

- **En una sala competitiva el launcher le marca «Record Game» al anfitrión** antes de que abra el
  juego. La casilla del anfitrión es la que vale, para todos los jugadores. **Déjala marcada.**
- **Si el launcher no pudo marcarla, o tu última partida no dejó grabación, te avisa** antes de la
  cuenta atrás. En ese caso márcala tú en la pantalla de la partida.
- **La PC de cada jugador guarda su propia grabación.** Si no queda ninguna, el resultado se pierde
  para todos. Si queda una, la partida todavía se puede salvar: mira
  [Si tu rival grabó y tú no](#si-tu-rival-grabó-y-tú-no).
- **Sal de la partida al menú principal antes de cerrar AoE3.** Cerrar el juego a la mitad puede cortar
  la grabación antes de su final, que es la parte que dice quién perdió.

El launcher borra las grabaciones automáticas viejas y conserva las 10 más recientes; las que
renombraste no se tocan nunca.

### Partidas que no cuentan

El servidor decide si una partida cuenta y **dice por qué**; el launcher muestra ese motivo en la
tarjeta de resultado y, con menos palabras, en tu Historial. En todos los casos **la partida queda en tu
historial**: solo no se mueve la puntuación.

| Lo que ves | Qué pasó | Qué hacer |
|---|---|---|
| «Esta sala no era competitiva» | La sala se creó sin marcar **Sala competitiva** | Marca la casilla al crear la sala |
| «Para el ELO solo cuentan el 1v1, el 2v2 y el 3v3 con equipos iguales» | Un todos contra todos, o equipos desparejos | Juega en uno de esos tres formatos |
| «Los equipos del juego no coincidieron con los de la sala» | Los lados que se jugaron no eran los elegidos en la sala | Elijan en el juego los mismos equipos que en la sala |
| «El resultado ya está, pero la clasificación de equipos necesita además una lectura del otro bando» | Una partida de equipos que tu lado ya informó | Nada. Cuenta cuando el otro lado confirme |
| «La partida no se grabó» | No apareció ninguna grabación de esa partida | Deja «Record Game» marcada |
| «Esta partida SÍ se grabó, pero el juego se cerró antes de terminar de escribir el final» | La grabación no tiene final | **Sal de la partida al menú principal antes de cerrar AoE3** |
| «La grabación de esta partida no se pudo leer» | El archivo quedó cortado o dañado | Lo mismo |
| «La grabación no dice quién ganó» | Se puede leer, pero no nombra a quien perdió | Lo mismo |
| «Tu grabación aún no se leyó» | Tu AoE3 sigue abierto | Cierra el juego: se lee en ese momento, y la partida todavía puede contar |
| «Se encontraron grabaciones, pero en ninguna apareces entre los jugadores» | Tu nombre de perfil de AoE3 no es con el que juegas | Revisa tu nombre de perfil |
| «No se pudo leer el nombre de tu perfil de AoE3» | El launcher no pudo encontrarte en la grabación | Abre AoE3 una vez y revisa tu perfil |
| «La sala ya no existía cuando terminó la partida» | No había lista de jugadores con la que comparar la grabación | Quédate en la sala hasta que termine la partida |
| «Alguien de este reporte no estaba en la sala cuando empezó la partida» | Alguien entró después de empezar | Que todos estén en la sala antes de empezar |
| «Esta partida se reportó sin sala» | Nadie puede comprobar quiénes jugaron | Juega desde una sala |
| «Los tiempos de esta partida no cuadran» | Duró menos de 3 minutos, o los relojes no coinciden | Nada, salvo jugar partidas de verdad |
| «Esta grabación ya se había reportado» | Esa partida ya se había contado | Nada |
| «Esta partida no contó para el ELO (cuenta nueva y partida muy corta)» | Una cuenta de menos de 7 días, una partida de menos de 10 minutos y los dos jugadores en la misma red | Nada. Las partidas reales cuentan con normalidad |
| «El juego del perdedor se cerró por un fallo… esta partida se anuló automáticamente» | Windows registró el fallo | Nada. Se perdona una vez al día por jugador |
| «Una lectura posterior del mismo juego dijo lo contrario» | El servidor había deducido el resultado de la grabación de un jugador, y otra lo contradijo | Nada. No cuenta para ninguno de los dos |

Otros dos solo aparecen en partidas antiguas: «Este mod no estaba en la clasificación cuando se jugó la
partida» (hasta octubre de 2026 solo puntuaba Wars of Liberty) y «El resultado de esta partida llegó
cuando su temporada ya había terminado» (de cuando el servidor todavía tenía temporadas).

### Abandonar una partida competitiva

En una sala competitiva **1v1**, cuando la partida ya lleva **cinco minutos** (contados desde que
el anfitrión presionó Empezar), irse y no volver cuenta como **derrota**.

- **Irse es cortar la conexión**: salir de la sala o **cerrar del todo** el launcher. **Ocultarlo
  en la bandeja con la ✕ no es irse.** Si el launcher se cierra solo, al abrirlo de nuevo retoma la
  partida.
- **Cerrar solo el juego tampoco es irse.** Ahí decide la grabación de tu rival, que dice quién
  perdió.
- **Si se van los dos, no gana nadie.**
- **Una grabación que dice quién ganó siempre manda** sobre esta regla.
- No se aplica a las salas de equipos.

### Si el juego se cierra por un fallo

Cuando el juego falla de verdad, Windows lo registra y el launcher lo comprueba. Si quien sufrió el
fallo iba perdiendo, la partida se **anula**: nadie gana ni pierde puntos. Se perdona **una vez al
día por jugador**; desde el segundo fallo en 24 horas vuelve a contar como derrota. Cerrar el juego
desde el Administrador de tareas no es un fallo. Las partidas de torneo nunca se anulan.

### Una partida puede puntuar más tarde

El resultado se guarda enseguida y la grabación se lee en segundo plano. Una partida que dice «sin
resultado» **no está cerrada**: si después aparece una lectura —la tuya al cerrar el juego, o la de
tu rival— igual puntúa, aunque la sala ya no exista. Te llega una notificación cuando pasa.

### Si tu rival grabó y tú no

Al terminar una partida, el jugador que no es anfitrión también envía su lectura de la grabación,
automáticamente. Si la partida se había guardado sin ganador y la grabación del otro dice quién
ganó, esa lectura la decide. Para que nadie invente resultados: **siempre puedes reconocer tu
propia derrota; tu grabación solo te da una victoria si coincide con la partida ya guardada.**

### Devolución de puntos

Si **sancionan a un jugador por hacer trampas**, todos los que perdieron partidas puntuadas contra
él **recuperan esos puntos**.

- Recibes **una notificación**, y un aviso en la parte de arriba de tu perfil hasta que lo cierras.
- Si perdiste varias partidas contra él, **todo se suma en un solo aviso** por tabla.
- **Nunca se nombra al jugador sancionado.**

### No hay reinicios

Hay **una sola tabla continua**. No hay temporadas ni una fecha en la que todos empiezan de nuevo.
Tu puntuación, tu puesto y tu historial siguen mientras juegues.

Cuando llegó este sistema, en octubre de 2026, todas las partidas puntuadas ya jugadas se recalcularon
con estas reglas, así que tu puntuación y tu posicionamiento ya las tienen en cuenta.
[Cómo cambiaron las reglas](#cómo-cambiaron-las-reglas) lista cada cambio desde entonces, con su fecha.

### Torneos

Una partida de torneo puntúa como cualquier otra partida competitiva, **siempre entera**: el
antifarmeo nunca se aplica, porque el cuadro decide quién juega contra quién. Una victoria por
incomparecencia o una descalificación no mueve la puntuación de nadie. Una partida de torneo por
equipos necesita la confirmación del otro lado, como cualquier partida de equipos, **y el cuadro
también la espera**: los ganadores avanzan solo cuando un jugador del equipo que perdió confirma el
resultado desde su launcher, así que deja el launcher abierto al terminar. En una sala de torneo
cada equipo ya está en su bando y los bandos no se pueden cambiar; elijan los mismos bandos en el
juego. Una partida jugada con otros bandos, o por alguien que no sea de las dos alineaciones
inscritas, ni cuenta ni hace avanzar el cuadro.

**Rendimiento.** Cuando termina tu recorrido, tu ficha muestra el nivel al que jugaste («Rend.
1712»): el ELO con el que tus resultados son exactamente los esperados contra el ELO que tenían tus
rivales en ese momento. Solo cuentan las partidas jugadas y puntuadas (nunca una incomparecencia, una
descalificación ni una decisión del organizador), y hacen falta dos. Un recorrido perfecto se limita
al promedio de tus rivales + 400 y se muestra como «1986+». El texto emergente dice tu mejor
victoria. Mientras un rival con el que jugaste siga en posicionamiento, o tenga su ELO en privado,
no se muestra: revelaría su número.
[El rendimiento en torneos, en detalle](#el-rendimiento-en-torneos-en-detalle) tiene las cuentas.

Todo lo demás sobre los torneos (inscribirse, las semillas, el cuadro, jugar tu partida,
organizar uno) está en [TOURNAMENTS.md](TOURNAMENTS.md).

### Destacados del mes

Son siete:

- quién más subió (con la tabla; solo quienes jugaron al menos 5 partidas puntuadas ese mes
  después de terminar el posicionamiento);
- quién ganó más partidas puntuadas (si empatan, quien jugó menos);
- quién jugó más partidas puntuadas;
- la mejor racha del mes;
- el mejor porcentaje de victorias (solo quienes jugaron al menos 10 partidas puntuadas ese mes);
- la mayor sorpresa: la victoria contra el lado con más ELO de ventaja;
- la civilización del mes (la más elegida, al menos 3 veces).

En la pestaña **Clasificación**, **Destacados** (junto a 1v1 y Equipos) muestra los siete a
fondo: los cinco primeros de cada uno, con cuánto subieron, cuántas ganaron, etcétera. La subida
y la racha se pueden ver en 1v1 o en Equipos.

En la pestaña **Salas**, la línea de **Actividad de la comunidad** muestra tres (quién más subió,
quién jugó más y la mejor racha) junto a las cifras de la comunidad (partidas, jugadores, el
mapa más jugado), tantas como quepan en tu ventana. **Ver noviembre** muestra los del mes anterior.

Los jugadores en posicionamiento no cuentan para la subida, y una partida en la que alguien
seguía en posicionamiento no cuenta como sorpresa. El día 1 también se publican en Discord la
subida, las más partidas y la mejor racha del mes anterior.

### Dónde ves tu puntuación

- En **tu cuenta**, arriba a la derecha.
- En tu **Perfil**: la cabecera tiene tu insignia, tu puesto y cuánto falta para la siguiente. Debajo,
  la tarjeta **ELO**, con un botón 1v1 / Equipos, tiene la curva de tu puntuación, tu máximo y tu
  mínimo, tu récord y tus rachas. **Rivales** dice cómo te va contra cada uno.
- En la **lista de salas**, junto al anfitrión, y en la **lista de jugadores** de una sala.
- En el panel **Jugadores**, junto al chat, y en la pestaña **Clasificación**.
- En la **tarjeta de resultado** al terminar una partida, y en el **Historial** de tu perfil.

### Tener tu ELO en privado

En **Ajustes › Partidas**, apaga **Mostrar mi ELO a otros jugadores**.

- **Sales de la clasificación pública**, y los demás ven **«Oculto»** en lugar de tu número y ninguna
  insignia. Tú sigues viendo el tuyo.
- **No cambia nada más.** Tus partidas puntúan igual, y tu récord y tu historial siguen siendo
  públicos.
- **La sala en la que estás no muestra a los demás la probabilidad de ganar ni lo que se juegan**: con
  esas cifras cualquiera podría calcular tu ELO.
- Actívalo de nuevo cuando quieras. Vuelves con el ELO que tengas en ese momento.

### Preguntas frecuentes

**¿Por qué mi puntuación tiene un «?»?**
Todavía estás en posicionamiento: 10 partidas puntuadas en 1v1, 5 en Equipos. Desaparece cuando
terminas.

**¿Por qué veo «En posicionamiento 3/10» en lugar de la puntuación de otro jugador?**
Ese jugador todavía está en posicionamiento, y una puntuación en posicionamiento solo la ve su
dueño. Verás su número cuando termine. Por lo mismo, una sala no muestra la probabilidad de
victoria mientras alguien en ella siga en posicionamiento.

**¿Y por qué «Oculto»?**
Ese jugador tiene su ELO en privado. Mira [Tener tu ELO en privado](#tener-tu-elo-en-privado).

**Gané y sumé pocos puntos. ¿Por qué?**
O tu rival tenía mucho menos ELO que tú, o ya tienes muchas partidas y el sistema está seguro de tu
nivel, o se aplicó el antifarmeo (la tarjeta lo dice, con el porcentaje).

**Mi rival perdió muchos más puntos de los que gané yo. ¿Es un error?**
No. Cada jugador se mueve según su propia incertidumbre. Mira
[El redondeo, y por qué no es de suma cero](#el-redondeo-y-por-qué-no-es-de-suma-cero).

**La tarjeta dice +6 y mi puntuación subió 7. ¿Por qué?**
Tu puntuación se guarda con decimales, y cada cifra se redondea por separado. 1500,4 + 6,2 = 1506,6:
lees 1500, +6 y 1507.

**¿Ganar rápido, o con una civilización débil, paga más?**
No. Solo cuentan quién ganó, la puntuación de los dos y lo seguro que está el sistema de cada una.

**¿Conviene más jugar contra rivales fuertes o contra débiles?**
Ninguno regala puntos. Los puntos ya tienen en cuenta lo probable que era que ganaras, así que en
promedio te quedas donde estás si juegas a tu nivel, sea contra quien sea. Las partidas parejas son las
que más le enseñan al sistema sobre ti.

**Hace meses que no juego. ¿Perdí puntos?**
No. Tu ELO nunca baja solo. Solo que tus próximas partidas te moverán más de lo normal durante un
tiempo.

**¿Por qué ya no estoy en la tabla?**
Sesenta días sin una partida puntuada, o apagaste **Mostrar mi ELO a otros jugadores**. Conservas tu
ELO; en el primer caso, una partida puntuada te devuelve.

**Jugué una partida entera y no sumé nada.**
La tarjeta de resultado y tu Historial dicen por qué. Lo más común: la sala no era competitiva, o
no hay grabación.

**¿Y los empates?**
No hay. Una partida cuyo resultado no se pudo leer **no es un empate**; simplemente no mueve la
puntuación de nadie.

**¿Puedo reportar la misma partida dos veces?**
No. El servidor reconoce la grabación y la partida; el segundo intento no cuenta.

**¿Se sube mi grabación a algún lado?**
**La de una sala competitiva, sí.** El resultado se lee en tu propia PC, y el launcher de quien reporta
la partida (el anfitrión) sube además la grabación. Cualquier jugador con sesión iniciada puede
descargarla, y se borra al año. Contiene el nombre en el juego, la civilización y las órdenes de cada
jugador; no tu cuenta de Discord ni tu dirección. Las grabaciones de salas casuales nunca salen de tu
PC. Para dejar de subir las tuyas, apaga **Ajustes › Partidas › Subir mis grabaciones competitivas**:
vale para las partidas que reportas tú; en las demás decide el ajuste del anfitrión. Todo está en
[PRIVACY.md](../PRIVACY.md).

**Mi perfil cuenta más partidas «decididas» que «puntuadas». ¿Por qué?**
Cuentan cosas distintas. Las **puntuadas** son las que movieron tu ELO. Las **decididas** son todas
las partidas en las que se supo quién ganó, incluidas las que no puntuaron por algún otro motivo
(una sala casual, una partida vieja de un mod que todavía no estaba en la clasificación). Las
decididas siempre son iguales o más.

### Los detalles técnicos

Todo lo de esta sección sale del propio código de puntuación del servidor, que es público
([Dónde está el código](#dónde-está-el-código)), y todos los números de este documento se calcularon
con ese mismo código. Si allí cambia una constante, esta sección cambia con ella.

#### El motor

**Glicko-2** (Mark Glickman, 2013), usado como lo usa Lichess: cada partida es su propia actualización,
y el tiempo entre partidas es una fracción de un período. En cada tabla tienes tres valores:

- **puntuación**: el número que ves;
- **RD** (desviación de la puntuación): cuánta duda tiene el sistema sobre tu puntuación; más
  bajo significa más seguro. Tu nivel real está a menos de unos 2 RD de tu puntuación el 95 % de las
  veces;
- **volatilidad** (σ): qué tan irregulares fueron tus resultados.

| Constante | Valor | Para qué sirve |
|---|---|---|
| Puntuación inicial | `1500` | Lo que vale alguien sin partidas puntuadas |
| RD inicial | `500` | La mayor incertidumbre posible |
| Volatilidad inicial | `0.09` | |
| τ (constante del sistema) | `0.75` | Qué tan rápido puede cambiar la volatilidad |
| Rango del RD | `45` – `500` | Se ajusta a ese rango después de cada partida |
| Tope de la volatilidad | `0.1` | |
| Recuperación de la incertidumbre | `0.21436` períodos por día | Qué tan rápido crece el RD mientras no juegas |
| Puntuación mínima | `400` | Nadie baja de ahí |
| Cambio máximo en una partida | `±700` | |
| Escala | `173.7178` | Pasa los puntos de ELO a unidades de Glicko-2 (400 / ln 10) |

1v1 y Equipos guardan cada uno sus tres valores; nunca se mezclan. Todos los mods comparten las
mismas dos tablas.

**El RD crece con el tiempo, no con las partidas.** Justo antes de una partida, tu RD crece según
el tiempo desde tu última partida puntuada en esa tabla:

```
φ  = RD / 173.7178
t  = 0.21436 × días desde tu última partida puntuada en esta tabla
φ* = √(φ² + t·σ²)              y de vuelta a la escala del RD, ajustado a 45–500
```

Los días no se redondean: tres horas son 0.125. Después de la partida no hay ningún crecimiento extra
(se omite el paso 6 de Glickman), así que el RD que guarda el servidor es exactamente con el que
empieza tu próxima partida.

#### Una partida, paso a paso

Las puntuaciones pasan a la escala de Glicko-2, se aplica la actualización de Glickman y el
resultado vuelve a la escala normal:

```
μ    = (puntuación − 1500) / 173.7178      φ = RD / 173.7178   (el RD después del crecimiento por tiempo)

g(φ) = 1 / √(1 + 3·φ² / π²)
E    = 1 / (1 + exp(−g(φ_rival) · (μ − μ_rival)))   tu resultado esperado
v    = 1 / (g(φ_rival)² · E · (1 − E))
Δ    = v · g(φ_rival) · (s − E)                     s = 1 si ganaste, 0 si perdiste
σ′   = volatilidad nueva (sección siguiente), como mucho 0.1
φ′   = 1 / √(1/φ² + 1/v)
μ′   = μ + φ′² · g(φ_rival) · (s − E)

puntuación nueva (sin límites) = 1500 + 173.7178 · μ′
RD nuevo                       = 173.7178 · φ′          ajustado a 45–500
```

Después vienen tres límites, siempre en este orden:

```
cambio = (puntuación nueva sin límites − puntuación anterior) × factor de antifarmeo
cambio = limitar(cambio, −700, +700)
final  = máximo(400, puntuación anterior + cambio)
```

- `s − E` es la sorpresa: qué tan lejos quedó el resultado de lo que se esperaba de ti.
- `φ′²` es el tamaño del paso, y sale casi solo de **tu propia** incertidumbre. Por eso la misma
  sorpresa mueve 236 puntos a alguien nuevo y 7 a un veterano.
- φ′ usa tu volatilidad de **antes** de la partida. La nueva, σ′, solo se nota en lo rápido que crece
  tu RD hasta la siguiente.
- El factor de antifarmeo solo escala el cambio de puntuación: tu RD y tu volatilidad se actualizan
  completos.
- El tope no es teórico: alguien completamente nuevo que le gana a un 2400 asentado sumaría mucho más de
  700 con la fórmula sin límites, y suma +700.

#### La volatilidad nueva

El paso 5 de Glickman. Hay que buscar la `x` en la que esta función vale 0:

```
a    = ln(σ²)
f(x) = eˣ · (Δ² − φ² − v − eˣ) / (2 · (φ² + v + eˣ)²)  −  (x − a) / τ²
```

Los dos puntos de partida:

```
A = a
B = ln(Δ² − φ² − v)                       si Δ² > φ² + v   (un resultado más grande de lo esperado)
B = a − k·τ, con el primer k = 1, 2, 3… en el que f(B) ≥ 0       si no
```

Y después el algoritmo Illinois, hasta que A y B estén a menos de 0.000001:

```
C = A + (A − B) · f(A) / (f(B) − f(A))
si f(C) · f(B) ≤ 0:   A = B, f(A) = f(B)        si no:   f(A) = f(A) / 2
B = C, f(B) = f(C)
```

La respuesta es `σ′ = mín(0.1, e^(A/2))`. En la práctica la volatilidad casi no se mueve: entre dos
jugadores asentados una partida la cambia en el quinto decimal, y el tope de 0.1 está muy cerca del
0.09 inicial. Lo que mueve tus puntos es el RD.

#### Un ejemplo resuelto

Estás en **1500** con un RD de **68** y jugaste por última vez hace tres días. Tu rival está en **1600**
con un RD de **80**, ya crecido. Las dos volatilidades son 0.09.

| Paso | Valor |
|---|---|
| Tu RD de hoy, φ* = √(0.3914² + 0.21436·3·0.09²) | 0.39804, un RD de **69.15** |
| μ (tú) y μ (rival) | 0 y 0.57565 |
| φ (rival) = 80 / 173.7178 | 0.46052 |
| g(φ_rival) | 0.96925 |
| E, tu resultado esperado | 0.36402 |
| v | 4.59791 |
| φ′, tu RD después de la partida | 0.39135, un RD de **67.98** |

| | Si ganas (s = 1) | Si pierdes (s = 0) |
|---|---|---|
| s − E | +0.63598 | −0.36402 |
| Δ | 2.83424 | −1.62227 |
| σ′ | 0.090015 | 0.089990 |
| Cambio = 173.7178 · φ′² · g · (s − E) | **+16.40** | **−9.39** |
| Tu puntuación | 1516.4, se ve **1516** | 1490.6, se ve **1491** |
| Tu rival, con sus propios números | −21.90 | +12.48 |

La sala te mostró **37 %**, no 36.4 %: mira [Probabilidad de victoria](#probabilidad-de-victoria). Si
hubiera sido tu 4.ª victoria seguida contra ese rival, los dos cambios se multiplicarían por 0.8: +13.1
para ti y −17.5 para él.

#### Puntos según la diferencia de ELO

Lo que ganas / lo que pierdes contra un rival **asentado** (RD 68), según tu propio RD y cuánto estás por
encima o por debajo de él:

| Tu RD | 400 menos | 200 menos | Iguales | 200 más | 400 más |
|---|---|---|---|---|---|
| 50 (muy asentado) | +13 / −1 | +10 / −3 | +7 / −7 | +3 / −10 | +1 / −13 |
| 68 (asentado) | +23 / −2 | +19 / −6 | +13 / −13 | +6 / −19 | +2 / −23 |
| 100 | +50 / −5 | +40 / −13 | +26 / −26 | +13 / −40 | +5 / −50 |
| 150 | +108 / −11 | +84 / −27 | +54 / −54 | +27 / −84 | +11 / −108 |
| 250 | +272 / −29 | +194 / −63 | +118 / −118 | +63 / −194 | +29 / −272 |
| 500 (primera partida) | +700 / −80 | +431 / −140 | +236 / −236 | +140 / −431 | +80 / −700 |

#### Qué tan rápido se mueve la incertidumbre

**Baja a medida que juegas.** Una partida por día contra rivales asentados de tu mismo ELO:

| Antes de tu partida | 1.ª | 2.ª | 3.ª | 6.ª | 11.ª | 21.ª | 31.ª | 51.ª | 101.ª |
|---|---|---|---|---|---|---|---|---|---|
| RD | 500 | 290 | 225 | 152 | 111 | 81 | 68 | 58 | 52 |

**Crece mientras no juegas.** Desde un RD de 68:

| Días sin jugar | 0 | 30 | 90 | 180 | 365 | 730 |
|---|---|---|---|---|---|---|
| RD | 68 | 79 | 97 | 119 | 154 | 207 |
| Siguiente partida contra un igual | ±13 | ±17 | ±25 | ±36 | ±56 | ±90 |

**Dónde se asienta depende de cada cuánto juegas.** A la larga, contra iguales asentados
y con la volatilidad inicial:

| Juegas | RD antes de cada partida | Cada partida |
|---|---|---|
| 5 por día | 45 (el mínimo) | ±6 |
| 1 por día | 51 | ±7 |
| 1 por semana | 84 | ±19 |
| 1 por mes | 122 | ±37 |

O sea que quien juega una vez por mes se mueve cinco veces más que quien juega todos los días, y
ninguno tiene ventaja: los dos ganan y pierden con el mismo paso.

#### Una calculadora en Python

Da los mismos números que el servidor: se comparó con el código del servidor en 20 000 partidas al azar
(1v1 y equipos, con antifarmeo, tope y mínimo), y la mayor diferencia fue de 0.000000000002. Guárdala como
`elo.py` y ejecuta `python elo.py`.

```python
from math import exp, log, pi, sqrt

SCALE, TAU = 173.7178, 0.75

def g(phi):
    return 1 / sqrt(1 + 3 * phi**2 / pi**2)

def grow(rd, vol, days):
    """RD after `days` without a rated match on that ladder."""
    phi = sqrt((rd / SCALE)**2 + 0.21436 * days * vol**2)
    return min(500, max(45, phi * SCALE))

def new_volatility(phi, vol, v, delta):
    a = log(vol**2)
    def f(x):
        e = exp(x)
        return (e * (delta**2 - phi**2 - v - e) / (2 * (phi**2 + v + e)**2)
                - (x - a) / TAU**2)
    A = a
    if delta**2 > phi**2 + v:
        B = log(delta**2 - phi**2 - v)
    else:
        k = 1
        while f(a - k * TAU) < 0:
            k += 1
        B = a - k * TAU
    fA, fB = f(A), f(B)
    while abs(B - A) > 1e-6:
        C = A + (A - B) * fA / (fB - fA)
        fC = f(C)
        if fC * fB <= 0:
            A, fA = B, fB
        else:
            fA /= 2
        B, fB = C, fC
    return min(0.1, exp(A / 2))

def rate(me, mates, rivals, won, factor=1.0):
    """Each player is (rating, RD, volatility), with the RD already grown.
    mates: your teammates, [] in a 1v1. Returns your new three values."""
    rating, rd, vol = me
    mean = lambda side: sum(p[0] for p in side) / len(side)
    phi = rd / SCALE
    phi_opp = sqrt(sum(p[1]**2 for p in rivals) / len(rivals)) / SCALE
    gap = (mean([me] + mates) - mean(rivals)) / SCALE
    E = 1 / (1 + exp(-g(phi_opp) * gap))
    v = 1 / (g(phi_opp)**2 * E * (1 - E))
    surprise = g(phi_opp) * (won - E)
    vol2 = new_volatility(phi, vol, v, v * surprise)
    phi2 = 1 / sqrt(1 / phi**2 + 1 / v)
    change = phi2**2 * surprise * SCALE * factor
    change = min(700, max(-700, change))
    return max(400, rating + change), min(500, max(45, phi2 * SCALE)), vol2

if __name__ == "__main__":
    # You: 1500, RD 68, three days without playing. Your rival: 1600, RD 80.
    me = (1500, grow(68, 0.09, 3), 0.09)
    rival = (1600, 80, 0.09)
    for won in (1, 0):
        r, rd, vol = rate(me, [], [rival], won)
        print("win " if won else "loss", round(r - me[0], 2), round(rd, 2), round(vol, 6))
```

Escribe el ejemplo resuelto (`win` si ganas, `loss` si pierdes):

```
win  16.4 67.98 0.090015
loss -9.39 67.98 0.08999
```

Tu puntuación la sabes, y tu RD lo puedes calcular con `grow` y las tablas de arriba; el launcher no lo
muestra.

#### Probabilidad de victoria

El servidor envía la probabilidad de cada lado; el launcher solo la muestra.

```
P(gana A) = 1 / (1 + exp(−g(√(φA² + φB²)) · (μA − μB)))
```

`μA` y `μB` son la puntuación media de cada lado, `φA` y `φB` el RD combinado de cada lado (mira
[Equipos, en detalle](#equipos-en-detalle)). El resultado se redondea a un porcentaje entero y queda
siempre entre 1 % y 99 %.

**No es la E que reparte los puntos.** P usa la incertidumbre de **los dos** lados; tu E usa solo la de
tu rival, que es como Glicko-2 puntúa una partida. Entre jugadores asentados son casi iguales; con
recién llegados, no:

| Partida | Probabilidad que se ve | E del favorito | E del otro |
|---|---|---|---|
| 1600 contra 1500, los dos asentados (RD 68) | 63 % | 63.7 % | 36.3 % |
| 1700 contra 1500, los dos asentados | 75 % | 75.5 % | 24.5 % |
| 1900 contra 1500, los dos asentados | 90 % | 90.5 % | 9.5 % |
| 1600 contra 1500, los dos nuevos (RD 500) | 56 % | 57.6 % | 42.4 % |
| 1900 contra 1500, los dos nuevos | 72 % | 77.3 % | 22.7 % |
| 1600 asentado contra 1500 nuevo | 58 % | 57.6 % | 36.3 % |

En la última fila las dos E suman 94 %: cada jugador mira al otro a través de una incertidumbre
distinta.

Cuando algún otro jugador de la sala sigue en posicionamiento en la tabla de la sala, o tiene su ELO en
privado, el servidor no envía ninguna cifra, solo el motivo: se calcula con puntuaciones que no se
muestran, así que mostrarla las revelaría.

#### El redondeo, y por qué no es de suma cero

- **El servidor guarda todos los decimales**, de la puntuación, el RD y la volatilidad. Solo redondea la
  pantalla.
- El launcher redondea cada cifra por separado: la puntuación de antes, la de después y el cambio. Por
  eso 1500 +6 puede leerse 1507.
- **Tu insignia se decide con el número redondeado**: 1599.6 se lee 1600 y es Imperial.
- **Una partida solo suma cero cuando los dos jugadores tienen el mismo RD.** Los puntos no se
  le quitan a uno para dárselos al otro: cada puntuación se corrige por su cuenta. El promedio de la
  tabla tampoco está fijado en 1500.

#### Equipos, en detalle

El 2v2 y el 3v3 comparten la tabla de Equipos, y una partida de equipos se puntúa lado contra lado:

- tu **resultado esperado** sale de **la puntuación media de tu lado** contra **la puntuación media
  del otro lado**, así todos los compañeros tienen las mismas probabilidades;
- la incertidumbre del otro lado es la **raíz media cuadrática** de sus RD, `√(media de RD²)`; no
  la media simple, que le da poco peso a un jugador nuevo entre veteranos, ni `√(ΣRD²)/n`, que se
  achica con el tamaño del equipo y daría resultados distintos en 2v2 y en 3v3 dentro de la misma
  tabla;
- **cuánto te mueves** sale de **tu propio** RD y tu volatilidad.

Un 2v2 en el que gana el lado A:

| Jugador | Antes | RD | Cambio |
|---|---|---|---|
| A, nuevo | 1500 | 500 | +236 |
| A, veterano | 1600 | 68 | +13 |
| B, veterano | 1550 | 68 | −9 |
| B, veterano | 1550 | 68 | −9 |

Los dos jugadores de A ganaron la misma partida y se mueven en la misma dirección, pero el nuevo se
mueve casi veinte veces más. Los de B pierden menos que en una derrota normal entre asentados (−13)
porque el RD combinado del lado A es grande, √((500² + 68²) / 2) ≈ 357: el sistema no puede estar
seguro de qué tan fuerte era realmente el lado A.

**Pruebas.** Una partida de equipos solo puntúa cuando, además del lado que la informó, al menos un
jugador del **otro** lado envió una lectura que coincide, del mismo juego (la misma huella de la
grabación). Tres lecturas del lado ganador son la misma afirmación repetida tres veces; una del lado
perdedor es la que la hace creíble. Además, los lados de la grabación tienen que ser los que quedaron
fijados en la sala cuando el anfitrión presionó Empezar; si no, la partida se guarda como «equipos
que no coinciden».

#### Antifarmeo, en detalle

| Victorias seguidas del mismo lado contra el mismo rival | Factor |
|---|---|
| 1.ª y 2.ª | 100 % |
| 3.ª | 90 % |
| 4.ª | 80 % |
| 5.ª | 70 % |
| 6.ª | 60 % |
| 7.ª | 50 % |
| 8.ª | 40 % |
| 9.ª | 30 % |
| 10.ª y siguientes | 20 % |

- «El mismo rival» significa el mismo **enfrentamiento**: la misma tabla y exactamente los mismos
  jugadores en cada lado, en cualquier orden.
- La racha baja **un paso por cada 24 horas completas** que los dos pasan sin jugar entre ellos
  (nunca por debajo de la 1.ª), y vuelve a empezar en cuanto el otro lado gana una.
- **Los dos lados** se escalan con el mismo factor. Entre dos jugadores asentados y parejos: al
  100 % el ganador suma +12.6 y el perdedor −12.6; al 40 %, +5 y −5.
- Solo se escala el cambio de puntuación; el RD baja igual que después de cualquier partida.
- Las partidas de torneo no existen para esta regla: nunca suman a una racha, nunca la cortan y
  siempre valen el 100 %.

#### Clasificación, posicionamiento e insignias, en detalle

- **Posicionamiento:** entras en la tabla después de **10 partidas puntuadas en 1v1** o **5 en
  Equipos**. Tu puntuación se mueve desde la primera; el posicionamiento solo decide si *apareces*
  en la tabla.
- **Quién ve una puntuación en posicionamiento:** con menos de 10 partidas (1v1) o 5 (Equipos)
  en una tabla, el servidor envía la puntuación y el RD de esa tabla **solo a su dueño**, y los deja
  fuera de todo lo que reciben los demás: listas de salas, lista de jugadores, actualizaciones de la
  sala, el perfil de otro jugador, listas de partidas y tarjetas de resultado, que llevan «en
  posicionamiento» y la cuenta en su lugar. Lo decide el estado **actual** del jugador, así que las
  partidas anteriores de alguien que ya terminó vuelven a mostrar su número. Sin ninguna partida
  puntuada también se oculta el 1500 inicial: los demás ven «En posicionamiento 0/10».
- **Un ELO en privado** se deja fuera de la misma manera, mientras el jugador lo tenga así.
- **Orden:** por puntuación, de mayor a menor.
- **Inactivo:** más de **60 días** desde tu última partida puntuada en esa tabla. Sales de la tabla
  pública y vuelves con tu siguiente partida puntuada. No es una sanción: conservas tu puntuación.
- **Insignias:** salen de tu **ELO**, redondeado como lo ves: **Soberano** desde 1800, **Imperial**
  desde 1600, **Industrial** desde 1400, **Fortalezas** desde 1200 y **Colonial** por debajo. Los
  cortes son los mismos en las dos tablas. **Descubrimiento** significa «en posicionamiento», y
  **Nómada**, «todavía sin partidas puntuadas en esta tabla».
- **Medallas que piden un ELO:** Industrial (1400), Imperial (1600) y Soberano (1800), en 1v1 y en
  Equipos, y Gran maestro (1900 en 1v1). Las consigues al **ganar** una partida puntuada que te
  deje en ese ELO o más, desde la que termina tu posicionamiento en adelante. La medalla es del mod con
  el que jugaste, y la conservas si después bajas.
- **Rachas:** victorias seguidas en una tabla; se cortan con una derrota o con más de **14 días**
  entre dos partidas puntuadas. El 🔥 aparece desde 3.
- **Porcentaje de victorias:** victorias ÷ (victorias + derrotas), se muestra a partir de **5
  partidas decididas**, en tu Perfil.
- **Máximo en la tabla:** la puntuación más alta alcanzada en esa tabla después del
  posicionamiento, contando los reembolsos: la misma cifra que el máximo del Perfil de ese jugador.

#### Cuándo puntúa una partida, en detalle

El servidor revisa en este orden y se detiene en lo primero que falla; ese es el motivo que ves:

1. **El mod está en la clasificación.** Lo están todos, también el juego base.
2. **La sala se creó como competitiva.**
3. **Una forma con un ganador que se pueda leer:** un 1v1, o dos lados iguales de 2 o 3. Un todos
   contra todos o lados desparejos no puntúan.
4. **Hubo una sala**, y **todos los del reporte estaban en ella** cuando empezó la partida.
5. **Los tiempos cuadran:** la partida duró al menos **3 minutos**; la duración informada está a
   menos de **2 minutos** de las horas de inicio y fin; el inicio no está más de **5 minutos** en el
   futuro; el reporte tiene como mucho **7 días**.
6. **Alguien ganó:** un resultado de 1 o 0 para algún jugador (guardado como ≥ 0.999 o ≤ 0.001). Un
   0.5 significa «no se pudo leer», nunca un empate.

Después de eso hay cuatro filtros más: la misma grabación nunca puntúa dos veces (se reconoce por su
huella); la regla de **cuenta nueva** deja la partida sin puntuar cuando se cumplen **las tres
cosas** a la vez: una de las dos cuentas tiene menos de **7 días**, la partida duró menos de **10
minutos** y los dos rivales comparten red (se compara con un hash de un solo sentido de la
dirección, que se guarda 30 días; mira `PRIVACY.md`), y los compañeros de equipo nunca cuentan; los
lados jugados tienen que coincidir con los de la sala; y una partida de equipos espera la lectura
del otro lado.

#### Qué hora cuenta

- **La fecha de una partida es el momento en que su reporte llegó al servidor**, no cuando empezó ni
  cuando terminó. Esa fecha decide cuánto había crecido tu RD, los días del antifarmeo, las rachas y el
  orden del historial.
- **Una partida que puntúa tarde conserva su fecha, pero parte de la puntuación que tienes ahora.** Si
  jugaste otra en el medio, las dos se aplicaron en el otro orden, y eso puede cambiar unos pocos puntos.
  El reloj de la inactividad nunca retrocede: se queda con tu partida más reciente.
- **Lo que te juegas en la sala usa el RD de ese momento.** Tu RD sigue creciendo mientras juegas: en una
  partida larga la cifra final puede variar un punto.

#### Abandono, en detalle

Solo en una sala competitiva **1v1**, y solo cuando la grabación no pudo decir quién ganó: una
grabación que lo dice siempre manda. Un abandono decide la partida cuando se cumple **todo** esto:

- la conexión del jugador con la sala se cortó al menos **5 minutos** después de que el anfitrión
  presionara Empezar, no volvió, y llevaba al menos **90 segundos** caída cuando llegó el resultado
  (el launcher se reconecta solo; un corte de un momento no es irse);
- el otro jugador se quedó;
- alguna lectura de esa partida tiene **huella de grabación**: sin una grabación real en ningún
  lado no se decide nada, y eso es lo que impide inventar partidas abriendo una sala y esperando;
- esos dos jugadores no tuvieron otra partida decidida así en las últimas **24 horas**.

Cerrar solo el juego nunca decide nada: en un 1v1 los dos juegos terminan juntos, así que los
tiempos se ven iguales después de una huida y después de un final normal.

#### Fallos del juego, en detalle

Un fallo anula un 1v1 puntuado cuando el juego del **perdedor** se cerró por un fallo y el launcher
lo comprobó con cuatro señales:

1. Windows registró un **Application Error** (evento 1000) del juego dentro del tiempo de la
   partida;
2. la grabación del propio perdedor **no tiene final**;
3. el launcher no cerró el juego por su cuenta;
4. el código de salida, cuando se puede leer, es un **estado de fallo** (`0xC0000000` o mayor,
   salvo `0xFFFFFFFF`, que es lo que deja un cierre forzado).

Solo anula —nadie gana por un fallo—, **una vez por jugador cada 24 horas**, y nunca en un torneo.
Si el que falla es el ganador, no cambia nada.

#### Partidas decididas después

- Una partida guardada sin resultado se puede decidir después con **la lectura de cualquiera de los
  dos jugadores**, aunque la sala ya no exista. Siempre puedes reconocer tu propia derrota; una
  lectura solo te da una **victoria** si la huella de su grabación coincide con la que ya estaba
  guardada para esa partida.
- Si el anfitrión nunca informó la partida (lo cerró todo en medio de la partida), el servidor puede
  **crearla** a partir de las lecturas de los jugadores. Reconocer tu derrota alcanza; reclamar una
  victoria necesita un segundo testigo: el servidor tiene que haber visto a tu rival irse pasando los
  límites de arriba. Una partida creada así queda marcada como deducida y se **deshace** si después
  aparece una grabación con huella de esa partida que dice lo contrario.

#### Devoluciones y recálculo

- Cuando se sanciona a un jugador con devolución, los puntos que perdiste contra él en partidas
  puntuadas vuelven, sumados por tabla, en un solo aviso. Solo se mueve tu **puntuación**: tu RD y tu
  cuenta de partidas quedan como estaban.
- Alcanza a los rivales, no a los compañeros del sancionado, y lo que ganaste contra él no se quita. Dos
  sanciones de la misma cuenta nunca pagan dos veces la misma partida.
- **Cada puntuación es determinista**: el servidor puede volver a calcular toda la historia a partir
  de las partidas guardadas, por orden de fecha, y llegar exactamente a los mismos números. Así se
  recalcularon una vez todas las partidas anteriores cuando llegó este sistema.
- **Deshacer una partida es volver a calcularlas todas.** Una actualización no se puede invertir, así que
  cuando un resultado se corrige o se anula, el servidor recalcula toda la tabla en orden. Cualquier
  puntuación posterior a esa partida puede moverse un poco, también la de quienes no la jugaron.

#### El rendimiento en torneos, en detalle

El ELO R con el que tus resultados esperados suman lo que de verdad conseguiste:

```
Σ E(R, rival i) = tus victorias           E como en «Una partida, paso a paso»,
                                          con la puntuación y el RD de cada rival en esa partida
```

No hay una fórmula directa, así que el servidor encuentra R partiendo 60 veces por la mitad un intervalo,
entre el promedio de tus rivales − 400 y + 400. Ejemplo, todos con un RD de 70: le ganas a un 1600 y a un
1700 y pierdes con un 1750. Tu rendimiento es **1810**: con ese ELO, 2 victorias de 3 es exactamente lo
esperado.

- Si las ganaste todas no hay respuesta (ningún ELO espera un 100 %), así que es el promedio + 400, con
  un «+». Tres victorias contra 1550, 1620 y 1588 dan **1986+**. Si las perdiste todas, el promedio − 400.
- En un torneo por equipos cada rival es el otro lado: su puntuación media y su RD combinado.

#### Los destacados, en detalle

- **El mes** va del día 1 a las 06:00 UTC al día 1 siguiente a las 06:00 UTC, para que la última noche
  del mes en América cuente dentro de él.
- Solo cuentan las partidas **puntuadas**, de las dos tablas. La subida y la racha van por tabla.
- **La subida** es tu puntuación después de tu última partida del mes menos la que tenías antes de la
  primera, contando solo las jugadas después del posicionamiento. Hacen falta 5. Quien tiene su ELO en
  privado no aparece.
- **La sorpresa** compara la puntuación media de los dos lados antes de la partida, y necesita que todos
  los que jugaron hayan terminado el posicionamiento.
- Cada tarjeta guarda los cinco primeros.

#### Partida rápida: con quién te empareja

La partida rápida mira tu puntuación de 1v1, también cuando buscas casual, y lo que pediste (con puntos,
casual o ambas), tu mod y su versión.

| Llevas esperando | Rivales que aceptas |
|---|---|
| 0–30 s | ±150 de ELO |
| 30–60 s | ±250 |
| 60–90 s | ±350 |
| 90–120 s | ±450 |
| más de 2 min | cualquiera |

- **Los dos tienen que aceptar la diferencia**, cada uno según su propia espera. Quien está en
  posicionamiento acepta a cualquiera desde el principio.
- Entre las parejas que encajan, primero va la de menor diferencia; si dos son iguales, la de quien lleva
  más tiempo esperando.
- Una partida rápida con puntos es un 1v1 competitivo normal: los mismos puntos y las mismas reglas.

#### Cómo cambiaron las reglas

| Fecha | Launcher | Cambio |
|---|---|---|
| 3 de octubre de 2026 | 1.0.15 | Este sistema: posicionamiento, una tabla de Equipos aparte, antifarmeo y devoluciones. Se recalcularon todas las partidas anteriores |
| 6 de octubre de 2026 | 1.0.15h | Cuentan todos los mods, también el juego base. Antes, solo Wars of Liberty |
| 9 de octubre de 2026 | 1.0.16 | Las grabaciones de partidas competitivas se suben, para descargarlas durante un año |
| 19 de noviembre de 2026 | 1.1.0 | La sala dice qué te juegas y el resultado dice por qué. La puntuación en posicionamiento solo la ve su dueño, y la tuya puede ser privada. Los inactivos salen de la tabla a los 30 días. Rendimiento en torneos |
| 21 de diciembre de 2026 | 1.2.0 | La insignia es un rango fijo de ELO. Antes era una parte de la tabla (el 10 % de arriba era Soberano, hasta el 25 % Imperial, el 45 % Industrial, el 70 % Fortalezas), así que se movía cuando jugaban otros. Los inactivos salen de la tabla a los 60 días. Medallas |

Las fórmulas y las constantes del motor no cambiaron desde el 3 de octubre de 2026.

#### Dónde está el código

El servidor es público: [wol-launcher-lobby-node](https://github.com/Gorgorito12/wol-launcher-lobby-node).
Cada regla está en su propio archivo, con sus pruebas al lado:

| Regla | Archivo |
|---|---|
| Las fórmulas y las constantes | [`src/elo/glicko2.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/glicko2.ts) |
| Una partida: motor, antifarmeo y límites juntos | [`src/elo/outcome.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/outcome.ts) |
| Antifarmeo | [`src/elo/antifarm.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/antifarm.ts) |
| Qué se lee y se guarda de cada partida | [`src/elo/ladder.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/ladder.ts) |
| Volver a calcular todo | [`src/elo/replay.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/replay.ts) |
| Qué partidas cuentan | [`src/elo/ratability.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/ratability.ts) |
| Posicionamiento, insignias y rachas | [`placement.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/placement.ts), [`ages.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/ages.ts), [`streaks.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/streaks.ts) |
| Lo que te juegas en la sala | [`src/elo/stake.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/elo/stake.ts) |
| Rendimiento en torneos | [`src/tournaments/performance.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/tournaments/performance.ts) |
| Destacados | [`src/stats/highlights.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/stats/highlights.ts) |
| Partida rápida | [`src/matchmaking/pairing.ts`](https://github.com/Gorgorito12/wol-launcher-lobby-node/blob/main/src/matchmaking/pairing.ts) |

El launcher nunca calcula una puntuación: muestra la que envía el servidor.
