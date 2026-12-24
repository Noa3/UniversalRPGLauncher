# EasyRPG provenance

UniversalRPG is a clean implementation. It does **not** contain code from the EasyRPG Player (GPL-3.0).

## liblcf (MIT)

Field ids, field defaults and enum values of the RPG Maker 2000/2003 data formats were read from the
**liblcf** CSV descriptions (`generator/csv/fields.csv`, `enums.csv`, `flags.csv`), checked at commit
`2df84eb9dc9ce239dc0627763f7e4c92e9a2aabb` of <https://github.com/EasyRPG/liblcf>.

- License: MIT, `COPYING` in that repository, "Copyright (c) 2014-2026 liblcf authors". The README of liblcf states
  "released under the MIT License". The MIT notice is reproduced in `THIRD_PARTY_LICENSES.md` for these data descriptions.
- What was used: field and enum numbers and defaults only (for example `Enemy.actions` 0x2A, `State.restriction`,
  `TroopPageCondition.flags` bit order, `Skill.state_effects` 0x2A, rank fields 0x20/0x22/0x48/0x4A).
- What liblcf does not say: how values behave in a battle (damage, order of actions, what an action condition's
  parameters mean). Those parts are written from public descriptions and are marked as approximations in
  `docs/COMPATIBILITY.md` and in the code.

Every field id used was also checked against the pinned TestGame databases in `project/tests/fixtures/easyrpg-testgame`.

## EasyRPG Player (GPL-3.0)

Not used as a source. Older comments in the repository that mention it are references to behaviour, not copied code;
the open comparison is tracked in `docs/PRODUCTION_PLAN.md` (M2).
