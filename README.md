# VOIVR

A mixed reality Unity application for Meta Quest 3 that aims to realistically insert virtual objects into the environment, using Meta's Passthrough Camera API and Depth API.

![VOIVR screenshot](voivr_image.png)

---

## Overview

VOIVR captures the passthrough camera and depth sensor on the Meta Quest 3 to:

- Model the real environment with **voxels**
- Estimate **camera noise** adaptively
- Estimate **light intensity** from lamps
- Cast **virtual shadows** onto the environment

---

## Requirements

- **Headset:** Meta Quest 3
- **Unity:** 2022.5.52

---

## Setup

1. Clone the repository
2. Open the project in Unity
3. Open `Assets/Scenes/VoivrMain.unity`
4. Build and deploy to a Meta Quest 3 device

---

## Model Credits

| Model | Creator |
|---|---|
| Iron Man Rig | Darth Iron (Sketchfab) |
| Office Chair | abhisina (Sketchfab) |
| Telescope | Francesco Coldesina (Sketchfab) |
| Spider Plant | sauti (Sketchfab) |
| Kettle | 3D-Luminos (CGTrader) |

See [`ModelCredits.csv`](ModelCredits.csv) for full source links.

---

## License

See [`LICENSE`](LICENSE).
