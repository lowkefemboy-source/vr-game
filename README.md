# vr-game: RIPPS (Meta Quest 3)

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
  shoulder, yank the head fast to pull the spine out with it, gouge out an eye, tear the belly open and pull
  the guts out, or grab the body with both hands and pull it apart: it stretches, tears and rips in half, with a
  real cross-section on both halves (spine, ribs, lungs, heart, guts), strings of tissue that stretch and snap,
  and organs spilling out.
- **Right stick:** turn (snap, smooth or off).
- **Computer at the spawn:** point your index finger (trigger released) and press its keys to join a room, set
  your name, fur colour and turning, vote for the next game mode and map, and pick monster or gorilla (Casual only).

## Maps

- **School:** an abandoned school at night, made in Blender with baked lighting and dying lights.
- **Forest:** a foggy forest clearing under the moon.
- **Big Forest:** a huge (280 m) old-growth forest at dusk, made in Blender: a low golden sun glowing through the
  fog, groves and sunny glades with light shafts, firs, giant red-barked trees you can climb (one hollow), leaning
  and dead trees, moss on rocks, logs and branches, fern beds, glowing mushrooms, fireflies and drifting dust, a
  creek with a plank bridge, a ruined cabin, an abandoned campsite, a hollow log, a rock cave and a watchtower.

## The mine (under the Big Forest)

Walk into the dark doorway at the back of the Big Forest's rock cave and you're in a mine far below.
- **Mine ore:** punch glowing veins in the rock (later, with pickaxes from the tool table) until they crack and
  drop pieces: coal, iron, gold, crystals, rubies, diamonds, fossils and old bones. Reach for a piece to put it in
  your backpack. Harder ores need a better pickaxe. Mined-out veins grow back.
- **Crusher:** press its big red button to crush your backpack into money. Its screen shows what each ore paid, and
  your money counts up.
- **Stash chest:** keep ore safe with the PUT and TAKE buttons. Crawlers only take what's in your backpack.
- **Shop:** buy the next pickaxe, a bigger backpack, the head lamp (the deep parts are dark) and levels. The level
  board shows what each level opens: the crystal caves, the lava depths with a lava river, and the deep.
- The screens are real game UI with the actual 3D items turning on them. Your money and backpack also show on your
  left wrist while you're in the mine.
- **Saving:** progress is saved on the headset. The save is written whole each time, and only one player ever gets
  a piece of ore, so nothing can be copied.
- **Monster lab:** life-size statues of the four monsters you can buy, and a touch board with a card for each.
  BUY needs mine level 5 and the money; WEAR picks one you own; TRY 1 MIN lets anyone be that monster for a minute,
  free. The computer's MONSTER page also switches between the monsters you own (OPTION 3).

## The monsters

When you're the monster you can be the horned beast everyone has, or one you bought in the mine:
- **RIPSAW** (chainsaw arm): a creature sewn together from many bodies, with an engine and two smokestacks on his
  back. Hold the trigger to run the chain; hold it against a head or arm to saw it off.
- **QUAKE** (hammer fists): black lava rock glowing through the cracks, his fists locked in stone hammer blocks.
  Punch hard to burst heads and send arms flying; he breaks rock too, up to gold-pickaxe ore.
- **BORER** (drill arm): a starved miner from the deep, still wearing his helmet lamp. Hold the trigger to spin the
  drill; it bores through bodies and through any ore in the mine.
- **STALKER** (giant claws): a lean hunter in black shell armour with six glowing eyes. Fast swipes slice parts
  clean off; the claws still grab.
The chainsaw and the drill replace a hand, so that hand can't grab. Other players see and hear your weapon running.

## Owner menu (test tools)

Hold **Y (left) and B (right) together for 2 seconds** to open or close it. The first time on a headset it asks for
the PIN (**7319**, set at the top of `OwnerMenu.cs`); after that the headset is remembered (LOCK MENU forgets it).
It gives money, the top mine level, the best gear, all four monsters, a backpack of diamonds, switches you between
monster and gorilla and between monsters, and takes you into or out of the mine or back to the start.
**To remove it, delete the folder `Assets/Gorilla/Scripts/Owner`.** Nothing else in the game uses it.

## Game modes (multiplayer)

The room votes on the computer: press a number on the MODE page and an option on the MAP page. The first vote starts
a 20 second countdown; the most votes win (a tie is random). The result starts at once, or after the round if one
is being played, and if another map wins, everyone in the room moves there together.

- **Casual:** pick gorilla or monster yourself (MONSTER page). In the other modes the game picks the monster.
- **Infection:** one monster; whoever gets their head ripped off becomes a monster too. Last gorilla standing wins.
- **Hunt:** one monster has 3 minutes to rip every gorilla's head off at least once.
- **Shapeshifter:** like hunt, but nobody knows who it is: it looks like a gorilla and clicks the right stick to turn
  into the monster and back, as often and for as long as it likes.

## Project

- Unity 6000.5.4f1, built-in render pipeline, OpenXR.
- The game is in `Assets/Gorilla/` (scripts, editor build tools, scenes). Models and the Blender scripts that make the
  gorilla, the monsters and the school are in `Ape_PlayerModel/`. The four buyable monsters come from
  `Ape_PlayerModel/monster_blender/monsters.py` (one run per monster:
  `blender -b Ape_PlayerModel.blend -P monster_blender/monsters.py -- saw <out> <textures> [preview.png]`, also
  `hammer`, `drill`, `claws`); `MonsterSetup` imports them, and `GorillaShots.MonsterShots` takes their pictures.
- Rebuild the scenes, bake lighting and make the APK from the command line:
  `Unity.exe -batchmode -quit -projectPath . -buildTarget Android -executeMethod SchoolSetup.PreviewAndBuild`
- Check how things look without a headset (Unity closed; each exits by itself; don't pass `-quit`):
  `-executeMethod GorillaShots.ForestPass -shotDir <folder>` rebuilds the Big Forest and saves views of it, and
  `-executeMethod GorillaShots.GoreShots -rebuildNpc -shotDir <folder>` tears the gore gorilla in half in play mode
  and photographs it. The gore textures come from `Ape_PlayerModel/gore_tex/make_gore_tex.py`.
- **The mine** is made by `Ape_PlayerModel/cave_blender/build_cave.py` (Blender, headless) and put under the Big
  Forest by `Assets/Gorilla/Editor/CaveSetup.cs`. Its screen icons come from `Ape_PlayerModel/gore_tex/make_mine_ui.py`.
  `-executeMethod GorillaShots.CaveLookPass -shotDir <folder>` builds it and saves views of the cave, every screen and
  the items. `-executeMethod GorillaShots.CaveTest` plays its rules (mining, backpack, crusher, stash, shop) in play
  mode and logs PASS or FAIL for each.
- **Multiplayer** uses Photon Fusion 2 (shared mode): on the computer's ROOM page type a code and press ENTER,
  or OPTION 1 for a public room. Other players show up as gorillas or monsters in their colours, and the monster
  can tear their heads and arms off (pull, squeeze, punch or axe); you grow back after a few seconds.
  The Photon SDK and App ID are not in this repo: import the Fusion 2.1 SDK from photonengine.com, then set your
  App ID with `-executeMethod GorillaNetSetup.SetAppIdFromArgs -photonAppId YOUR-APP-ID`.
- **Voice chat** runs over the same Fusion connection (no extra SDK or App ID). The microphone is cut into 20 ms
  pieces, squeezed to a quarter of their size (IMA ADPCM) and sent only while you talk. Each player's voice plays
  from their head. Every gorilla's and monster's jaw opens with their voice, and their eyes pop while they
  scream; your own shows in the mirror. Code in `Assets/Gorilla/Scripts/Voice/`. `-executeMethod
  GorillaShots.AvatarShots` photographs the faces, and `-executeMethod GorillaShots.MapShots` photographs every map.

## Credits

Bone cracks, crunches and rips: "Free Gore Foley Sound Pack" by icysoap,
https://icysoap.itch.io/free-gore-foley-sound-pack. Everything else is original. See `Assets/Gorilla/CREDITS.txt`.
