# vr-game: Gorilla Gore VR (Meta Quest 3)

A Unity VR horror game for Quest 3. You move like a gorilla: push your hands against the floor and walls to run,
climb and jump. Play as a gorilla, or as the bigger monster, the only one who can rip, crush, punch and chop the
gorilla NPC. Contains gore.

## Play it

Download `GorillaTest.apk` from the [latest release](../../releases/latest) and sideload it on a Quest 3 with
developer mode on (SideQuest, or `adb install -r GorillaTest.apk`). It installs as **Gorilla Test**.

## Controls

- **Move:** put your hands on any surface and push.
- **Grip:** grab. As the monster, pull a head or arm far enough and hold it there to rip it off.
- **Monster moves:** squeeze the head with both hands to crush it, punch hard, swing a fire axe at the neck or
  shoulder, yank the head fast to pull the spine out with it, gouge out an eye, or tear the belly open and pull
  the guts out.
- **Right stick:** turn (snap, smooth or off).
- **Computer at the spawn:** point your index finger (trigger released) and press its keys to join a room, set
  your name, fur colour, turning, the game mode, monster or gorilla, and the map.

## Maps

- **School:** an abandoned school at night, made in Blender with baked lighting and dying lights.
- **Forest:** a foggy forest clearing under the moon.
- **Big Forest:** a huge (280 m) foggy old-growth forest at dusk, made in Blender: firs, giant red-barked trees
  you can climb (one hollow), dead snags, mossy logs and boulders, ferns and glowing mushrooms, a creek with a plank
  bridge, a ruined cabin, an abandoned campsite, a hollow log, a rock cave and a watchtower.

## Game modes (multiplayer, MODE page)

- **Casual:** pick gorilla or monster yourself.
- **Infection:** one monster; whoever gets their head ripped off becomes a monster too. Last gorilla standing wins.
- **Hunt:** one monster has 3 minutes to rip every gorilla's head off at least once.
- **Shapeshifter:** like hunt, but nobody knows who it is: it looks like a gorilla and can turn into the monster for
  15 seconds at a time (click the right stick).

## Project

- Unity 6000.5.4f1, built-in render pipeline, OpenXR.
- The game is in `Assets/Gorilla/` (scripts, editor build tools, scenes). Models and the Blender scripts that make the
  gorilla, the monster and the school are in `Ape_PlayerModel/`.
- Rebuild the scenes, bake lighting and make the APK from the command line:
  `Unity.exe -batchmode -quit -projectPath . -buildTarget Android -executeMethod SchoolSetup.PreviewAndBuild`
- **Multiplayer** uses Photon Fusion 2 (shared mode): on the computer's ROOM page type a code and press ENTER,
  or OPTION 1 for a public room. Other players show up as gorillas or monsters in their colours, and the monster
  can tear their heads and arms off (pull, squeeze, punch or axe); you grow back after a few seconds.
  The Photon SDK and App ID are not in this repo: import the Fusion 2.1 SDK from photonengine.com, then set your
  App ID with `-executeMethod GorillaNetSetup.SetAppIdFromArgs -photonAppId YOUR-APP-ID`.

## Credits

Bone cracks, crunches and rips: "Free Gore Foley Sound Pack" by icysoap,
https://icysoap.itch.io/free-gore-foley-sound-pack. Everything else is original. See `Assets/Gorilla/CREDITS.txt`.
