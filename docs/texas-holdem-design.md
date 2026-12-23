# Texas Hold'em for Schedule I: design

**Goal:** a proper no-limit Texas Hold'em table in the casino that is fun alone and better with a friend.

**Who for:** mostly two people in co-op. It has to work alone too, so regulars fill the empty seats.

## Not goals
- Tournaments, spectating, typed chat (there are four quick lines), poker in other places.
- Protection against a friend with a modified game. The host's game deals, and cards other players hold are sent but never shown.

## Approaches considered
1. **A phone app for poker.** Easiest, but not "in the casino".
2. **Change the blackjack table into poker.** Reuses networking, but breaks blackjack and is limited to its rounds.
3. **A new table of its own, with the rules in the mod and small shared messages between players.** Most work, but it doesn't touch the game's own tables. *Chosen.*

## What the player sees
- An oval table with five chairs in a private room upstairs, which is closed and empty in the normal game. Up to four players sit there while the casino is open (4pm to 5am).
- Walk up, "Play poker". The first player to sit picks the stakes, and everyone picks a buy-in between 20 and 100 big blinds, up to the cash they carry:

  | Blinds | Buy-in |
  |---|---|
  | $5 / $10 | $200 to $1,000 |
  | $25 / $50 | $1,000 to $5,000 |
  | $50 / $100 | $2,000 to $10,000 |

- Camera over the table, the game's own cards, chips for bets, and a screen in the style of the game's blackjack one: names, chips, pot, and Fold / Check or Call / Raise with a slider / All in. It also names your current hand ("Two pair, kings and fours").
- Leave any time. Leaving during a hand folds it.

## Rules that matter
- Normal no-limit rules: blinds, minimum raises, side pots, split pots, heads-up blinds, a short all-in doesn't reopen the betting, bets nobody can call come back.
- 30 seconds to act, then it checks or folds for you. Twice in a row and you're stood up.
- **Money:** real cash. It changes at the end of each hand by what you won or lost, so quitting or a crash in the middle of a hand costs nothing and duplicates nothing. Running out means you stand up and can buy in again.
- **The regulars play fair:** they only know their own cards and the table. Each has a style: careful, loose, pushy, bluffer, or calls everything.
- **No money printer:** each regular buys in at most twice a day. When they're all broke the table is empty until tomorrow, though two real players can go on alone.

## Co-op
- The host's game shuffles, deals and decides. Others send what they want to do and get the table back.
- Every message has a table id and a number, so nothing counts twice and nothing old counts at all.
- Everyone needs the same version, otherwise the table stays closed with a message that says why.
- A player who leaves the game is folded and stood up.

## Parts
- `src/Core`: cards, one hand, the regulars' decisions, the table (seats, timing, money list) and messages. No game code, tested on its own.
- `src/Mod`: the table model, people, cards and chips, camera, screen, cash and the co-op link.
