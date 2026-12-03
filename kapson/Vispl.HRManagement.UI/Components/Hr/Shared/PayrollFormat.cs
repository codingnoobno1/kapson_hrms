using System.Globalization;

namespace Vispl.HRManagement.UI.Components.Hr.Shared;

/// <summary>Display rules shared by the payroll page and its modals.</summary>
public static class PayrollFormat
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

    public static string Rupees(decimal amount) => string.Format(India, "₹{0:N0}", amount);

    public static string Initials(string name) =>
        string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(part => char.ToUpperInvariant(part[0])));

    public static int AvatarTone(string name) => Math.Abs(name.Aggregate(17, (hash, character) => hash * 31 + character)) % 6;

    /// <summary>"HDFC Bank" → HDFC, "State Bank of India" → SBI: the chip label beside a masked number.</summary>
    public static string BankShort(string bankName)
    {
        var words = bankName.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !string.Equals(word, "of", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return words.Count >= 3
            ? string.Concat(words.Take(3).Select(word => char.ToUpperInvariant(word[0])))
            : (words.FirstOrDefault() ?? bankName).ToUpperInvariant();
    }

    public static string DateInput(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly? ParseDateInput(object? value) =>
        DateOnly.TryParseExact(value?.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    public static string RupeesInWords(decimal amount)
    {
        var whole = (long)Math.Round(Math.Max(0, amount), MidpointRounding.AwayFromZero);
        if (whole == 0)
        {
            return "Zero Rupees Only";
        }

        return $"{ConvertIndian(whole)} Rupees Only";
    }

    private static string ConvertIndian(long n)
    {
        string[] ones =
        [
            "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine",
            "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen",
            "Seventeen", "Eighteen", "Nineteen"
        ];
        string[] tens =
        [
            "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"
        ];

        string TwoDigits(long v) => v < 20
            ? ones[v]
            : tens[v / 10] + (v % 10 > 0 ? " " + ones[v % 10] : "");

        var parts = new List<string>();
        if (n >= 10_000_000)
        {
            parts.Add($"{ConvertIndian(n / 10_000_000)} Crore");
            n %= 10_000_000;
        }
        if (n >= 100_000)
        {
            parts.Add($"{TwoDigits(n / 100_000)} Lakh");
            n %= 100_000;
        }
        if (n >= 1_000)
        {
            parts.Add($"{TwoDigits(n / 1_000)} Thousand");
            n %= 1_000;
        }
        if (n >= 100)
        {
            parts.Add($"{ones[n / 100]} Hundred");
            n %= 100;
        }
        if (n > 0)
        {
            parts.Add(TwoDigits(n));
        }

        return string.Join(' ', parts);
    }
}
