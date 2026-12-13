# 0019 — Persian digits as a font choice, building default with a per-user override, text always Western

- **Status:** accepted
- **Date:** 2026-12-13
- **Deciders:** Project owner
- **Requirements:** R-0018, R-0003, R-0001

## Context

The plan let each user choose Western or Persian digits, and the client converted digit characters (`PersianDigits.ToPersian`) before showing numbers. Converted text is copied, searched and pasted with Persian code points, every formatter has to remember the conversion, and the same screen looks different from one user to the next. While reviewing the M1 prototypes, the owner asked for the administrator to set the building's digit style, for each user to be able to override it, and for the choice to change only how digits look.

The bundled Vazirmatn variable font has a stylistic set, `ss01`, that draws the Western digits U+0030–U+0039 with Persian shapes. This was checked in Chromium against real Persian digits.

## Options considered

1. **Digits converted to Persian characters** (the earlier plan, per user). Good: works with any font. Bad: two forms of every number in the text, conversions spread through formatting code, copied numbers carry Persian code points.
2. **Digits drawn by the font (`font-feature-settings: "ss01"`), text always Western.** Good: one form of every number in the page, in copies, in inputs and in tests; no conversion code. Bad: the shapes depend on the font, so text outside Vazirmatn (other fonts, exported files, messenger chats) shows Western digits.

Who chooses: the building alone (one look for everyone), or a building default that each user may override (the pattern already used for language, calendar and currency unit).

## Decision

Option 2, with a building default and a per-user override (owner's choice). The administrator sets the building's digit style (Western or Persian; set first in the setup wizard, changed in the building settings). Each user may override it in their own settings; an empty preference follows the building default. The client always writes Western digits. When the effective style is Persian, it turns on `ss01` for Vazirmatn on the whole page, inputs included. Input still accepts Persian and Arabic digits and normalises them to Western (R-0018 AC-4).

## Consequences

The per-user preference from step 1.4 (`UserAccount.PreferredDigits`, `Digits` in the preference contracts, null meaning the building default) stays as it is. Step 1.5 removes the character conversion in `MoneyText` and `UiLanguage.Digits` and puts the font feature on the page root from the effective style. Text produced outside the web page (PDF statements, shared images, messenger messages and exports) shows Western digits unless that output uses Vazirmatn with `ss01` too; each such output decides when it is built. Phone numbers, codes and amounts are the same characters everywhere they are copied to. Outputs shared with others (shared images) follow the building default.
