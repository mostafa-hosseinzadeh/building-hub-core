# 0019 — Persian digits as a building-wide font choice, text always Western

- **Status:** accepted
- **Date:** 2026-12-13
- **Deciders:** Project owner
- **Requirements:** R-0018, R-0003, R-0001

## Context

The plan let each user choose Western or Persian digits, and the client converted digit characters (`PersianDigits.ToPersian`) before showing numbers. Converted text is copied, searched and pasted with Persian code points, every formatter has to remember the conversion, and the same screen looks different from one user to the next. While reviewing the M1 prototypes, the owner asked for one building-wide choice that changes only how digits look.

The bundled Vazirmatn variable font has a stylistic set, `ss01`, that draws the Western digits U+0030–U+0039 with Persian shapes. This was checked in Chromium against real Persian digits.

## Options considered

1. **Per-user digit style, characters converted** (the earlier plan). Good: each user chooses. Bad: two forms of every number in the text, conversions spread through formatting code, copied numbers carry Persian code points.
2. **Building-wide digit style, characters converted.** Good: one look. Bad: the same conversion problems.
3. **Building-wide digit style applied by the font (`font-feature-settings: "ss01"`), text always Western.** Good: one form of every number in the page, in copies, in inputs and in tests; no conversion code. Bad: the shapes depend on the font, so text outside Vazirmatn (other fonts, exported files, messenger chats) shows Western digits.

## Decision

Option 3 (owner's choice). The administrator sets the digit style in the building settings (Western or Persian; set first in the setup wizard). The client always writes Western digits. When the style is Persian, it turns on `ss01` for Vazirmatn on the whole page, inputs included. Users have no digit preference. Input still accepts Persian and Arabic digits and normalises them to Western (R-0018 AC-4).

## Consequences

Step 1.5 removes the per-user digit preference: `UserAccount.PreferredDigits` and its column, `Digits` in the preference contracts. It also removes the character conversion in `MoneyText` and `UiLanguage.Digits` and puts the font feature on the page root. Text produced outside the web page (PDF statements, shared images, messenger messages and exports) shows Western digits unless that output uses Vazirmatn with `ss01` too; each such output decides when it is built. Phone numbers, codes and amounts look the same everywhere they are copied to.
