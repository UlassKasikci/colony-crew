# Colony Crew — First Light on Veyra

A first-person co-op colony survival game for 1–8 players (Unity 6, **HDRP**). Earth sends your crew to the alien planet **Veyra** to build humanity's first colony and report back. You chop the glowing forest, build a base, research technology, mine three caves, meet 15 alien species, and survive nights, meteor showers, spore storms and the Blood Moon. Along the way you uncover what happened to **ARK-1**, the mission Earth says never existed. It ends with a choice.

## Graphics and physics (v0.2)

* **HDRP renderer:** physically based sky with an alien tint, volumetric clouds that cast shadows, volumetric fog with god rays and headlamp light shafts, 4K sun shadows with contact shadows and micro-shadowing, SSAO, screen-space reflections, an HDRP water surface on the lake, auto-exposure (your eyes adapt in caves), ACES tonemapping, TAA, bloom, film grain and a real night sky of stars.
* **Photoscanned world** (Poly Haven, CC0): quiver trees, searsia and island trees with hue-shifted alien foliage, real boulders and cliffs, grasses, ferns, succulents and flowers, and industrial props around the base. The ground is HDRP LayeredLit with four scanned layers (rock, alien turf, forest floor, sand) blended by biome. Every photoscan has automatic mesh LODs (`MeshLodUtility`), and small ground cover is culled at distance.
* **Physics** at 0.73 g: felled trees topple and bounce, rocks and ore shatter into tumbling fragments, meteor shockwaves throw debris, props and players, loose crates and barrels can be shoved, debris floats on the lake, hard landings hurt, and the rover is a 1.4-tonne rigidbody on four suspension wheels.
* Characters, creatures and base modules are still stylized Quaternius models (no realistic CC0 equivalents exist), with HDRP PBR materials.

## How to play

Everything works with just a MacBook trackpad and keyboard. A mouse is optional.

| Key | Action |
|---|---|
| WASD / Shift / Space | move, sprint, jump (hold Space in the air with a Jetpack) |
| Trackpad or **arrow keys** | look around (sensitivity in the Esc menu) |
| **hold F** (or click) | cut trees, drill rock and ore, shoot (Blaster), use a Medkit |
| **hold Q** (or right-click) | scan a creature for the Xenodex (+DATA) |
| E | deposit at the Lander, open the bench/lab/uplink (E again closes), enter caves, feed creatures, drive the rover |
| hold E / hold X | repair a damaged building / recycle it (50% refund) |
| B | build menu: R rotates, F places, Q or Esc cancels |
| 1-3 | Multitool, Blaster, Medkit |
| Tab | colony panel: Xenodex, ARK-1 logs, controls |
| V / L / G / Esc | 3rd person, headlamp, wave, pause (shows the invite code) |

**Core loop:** gather into your backpack, deposit at the Lander into shared colony storage, and build. Oxygen refills only inside the blue rings (Lander, Oxygen Generators, Habitat Pods, the lift in each mine). Scanning creatures, analysing new samples and reading logs gives DATA, which you spend at the Research Lab. Earth directives at the top of the screen walk you through 16 steps of story.

**Problems you'll face:** nights with Nightstalker and Skitterwing raids on your buildings, meteor showers (they damage buildings but leave rare Meteorite ore), spore storms (oxygen drains twice as fast), equipment malfunctions, Glimmerkin stealing from storage at night, solar power dying at sunset, an earthquake, the Blood Moon, and the Hive Mother with her Rift Leviathan in the Deep Rift.

## Playing with friends

* **Same Wi-Fi:** one player clicks **LAN HOST**; the others type the host's IP (shown bottom-right in game) and click **LAN JOIN**. This works now.
* **Over the internet (invite code):** this uses Unity Relay, which is free but needs a one-time link to your Unity account:
  1. Open this project folder in Unity Hub (Unity 6000.4.6f1).
  2. Go to **Edit → Project Settings → Services**, choose your organization, and click **Create project ID** (or link an existing one).
  3. On cloud.unity.com, open that project and turn on **Relay** and **Lobby** under Multiplayer (both have a free tier).
  4. Rebuild with **Tools → Colony Crew → Build Mac App**.

  After that, **HOST ONLINE GAME** shows a 6-letter code in the pause menu, and friends type it next to **JOIN**.
  * No link yet? A VPN such as Tailscale or ZeroTier lets friends use LAN JOIN with the host's VPN IP.
* **Windows friends:** in Unity Hub, go to **Installs → 6000.4.6f1 → Add modules** and add **Windows Build Support (Mono)**. Then run **Tools → Colony Crew → Build Windows**. The output goes to `~/Desktop/ColonyCrew_Windows/`.
* **Mac friends:** zip `ColonyCrew.app` and send it. The first launch needs right-click → Open, because the app isn't signed.

The host's colony autosaves every 45 s and when you leave. Use **HOST · CONTINUE COLONY** to carry on. Each player's gear is saved by player name.

## Code map (`Assets/Scripts`)

| File | What it does |
|---|---|
| `Def.cs` | all content: resources, nodes, 16 buildings, 16 research nodes, gear, 16 creatures, Earth directives, ARK-1 logs, shop |
| `Game.cs` | boot, camera, hosting/joining (Relay sessions, LAN, solo), menu camera, prefs |
| `World.cs` / `Mines.cs` | deterministic world from one seed: heightfield, painted ground mesh, forest, lake, landmarks, gatherable nodes; three cave interiors |
| `Colony.cs` / `Sim.cs` | server-authoritative colony: NetworkLists for resources, buildings, depleted nodes, meteorites; clock, power, production, events, quests, save/load |
| `Creatures.cs` | server creature AI (wander/flee/territorial/hostile/boss/worker bots), 10 Hz snapshot RPC, client views |
| `PlayerNet.cs` / `PlayerOwner.cs` | networked astronaut: owner-side FPS controller, tools, scanning, building ghost, O2/HP, revive, sleep |
| `Rover.cs` | drivable rover; ownership moves to the driver |
| `Sky.cs` + `Assets/Shaders` | gradient sky, ringed planet, stars, sun/moon, fog, post-processing, bioluminescence |
| `Ui.cs` / `UiPanels.cs` | uGUI built in code: HUD, menu, build/craft/research/uplink/colony/ending panels |
| `Art.cs`, `Crystal.cs`, `Fx.cs`, `Sfx.cs` | model loading and HDRP material templates, generated crystals, particles, synthesized audio |
| `Phys.cs` | falling trees, shattering rocks, shockwaves, buoyancy, pushable props |
| `Editor/CrewSetup.cs` | HDRP asset, material templates, layered ground, **Bake Photoscans** (Poly Haven glTF → prefabs with HDRP materials, alien variants, mesh LODs) |
| `Bot.cs` | automated tests |

## Testing flags

```
ColonyCrew.app/Contents/MacOS/Colony\ Crew -autoplay -lan -shotdir DIR -autotime 300   # host plays through every system + screenshots
ColonyCrew.app/Contents/MacOS/Colony\ Crew -autojoin 127.0.0.1 -name Friend             # a client that joins and logs what it sees
ColonyCrew.app/Contents/MacOS/Colony\ Crew -gallery [-quick] -shotdir DIR               # photographs every building/creature + landscapes
-daylen 600   # day length in seconds (default 600)
```

Build from the terminal (Unity Hub open and signed in):
`Unity -batchmode -quit -projectPath . -executeMethod ColonyCrew.EditorTools.CrewSetup.BuildMac`

## Photoscans not in this repository

The Poly Haven photoscans (about 1.3 GB: trees, rocks, cliffs and ground textures) are not stored here. They live in `Assets/Resources/M/P`, `Assets/Art/Ground` and the baked `Assets/Generated` folder. Download the glTF assets from polyhaven.com into `Assets/Resources/M/P`, then run **Tools > Bake Photoscans** in the Editor to rebuild them. The code, the Quaternius models and every other system are included.

## Art credits

Photoscanned trees, rocks, plants, props, ground textures and the night-sky HDRI are CC0 from **Poly Haven** (polyhaven.com). Characters, creatures and base modules are CC0 by **Quaternius** (Ultimate Space Kit, Stylized Nature MegaKit, Sci-Fi Essentials Kit, Modular Sci-Fi MegaKit, Animated Mech Pack, Cute Animated Monsters), downloaded from OpenGameArt. Licenses are in `Licenses/`. Crystals, ground textures, sky and all sounds are generated in code.
