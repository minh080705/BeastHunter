# Credits & asset licenses

## License scope

| What | License |
|---|---|
| Source code — `Assets/Scripts`, `Assets/Editor`, `Assets/Tests`, `blender/scripts`, `Tools`, `.github` | [MIT](LICENSE) |
| Original art — hunter character, rifle / bow / arrow (`blender/`, `Assets/Art/Characters`, `Assets/Art/Weapons`), UI sprites (`Assets/Art/UI`), generated materials / textures | © 2026 Minh — all rights reserved |
| Third-party packages (below) | their own Asset Store licenses — **not included in this repository** |

## Third-party packages (import into `Assets/ThirdParty/`)

Get them from the [Unity Asset Store](https://assetstore.unity.com) (search by publisher) and place them at exactly these paths —
the editor builders look prefabs up by path.

| Publisher | Package | Path | Used for |
|---|---|---|---|
| ithappy | Animals FREE | `Assets/ThirdParty/ithappy/Animals_FREE` | deer, horse, tiger |
| RedCambala | Wild Boar | `Assets/ThirdParty/RedCambala/Animals/WildBoar` | boar |
| Blink | Stylized Bear | `Assets/ThirdParty/Blink/Art/Animals/Stylized/Bear` | bear |
| BluBlu Games | Low Poly Forest Mini Pack | `Assets/ThirdParty/BluBlu Games/Low Poly Forest Mini Pack` | background mountains |
| Pandazole | Ultimate Pack (Nature Environment) | `Assets/ThirdParty/Pandazole_Ultimate_Pack` | trees, bushes, rocks, grass |
| Lux Art Studios | Vegetation Stylized Pack | `Assets/ThirdParty/Vegetation_Stylized_Pack_ByLuxArtStudios` | stylised coloured trees / bushes |

The repository only contains materials, prefabs and scenes that **reference** these packages (plus URP conversions of
their materials), never their source meshes, textures or animations.

## Audio

| File (`Assets/Audio/`) | Source | License |
|---|---|---|
| `SFX/GunShot.wav` | [Pixabay](https://pixabay.com/sound-effects/) | [Pixabay Content License](https://pixabay.com/service/license-summary/) |
| `SFX/BowShot.wav` | [Pixabay](https://pixabay.com/sound-effects/) | [Pixabay Content License](https://pixabay.com/service/license-summary/) |
| `SFX/ScopeZoomIn.wav` | [Pixabay](https://pixabay.com/sound-effects/) | [Pixabay Content License](https://pixabay.com/service/license-summary/) |
| `SFX/Reload.wav` | [Pixabay](https://pixabay.com/sound-effects/) | [Pixabay Content License](https://pixabay.com/service/license-summary/) |
| `SFX/AnimalHit.wav` | [Pixabay](https://pixabay.com/sound-effects/) | [Pixabay Content License](https://pixabay.com/service/license-summary/) |
| `Music/Music1.ogg` | [Pixabay](https://pixabay.com/music/) | [Pixabay Content License](https://pixabay.com/service/license-summary/) |

All audio was downloaded from Pixabay (free for commercial use, attribution not required) and normalised with
`Tools/prepare_sfx.py`; the files are included only as part of the game, not offered as a standalone sound library.

## Tools

Developed with [Claude Code](https://claude.com/claude-code) (Anthropic) as an AI pair programmer. CI by [GameCI](https://game.ci).
