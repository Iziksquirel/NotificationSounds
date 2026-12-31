# Notification Sounds

A [ChaosGate](https://github.com/dotChaosGate/ChaosGate) plugin for .hack//Epitaph. It plays one of the game's own sounds when you get a party invite, a tell or a Member Address card request, a different one for each. Only you hear it.

Each one can be turned on or off in the plugin's settings, or in the game under Social > Notifications. With [AddOns Menu](https://github.com/Iziksquirel/AddOnsMenu) they are also under **AddOns**.

## How it works

- **Sounds:** calls the game's own "play common effect" function, the one its menus use for their clicks. No sound files are included.
- **Party invites and card requests:** reads the game's list of open requests, which the game already shows you. Only the other player's id is read, to tell a new request from an old one.
- **Tells:** counts the chat lines on the Tell channel that someone else sent. The message is not read.
- **Social menu:** adds one entry and a page with the three switches.
- Nothing is accepted, answered or automated, and no login data or server address is read.

Instructions are replaced with `GameMemory.PatchCode` by jumps to blocks written with `GameMemory.WriteCodeCave`. Turning the plugin off restores all of them. No game files are changed.

- [`Game.cs`](NotificationSounds/Game.cs) has the three small blocks for sounds, requests and tells, with each instruction explained. Their places are found by signature.
- [`social_menu.asm`](dev/social_menu.asm) is the source of the menu's machine code in `SocialMenuCode.cs`, and [`build_menu.py`](dev/build_menu.py) assembles it. [`test_menu.py`](dev/test_menu.py) runs the game's menu functions with it in an emulator.

Made for client 0.1.825a as updated on December 31, 2026. The menu entry is added only if the game code it relies on is exactly as in that version. After a game update it can be missing while the settings still work. If something else is not found, the plugin says so in its settings.

## Build

With the .NET 8 SDK, against a ChaosGate checkout or an install:

```
dotnet build NotificationSounds -c Release -p:ChaosGateRepo=<full path to a ChaosGate checkout>
dotnet build NotificationSounds -c Release -p:ChaosGateFramework=<ChaosGate install>\framework
```

## License

[MIT](LICENSE)
