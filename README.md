# SHIFT-SIFT

This is ShiftKey, a small Windows tool that enters publicly posted Gearbox SHiFT codes in the SHiFT menu of the Borderlands games. You start it with a hotkey, and an overlay on top of the game shows its progress. There is also a website mode for console players.

It only uses the keyboard and mouse. It does not touch the game's files or memory, never signs in to SHiFT, and never sees your password.

## Before you use it

- **Your account is at risk.** Take-Two's [terms](https://www.take2games.com/legal/) cover its games and SHiFT, restrict scripts and bots, and allow it to suspend accounts. Typing the codes does not change that. Use this at your own risk.
- **It has not been tested in the real games.** It has only been tested with simulated windows and input, not on real Windows or in any of the games. Watch the first few codes.
- **It cannot see whether a code worked.** Every code it enters is marked as used, even if the game turned it down. The **Used codes** button puts a code back.
- **The game must run in borderless or windowed mode.** The overlay cannot draw over exclusive fullscreen.

## Set up

1. On GitHub, choose **Code > Download ZIP** and unzip the whole folder somewhere permanent, such as Documents.
2. Double-click `Start ShiftKey.cmd`. It builds the program with the C# compiler that comes with Windows, so there is nothing to install. Windows may warn about a downloaded file: choose **More info**, then **Run anyway**.
3. Set the game to borderless or windowed.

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

2. Press **Ctrl+Shift+F9**. The first time in each game, ShiftKey asks you to point at three things and press the hotkey each time: the code box, the redeem button, and the button that closes the game's answer. The first code is entered while you do this.
3. Press the hotkey once more and it enters the rest by itself. Press it again to pause.

It stops if you switch windows, and carries on with the same code next time. If the clicks land in the wrong place, pause and choose **Teach menu again**. If the game is slow, raise the waiting time in **Settings**.

**Ctrl+Shift+F10** shows or hides the overlay. Drag it by any empty spot.

## On the website

Use this for consoles, and for New Tales from the Borderlands.

1. Choose **Website** in the overlay, and pick your games and platforms in **Settings**.
2. On the [SHiFT rewards page](https://shift.gearboxsoftware.com/rewards), click the code box and press the hotkey.
3. ShiftKey types one code, waits, presses Enter, and tells you which game and platform to choose on the page. Click the code box and press the hotkey again for the next code.

## Codes

- **Update codes** downloads the latest lists. Until you press it, ShiftKey uses the lists it has saved.
- Each code is remembered per game and platform, so it is not entered twice in the same place.
- **Repeat last** enters the last code again.
- To add your own codes, put them one per line in a file named `my-codes.txt` in this folder.
- Many listed codes have no expiry date, so expect some to be dead.

Settings and used codes are kept on your PC in `%LOCALAPPDATA%\ShiftKey`. ShiftKey also writes the merged list to `codes.csv` in this folder. That file shows which codes you have entered, so Git is set to ignore it, along with `my-codes.txt`.

## Where the codes come from

The codes are collected by the community. Thanks to:

- [MentalMars](https://mentalmars.com/tag/shift-codes/), read through [ugoogalizer/autoshift-codes](https://github.com/ugoogalizer/autoshift-codes)
- [Code Vault](https://code-vault.celo.workers.dev/), for Borderlands 4
- [Orcicorn's SHiFT code archive](https://shift.orcicorn.com/), read through [jauderho/shift-codes](https://github.com/jauderho/shift-codes) and not updated since 2023

This repository does not include a copy of the lists, because MentalMars does not give a licence to republish them. ShiftKey downloads them from the sources above.

This is an unofficial project, not connected to Gearbox, 2K or Take-Two.
