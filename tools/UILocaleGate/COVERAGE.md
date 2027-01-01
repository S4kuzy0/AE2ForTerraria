# Localization triage (2027-01-02, private candidate)

Scope: all top-level `AE2ForTerraria/UI/*.cs`, excluding backend and network strings. The unit is a source literal *piece*, not a count of buttons/bugs. Audit snapshot: previous local private commit `c4d76442d62e32bb630f95ff6ce3068e5792093f`.

| Source role | Before (64 files) | After (65 files) |
|---|---:|---:|
| User-visible untranslated text pieces | 167 | 93 |
| Internal category icon identity (not displayed) | 12 | 0 |
| HelpBody fallback through an existing key | 35 | 35 |
| Intentional locale-selected number units | 4 | 4 |
| Internal diagnostic logs | 2 | 2 |
| **Total scanner findings** | **220** | **134** |

Browser categories were the largest high-frequency source of untranslated navigation: 66 displayed nodes, plus 12 internal Chinese-key icon routes. The storage contents window had 8 untranslated pieces (sort choices, order hints, interaction instructions and permission failure). Both scopes now use actual localization keys; category identity and UI behavior are not tied to display text.

The remaining 93 are not ignored. Priority: wireless bridge (26), drop collector (22), drive storage (8), recipe panel (7), recent browser history (6), crafting CPU extra pages (6), boss-order panel (6), with the remaining 12 spread across nine files. See the detailed inventory for file/line evidence.

The 35 HelpUIState pieces form `HelpFallback` and feed `ModText.Format("HelpBody",...)`; existing English and Chinese catalogues both include keys {0}–{3}. The fallback and actual Chinese prose differ slightly in three lines' wording/spacing, but all four format positions match. Four UIFormat pieces are the number units 京/兆/亿/万, emitted only when game culture name begins with zh. Two SearchUIState pieces are Logger.Info diagnostics. Do not mechanically remove any of these as translation bugs.

Reproduce after building the locale checker:

```
python -B tools/UILocaleGate/inventory.py --ref c4d7644
python -B tools/UILocaleGate/inventory.py --json
python -B tools/CategoryLocaleFixture/run.py
python -B tools/checkkeys.py
```
The reviewed inventory is site-specific; changes in either value or line are returned as `needs_review` rather than silently deemed safe. No actual GUI sizing or network behavior is inferred from this audit.
