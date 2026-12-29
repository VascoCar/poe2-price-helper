# Third-party code, data and licences

The full licence texts are in `licenses/`. All five projects are MIT.

| Project | Commit | What we use |
| --- | --- | --- |
| [saxe78/poe2pricer](https://github.com/saxe78/poe2pricer) | `50bcf45` | `src/PriceHelper.Core/Ritual/` (icon comparison, measurements), `data/catalog`, `data/ui`, one test picture |
| [Dev-Jahn/poe2-ritual-checker](https://github.com/Dev-Jahn/poe2-ritual-checker) | `7c16291` | The original of poe2pricer's icon comparison, `recognition-model.json`, Ritual test pictures |
| [Denzeriko/RuneHelper](https://github.com/Denzeriko/RuneHelper) | `093d932` | `src/PriceHelper.Core/Expedition/` (ported from C++), `data/expedition`, Expedition test pictures |
| [Exiled Exchange 2](https://github.com/Kvan7/Exiled-Exchange-2) | `a025aeb` | `data/modifiers.tsv`: wordings of modifiers and their numbers on the trade site, packed from its `stats.ndjson`; the trade site's names for item kinds |
| [Velopack](https://github.com/velopack/velopack) | 1.2.161 | Installer and updates |

Item names, item pictures and pieces of the game's interface belong to Grinding Gear Games and are **not** covered by the MIT licences.
`data/expedition/combinations.json` was made from the [Runeshape Combinations page of poe2db](https://poe2db.tw/Runeshape_Combinations), turned into JSON. poe2db offers its wiki content under [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/), so this file is under the same licence and not for commercial use.
