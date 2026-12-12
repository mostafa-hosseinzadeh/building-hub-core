using BuildingHub.Application.Statements;

namespace BuildingHub.Infrastructure.Tests.Statements;

/// <summary>Synthetic statements for rendering tests. No real building, person or amount.</summary>
internal static class SampleStatements
{
    public static StatementDocument Persian(int rowCount = 6)
    {
        string[][] rows =
        [
            ["۱۴۰۴/۰۱/۰۱", "مانده از سال قبل", "", "", "۲٬۵۰۰٬۰۰۰"],
            ["۱۴۰۴/۰۱/۰۵", "شارژ ثابت فروردین ۱۴۰۴", "۱٬۵۰۰٬۰۰۰", "", "۴٬۰۰۰٬۰۰۰"],
            ["۱۴۰۴/۰۱/۱۲", "پرداخت — کارت به کارت", "", "۴٬۰۰۰٬۰۰۰", "۰"],
            ["۱۴۰۴/۰۲/۰۵", "شارژ ثابت اردیبهشت ۱۴۰۴", "۱٬۵۰۰٬۰۰۰", "", "۱٬۵۰۰٬۰۰۰"],
            ["۱۴۰۴/۰۲/۱۸", "سهم قبض آب (همراه بانک)", "۳۸۰٬۰۰۰", "", "۱٬۸۸۰٬۰۰۰"],
            ["۱۴۰۴/۰۲/۲۰", "پرداخت نقدی به مدیر", "", "۱٬۰۰۰٬۰۰۰", "۸۸۰٬۰۰۰"],
        ];
        var all = Enumerable.Range(0, rowCount).Select(i => (IReadOnlyList<string>)rows[i % rows.Length]).ToList();
        return new StatementDocument(
            RightToLeft: true,
            BuildingName: "ساختمان نمونه",
            Title: "صورت‌حساب واحد ۷ — ساکن",
            Subtitle: "از ۱۴۰۴/۰۱/۰۱ تا ۱۴۰۴/۰۲/۳۱ · مبالغ به ریال",
            Columns:
            [
                new("تاریخ", 1.1f, false),
                new("شرح", 2.6f, false),
                new("بدهکار", 1.2f, true),
                new("بستانکار", 1.2f, true),
                new("مانده", 1.2f, true),
            ],
            Rows: all,
            TotalRow: ["", "جمع", "۳٬۳۸۰٬۰۰۰", "۵٬۰۰۰٬۰۰۰", "۸۸۰٬۰۰۰"],
            Footer: "تهیه‌شده در ۱۴۰۵/۰۹/۲۰ · بیلدینگ‌هاب");
    }

    public static StatementDocument English() => new(
        RightToLeft: false,
        BuildingName: "Sample Building",
        Title: "Statement for unit 7 — resident",
        Subtitle: "2025-03-21 to 2025-05-21 · amounts in rials",
        Columns: [new("Date", 1.1f, false), new("Description", 2.6f, false), new("Debit", 1.2f, true), new("Credit", 1.2f, true), new("Balance", 1.2f, true)],
        Rows:
        [
            ["2025-03-21", "Opening balance", "", "", "2,500,000"],
            ["2025-03-25", "Fixed charge, Farvardin 1404", "1,500,000", "", "4,000,000"],
            ["2025-04-01", "Payment by علی رضایی", "", "4,000,000", "0"],
        ],
        TotalRow: ["", "Total", "1,500,000", "4,000,000", "0"],
        Footer: "Prepared on 2026-12-11 · BuildingHub");
}
