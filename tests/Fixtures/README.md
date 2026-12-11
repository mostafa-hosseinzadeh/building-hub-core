# Test fixtures

Samples used by parser and import tests (R-0013). **Every file here is anonymised.** Never commit real bank data: card numbers, account numbers, names, deposit IDs or serial numbers of real people.

## How the samples were made (2026-12-11)

The owner provided real SMS messages and a statement export from the building's Bank Mellat account. They contain private data, so **no value from them is stored here**. The fixtures copy only their **structure**: column order, header spelling, number formats, digit styles and description patterns. Every value is synthetic:

- Card numbers keep a real public bank prefix (first 6 digits) followed by random digits; account numbers, serial numbers and deposit IDs are random.
- Amounts, balances, dates, times, bill payment IDs and POS terminal numbers are generated. Balances chain correctly inside each block.
- Names are placeholders (`حسن نمونه`, `استان نمونه`).

Never commit real bank data, card or account numbers, names or real amounts and dates from a real account.

## Bank Mellat SMS (`Sms/`)

```text
حساب<10-digit account, Western digits>
واریز<amount>        (deposit)   or   برداشت<amount>   (withdrawal)
مانده<balance after the transaction>
YY/MM/DD-HH:MM       (Solar Hijri, two-digit year: 05 = 1405; Tehran time)
```

- Amounts in rials with comma thousands separators, Western digits.
- No reference number. Matching relies on account, direction, amount, balance after, and date and time.

## Bank Mellat statement export (`BankImport/mellat-statement-sample.csv`)

CSV, UTF-8, comma separated, one header row, rows in date order. Columns, left to right:

| # | Header | Meaning | Format |
| --- | --- | --- | --- |
| 1 | مانده | Balance after the transaction | quoted, comma thousands separators, Western digits |
| 2 | مبلغ گردش بستانکار | Credit to the account = **deposit** | same; `0` when none |
| 3 | مبلغ گردش بدهکار | Debit to the account = **withdrawal** | same; `0` when none |
| 4 | شرح | Description | Persian text, truncated to a fixed width, may contain double spaces and Persian digits |
| 5 | واریز کننده/ ذیتفع | Payer or beneficiary | card number (16 Persian digits, sometimes with a trailing `.`), account number (10 Persian digits), `پوز <terminal>`, a company or person name, or empty |
| 6 | شماره سریال | Serial (trace) number | Western digits |
| 7 | شناسه واریز | Deposit ID | Western digits; `0` when none |
| 8 | کد حسابگری | Accounting code | `240203` card operations, `2402` account operations |
| 9 | شعبه | Branch | text |
| 10 | زمان | Time | `HH:mm:ss`, Tehran |
| 11 | تاریخ | Date | Solar Hijri `yyyy/MM/dd` |
| 12 | رديف | Row number | the header uses the Arabic letter ي (U+064A), so headers must be normalised (ي→ی, ك→ک) before matching |

Description patterns seen (used for direction checks and category suggestions):

| Pattern | Direction | Meaning |
| --- | --- | --- |
| `واریز به کارت متمرکز از کارت شتاب …`, `کارت به کارت …` (credit), `واریز بابت انتقال وجه ملت …`, `ح بانک ملت …` (credit) | deposit | a payment from a resident or owner; the payer's card or account is in column 5 |
| `انتقال موجودی حساب مازاد <account>` | deposit | transfer from the linked surplus account |
| `برداشت قبض آب(همراه بانک)شماره<payment id>`, `آب` | withdrawal | water bill → suggest category Water (5100) |
| `برداشت قبض برق(همراه بانک)شماره<payment id>`, `برق` | withdrawal | electricity bill → suggest category Electricity (5120) |
| `برداشت از کارت متمرکز به کارت شتاب`, `کارت به کارت از <last4> همراه بانک ملت`, `برداشت بابت انتقال وجه ملت …`, `ح بانک ملت از کارت …` (debit) | withdrawal | card or account transfer to someone (often the manager, a contractor or a reimbursement) |
| `خرید از پوز …` | withdrawal | card purchase at a shop terminal |
| `حواله همراه بانک بابت` | withdrawal | mobile-banking transfer to a named person |

Observations:
- Transfer withdrawals often include a bank fee in the amount (for example 3,006,000 = 3,000,000 + 6,000; 1,200,300 = 1,200,000 + 300).
- The bill payment ID starts with the bill amount in thousands of rials (for example a payment ID starting `۲۷۵۰` for a bill of 2,750,000).
- The balance column lets the importer check continuity: balance(previous) + credit − debit = balance.

The sample has 55 rows in blocks; the balance chain breaks on purpose at rows 13, 19, 26, 27, 28 and 55 to test continuity warnings.
