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
  shoulder, or yank the head fast to pull the spine out with it.
- **Right stick:** turn (snap, smooth or off).
- **Computer at the spawn:** press its keys with your finger to set your fur colour, turning, monster or gorilla,
  and the map.

## Maps

- **School:** an abandoned school at night, made in Blender with baked lighting and dying lights.
- **Forest:** a foggy forest clearing under the moon.

## Project

- Unity 6000.5.4f1, built-in render pipeline, OpenXR.
- The game is in `Assets/Gorilla/` (scripts, editor build tools, scenes). Models and the Blender scripts that make the
  gorilla, the monster and the school are in `Ape_PlayerModel/`.
- Rebuild the scenes, bake lighting and make the APK from the command line:
  `Unity.exe -batchmode -quit -projectPath . -buildTarget Android -executeMethod SchoolSetup.PreviewAndBuild`
- Multiplayer (room codes and public rooms on the computer) is not built yet.

## Credits

Bone cracks, crunches and rips: "Free Gore Foley Sound Pack" by icysoap,
https://icysoap.itch.io/free-gore-foley-sound-pack. Everything else is original. See `Assets/Gorilla/CREDITS.txt`.
