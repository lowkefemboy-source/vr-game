# Gorilla Player Model (original, rigged, recolourable fur)

A slim, legless, long-armed gorilla for arm-swinging VR games, built in Blender 5.2.
It is an **original design**. It is not a copy of GILLA's monkey or any other game's character.

## Files

| File | What it is |
|---|---|
| `Ape_PlayerModel.blend` | Main Blender file: rig, posing controls, studio lights and camera. Textures are packed inside. |
| `Ape_PlayerModel.fbx` | Full-quality model for Unity (about 28.5k triangles including eyes and teeth) |
| `Ape_PlayerModel_Quest.fbx` | Lighter version for Quest (8,500 triangles), same rig and materials |
| `Ape_PlayerModel.glb` | glTF version for other engines. The fur shows grey until you tint it. |
| `ApeFurColor.cs` | Unity script that changes the fur colour in game |
| `textures/` | 2048×2048 maps (Eye is 1024×1024) |
| `renders/` | Preview images |

## Materials (slot order)

| Slot | Material | Colour changes? | Base texture |
|---|---|---|---|
| 0 | `Ape_Fur` | **Yes**: material colour × grey fur texture | `Ape_FurGray.png` |
| 1 | `Ape_Skin` | No: face, ears, hands, lips, mouth | `Ape_SkinAlbedo.png` |
| 2 | `Ape_Eye_Mat` | No | `Ape_Eye.png` |
| 3 | `Ape_Teeth_Mat` | No | (plain off-white) |

Both body materials also use `Ape_Normal`, `Ape_MetallicSmoothness` and `Ape_AO`.
The default fur colour is **#684735** (brown).
`Ape_Albedo.png` and `Ape_FurMask.png` are extras: the full default colour in one texture, and a fur mask (R = fur) for custom shaders.

## Unity setup

1. Copy the whole `Ape_PlayerModel` folder (FBX, `textures/`, `ApeFurColor.cs`) into `Assets/`.
2. In the model's Import Settings, open the **Rig** tab and set **Animation Type: Generic**. Humanoid needs legs, so it won't work here.
3. Set up the materials (URP Lit or Standard):
   - **Ape_Fur**: Base Map `Ape_FurGray`, Base Colour `#684735`
   - **Ape_Skin**: Base Map `Ape_SkinAlbedo`, Base Colour white
   - On both:
     - Normal Map: `Ape_Normal`. Set its Texture Type to *Normal map*.
     - Metallic Map: `Ape_MetallicSmoothness`, with Smoothness source set to *Metallic Alpha*.
     - Occlusion: `Ape_AO`
   - Eyes: `Ape_Eye` with smoothness about 0.9. Teeth: off-white with smoothness about 0.7.
4. Changing the fur colour in game. Use either option:
   - **Script**: add `ApeFurColor` to the gorilla, then call `SetFurColor(color)`, or `SetFurColor09(r, g, b)` for 0–9 sliders.
     It changes only the fur slot, and each player can have their own colour (it uses a MaterialPropertyBlock).
     For multiplayer, sync the colour and call `SetFurColor` on every client.
   - **Existing colour script**: `renderer.material.color = c` also works, because the fur is material slot 0.
5. VR hookup (typical gorilla-locomotion setup):
   - Make the `head` bone follow the headset.
   - Put an Animation Rigging **Two Bone IK** on `upper_arm` → `forearm` → `hand` for each side, with the controllers as targets.

## Specs

- About 1.24 m tall, 1.88 m arm span, real-world scale (1 unit = 1 m)
- 46 deform bones: `root > hips > spine > chest > neck > head > jaw, eye.L/R`,
  `shoulder > upper_arm > forearm > hand > thumb/index/middle/ring/pinky _01-_03` on each side
- At most 4 bone influences per vertex, weights normalised

## Posing in Blender

Select **Ape_Rig**, then:

- **Object Properties → Custom Properties**
  - `grip_L` / `grip_R`: 0 = open hand, 1 = fist
  - `mouth_open`: opens the jaw
- **Pose Mode**
  - Move `hand_ik.L` / `hand_ik.R` to place the hands (arm IK).
  - Move `elbow_pole.L` / `elbow_pole.R` to aim the elbows.
  - Move `eye_target` to change where the eyes look.
- **Fur colour**: open `Ape_Fur_Mat` and change the **Fur Color (change me)** node.
- Press F12 to render.
