# SHIFT-SIFT

This is ShiftKey, a small Windows tool that enters publicly posted Gearbox SHiFT codes in the SHiFT menu of the Borderlands games. You start it with a hotkey, and an overlay on top of the game shows its progress. There is also a website mode for console players.

It only uses the keyboard and mouse, and looks at the game's picture on screen. The pictures are not saved. It does not touch the game's files or memory, never signs in to SHiFT, and never sees your password.

## Before you use it

- **Your account is at risk.** Take-Two's [terms](https://www.take2games.com/legal/) cover its games and SHiFT, restrict scripts and bots, and allow it to suspend accounts. Typing the codes does not change that. Use this at your own risk.
- **It has not been tested in the real games.** It has only been tested with simulated windows and input, not on real Windows or in any of the games. Watch the first few codes.
- **It judges results by colour alone.** During setup you show it where the game's answer appears. Blue there means the code passed and red means it failed. It cannot tell why a code failed, and it can misread a screen, so check the game if a result looks wrong.
- **The game must run in borderless or windowed mode.** The overlay cannot draw over exclusive fullscreen.

## Set up

1. If an older ShiftKey is running, right-click its key icon near the clock and choose **Exit**.
2. On GitHub, choose **Code > Download ZIP** and unzip the whole folder somewhere permanent, such as Documents.
3. Double-click `Start ShiftKey.cmd`. It builds the program with the C# compiler that comes with Windows, so there is nothing to install. Windows may warn about a downloaded file: choose **More info**, then **Run anyway**.
4. Set the game to borderless or windowed.

The code lists are downloaded the first time you start entering codes, so you need an internet connection then.

## In the game

1. Open the game's code box:

   | Game | Where the code box is |
   |---|---|
   | Borderlands 4 | SHiFT > Rewards, from the main or pause menu |
   | Borderlands 3 | Social menu > SHiFT tab |
   | Borderlands 2 | Extras > SHiFT Codes > SHiFT Code |
   | Borderlands: The Pre-Sequel | Extras > SHiFT > SHiFT Codes |
   | Borderlands: Game of the Year Enhanced | Extras > SHiFT |
   | Tiny Tina's Wonderlands | Load a character, then Social menu > SHiFT tab |
   | Godfall | Pause menu > Redeem SHiFT Code |

2. Press **Ctrl+Shift+F9**. The first time in each game, ShiftKey enters the first code while it learns the menu. For each step, press the hotkey, drag a box on the picture of the game, and choose **Use this box**. Drag a corner to resize the box, or its middle to move it.
   1. **The code box.**
   2. **The redeem button.** Or choose **Enter does it**.
   3. **The game's answer.** Press the hotkey while the answer is showing, then box its red or blue part tightly. The picture stays still, so it does not matter if the answer fades. If the game shows no colour, choose **It shows no colour**.
   4. **The button that closes the answer.** Or choose **Nothing to close**.
3. Press the hotkey once more and it enters the rest by itself. Press it again to pause.

ShiftKey clicks the middle of each box. **Teach menu again** starts from the boxes you already have. If you used version 3, it asks for a new setup in each game, because the answer's place is new.

ShiftKey picks the game from the window in front. The arrows in the overlay show how many codes each game has left. To enter codes for a game in its own menu, open that game.

**Other games' codes** is a switch in the overlay, off by default. Turn it on to enter codes for any game in the code box of the game that is running. That game's own codes go first, and the arrows let you pick one game's codes instead. 2K says that [some codes are game-specific](https://support.2k.com/hc/en-us/articles/35189381997075-Redeeming-a-SHiFT-Code), but not whether one game's code box takes another game's codes, so try one code first. Results are saved for the game you entered the code in, so a code that fails there is still offered in its own game.

It stops if you switch windows, and carries on with the same code next time. If the clicks land in the wrong place, pause and choose **Teach menu again**.

**Ctrl+Shift+F10** shows or hides the overlay. Drag it by any empty spot. **Hide** only puts the overlay away. **Close** stops any run and quits ShiftKey.

### Passed, failed and unknown

| Result | What ShiftKey saw | What happens to the code |
|---|---|---|
| Passed | Blue | Not entered again |
| Failed | Red | Skipped from then on, until you choose **Retry failed** |
| Unknown | Neither | Not entered again, unless you put it back with **Used codes** |

- **Other colours:** if the answer has a different colour, ShiftKey asks you once whether it means passed or failed, and remembers that for the game.
- **Why codes fail:** red can mean dead, already redeemed, that the code is for another game, or that SHiFT wants you to slow down.
- **Automatic pause:** ShiftKey pauses after 5 codes in a row without a pass. You can change that number in **Settings**. Wait a while before you use **Retry failed**.
- **Slow games:** ShiftKey waits 5 seconds for the answer, and up to twice that while nothing shows. You can change this in **Settings** too.

## On the website

Use this for consoles, and for New Tales from the Borderlands.

1. Choose **Website** in the overlay. Use the arrows to pick one game or **All games**, or tick several in **Settings**. Pick your platforms in **Settings** too.
2. On the [SHiFT rewards page](https://shift.gearboxsoftware.com/rewards), click the code box and press the hotkey.
3. ShiftKey types one code, waits, presses Enter, and tells you which game and platform to choose on the page. Click the code box and press the hotkey again for the next code.

## Codes

- **Update codes** downloads the latest lists, and says so if one of them could not be reached. Until you press it, ShiftKey uses the lists it has saved.
- Each code is remembered per game and platform, so it is not entered twice in the same place.
- **Repeat last** enters the last code again, and **Used codes** lets you put any code back.
- In website mode ShiftKey does not look at the result, so every typed code counts as used.
- To add your own codes, put them one per line in a file named `my-codes.txt` in this folder.
- Many listed codes have no expiry date, so expect some to be dead.

Settings and used codes are kept on your PC in `%LOCALAPPDATA%\ShiftKey`. ShiftKey also writes the merged list to `codes.csv` in this folder. That file shows which codes you have entered and their results, so Git is set to ignore it, along with `my-codes.txt`.

## Where the codes come from

The codes are collected by the community. Thanks to:

- [MentalMars](https://mentalmars.com/tag/shift-codes/), read through [ugoogalizer/autoshift-codes](https://github.com/ugoogalizer/autoshift-codes)
- [Code Vault](https://code-vault.celo.workers.dev/), for Borderlands 4
- [Orcicorn's SHiFT code archive](https://shift.orcicorn.com/), read through [jauderho/shift-codes](https://github.com/jauderho/shift-codes) and not updated since 2023

This repository does not include a copy of the lists, because MentalMars does not give a licence to republish them. ShiftKey downloads them from the sources above.

This is an unofficial project, not connected to Gearbox, 2K or Take-Two.
