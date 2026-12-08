using System.Globalization;

internal sealed record Revision(int Id, string Basis, string? Cutoff);
internal sealed record Account(string Id, string Name, string TimeZone, int ActiveRevision);
internal sealed record BookingRequest(string AccountId, DateTimeOffset RequestedAt, DateOnly BookingDate);
internal sealed record BookingResult(bool Eligible, int RevisionId, DateTimeOffset LocalRequestTime, string TimeZone);
internal sealed record AcceptanceCase(string Label, DateTimeOffset RequestedAt, DateOnly BookingDate, bool ExpectedEligible);
internal sealed record AcceptanceResult(string Label, bool ExpectedEligible, bool ActualEligible, bool Passed);

internal static class BookingRules
{
    public const string PilotId = "juniper";
    public const string SuiteVersion = "sydney-cutoff-v1";
    public static readonly IReadOnlyList<AcceptanceCase> Cases = Array.AsReadOnly<AcceptanceCase>(
    [
        new("Sydney 13:59 (December)", new(2026, 12, 8, 2, 59, 0, TimeSpan.Zero), new(2026, 12, 8), true),
        new("Sydney 14:00 (December)", new(2026, 12, 8, 3, 0, 0, TimeSpan.Zero), new(2026, 12, 8), false),
        new("Sydney 13:59 (July)", new(2026, 7, 8, 3, 59, 0, TimeSpan.Zero), new(2026, 7, 8), true),
        new("Sydney 14:00 (July)", new(2026, 7, 8, 4, 0, 0, TimeSpan.Zero), new(2026, 7, 8), false),
        new("Next-day booking at cutoff", new(2026, 12, 8, 3, 0, 0, TimeSpan.Zero), new(2026, 12, 9), true)
    ]);

    public static BookingResult Evaluate(Account account, Revision revision, DateTimeOffset requestedAt, DateOnly bookingDate)
    {
        var local = TimeZoneInfo.ConvertTime(requestedAt, TimeZoneInfo.FindSystemTimeZoneById(account.TimeZone));
        var today = DateOnly.FromDateTime(local.DateTime);
        var eligible = bookingDate >= today;
        if (bookingDate == today && revision.Cutoff is string cutoff)
        {
            var clock = revision.Basis == "UTC" ? requestedAt.UtcDateTime : local.DateTime;
            eligible = TimeOnly.FromDateTime(clock) < TimeOnly.ParseExact(cutoff, "HH:mm", CultureInfo.InvariantCulture);
        }

        return new BookingResult(eligible, revision.Id, local, account.TimeZone);
    }
}
