# Texas Hold'em for Schedule I

A mod for [Schedule I](https://store.steampowered.com/app/3164500/Schedule_I/) that opens a private poker room upstairs in the casino. Play against the regulars, alone or with your friends in co-op.

This is an unofficial fan-made mod. It isn't made or supported by the game's developer.

**Status: 0.4.3 is a test version.** It's been played in the game with one player. Co-op is built in and passes its tests outside the game, but hasn't been tried with two real players yet. Back up your saves first. **On game version 0.4.9 the table only works from 0.4.2 on,** so everyone needs this one.

## How it works

- **Go upstairs in the casino** and through the door under the POKER ROOM sign, while the casino is open (4 PM to 5 AM). Look at the table or a chair and press **E**.
- **Pick your stakes** and how many chips to buy with your cash:

  | Blinds | Chips |
  |---|---|
  | $5 / $10 | $200 to $1,000 |
  | $25 / $50 | $1,000 to $5,000 |
  | $50 / $100 | $2,000 to $10,000 |

- **Poker night:** the fourth button, once a day. Everyone pays $5,000, nobody can buy more chips, and the last one sitting takes all $20,000. Blinds start at $50 / $100 and go up every 4 hands. The lights go down and the cash sits on the table. If a friend is in the game, the table waits up to 45 seconds for them to sit down. Once it starts, others can only watch, and it goes on after closing time until someone wins. Get up early and your $5,000 is gone.
- **Normal no-limit Texas Hold'em:** two cards each, five on the table, best five-card hand wins. The screen tells you what you have, and side pots and split pots are worked out for you.
- **Your turn lasts 30 seconds.** After that you check if you can, and fold if you can't. Miss two turns in a row (four on a poker night) and you lose your chair, with your chips turned back into cash.
- **Your cash changes at the end of every hand,** by what you won or lost.
- **Eight regulars,** six of them each day, up to three at the table with you. Each plays differently: some fold a lot, some bluff, some call anything. They only bring so much money. Clean them all out and they'll be back the next day.
- **Read their faces.** Each regular has a small habit that shows up more when they're bluffing, so watch them before you call a big bet. It's a hint, never proof.
- **Table talk:** the regulars chat, and you have four quick lines of your own that everyone at the table sees.
- **Buy a round of drinks** for 3 big blinds, and the regulars play looser for the next 8 hands.
- **Add chips** without getting up. In the middle of a hand, they arrive when it's over. If you lose everything, you have 12 seconds to add chips before you lose your chair.
- **Show my chances** is a button that shows how often your hand would win. It only counts cards you can see.
- **Your record** (hands, wins, money and biggest pot) is shown when you sit down, unless you're playing with a friend.
- **Leave with Esc** whenever you like. Right-clicking doesn't make you leave. In the middle of a hand, that folds it and you lose what you've already bet.
- **In co-op,** up to four players can sit at the same table and the regulars fill the other chairs. The first player to sit down picks the stakes. Players can go on alone if the regulars run out of money.

The table is run by the host's game, which sends the cards to everyone's game. Nothing on screen shows you another player's cards before the end of the hand, but someone who tampers with their game could look. Play with people you trust.

## Install

Everyone in the game needs the same version of all of these. If your versions differ, the table tells the player who joined when they look at it. The host can see it in `MelonLoader\Latest.log`. You need the normal Steam version of the game (not the `alternate` beta branch).

1. Install [MelonLoader](https://github.com/LavaGang/MelonLoader/releases) 0.7.3.
2. Install [S1API (Forked)](https://github.com/ifBars/S1API/releases) **3.3.0** by copying its `Mods`, `Plugins` and `UserLibs` folders into your Schedule I folder. This is the version it was tested with on game version 0.4.9.
3. Put [`TexasHoldem.dll`](download/TexasHoldem.dll) in the `Mods` folder.

If you already play with [VIP Orders](https://github.com/vitiuaprevot/Schedule1-VIPOrdersMod), you only need step 3.

Versions before 0.3.1 also needed `SteamNetworkLib.dll` in `UserLibs`. This one doesn't.

## Settings

Start the game once with the mod, close it, and open `UserData\MelonPreferences.cfg` in the game folder. Under `[TexasHoldem]`:

- `Sounds` (normally `true`): card and chip sounds at the table
- `ShowOdds` (normally `false`): your chance of winning, same as the button at the table
- `Record`: your results so far. Empty it to start over
- `TestKeys` (normally `false`): **F3** takes you to the poker room, and pressing it again anywhere in the room takes you downstairs. It works for both players. **Shift+F3** also lets you play another poker night today, if you're the host

Saves are in `%USERPROFILE%\AppData\LocalLow\TVGS\Schedule I\Saves`.

## What changed

- **0.4.3:** the test key that takes you to the table turns you towards it again.
- **0.4.2:** works with game version 0.4.9. Pressing E at the table does something again, the room is no longer dark, and the cards that won stand out again.
- **0.4.1:** easier to read: name tags, the button bar and the box to sit down are no longer see-through, and the compass no longer runs through the pot.
- **0.4.0:** poker night, a winner-takes-all game for $20,000. Bug fixes for payouts, table talk, your record and joining a friend's table.
- **0.3.2:** bug fixes. Right-clicking no longer throws you out of a hand. Regulars only think about the money they can really win. Bets nobody called always come back, and "Split" is only shown for real ties. Long names and hands fit on the screen, buttons go away as soon as you've used them, and being arrested or knocked out gets you up from the table properly.
- **0.3.1:** bug fixes. Co-op never connected; the mod now uses the game's own lobby and no longer needs SteamNetworkLib. Leaving in the middle of a hand charges you straight away, and gives back any bet nobody called. A round of drinks lasts 8 full hands. The table no longer gets stuck when everyone's all in and someone leaves.
- **0.3.0:** bluffing habits, table talk, rounds of drinks, adding chips at the table, your chances and your record. There's also a sign downstairs, and more time to buy back in after losing everything.
- **0.2.0:** the table moved from the casino floor to its own room upstairs, with fewer people around it. Your cards and the table's cards are shown large on the screen, the cards that won light up, people no longer shake in their chairs, and cards and chips slide, flip and spin.
- **0.1.0:** first version.

## What's planned

- A real co-op test, then fixes for whatever it turns up.

## Build it yourself

You need a recent .NET SDK, the .NET 6 runtime, and the game with everything above installed. Start the game once first, so MelonLoader can create the files the build needs.

```
dotnet build src/TexasHoldem.csproj -c Release
```

Run the tests (they don't need the game, but they do need .NET 10):

```
dotnet run --project tests
```
