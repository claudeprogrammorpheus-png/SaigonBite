namespace SaigonBite.Core.Common;

/// <summary>Thrown when a business rule (BRx) is broken. The code lets the UI and tests know which rule failed.</summary>
public class BusinessRuleException : Exception
{
    public string RuleCode { get; }

    public BusinessRuleException(string ruleCode, string message) : base(message)
    {
        RuleCode = ruleCode;
    }
}

/// <summary>Vietnam local time (UTC+7) as the specification requires; abstracted so tests can fix the time.</summary>
public interface IClock
{
    DateTime Now { get; }
}

public class VietnamClock : IClock
{
    private static readonly TimeZoneInfo Zone = FindZone();

    public DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone);

    private static TimeZoneInfo FindZone()
    {
        foreach (var id in new[] { "SE Asia Standard Time", "Asia/Ho_Chi_Minh" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("UTC+7", TimeSpan.FromHours(7), "UTC+7", "UTC+7");
    }
}

public class FixedClock : IClock
{
    public FixedClock(DateTime now) => Now = now;
    public DateTime Now { get; set; }
}

/// <summary>Straight-line distance between two coordinates (assumption A-05), rounded to 0.01 km.</summary>
public static class Geo
{
    public static decimal HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double r = 6371.0;
        double dLat = ToRad(lat2 - lat1), dLon = ToRad(lon2 - lon1);
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        double km = 2 * r * Math.Asin(Math.Sqrt(a));
        return Math.Round((decimal)km, 2, MidpointRounding.AwayFromZero);
    }

    private static double ToRad(double deg) => deg * Math.PI / 180.0;
}

/// <summary>Hub load (BR8): orders in Confirmed or Preparing divided by kitchen capacity, as a percentage.</summary>
public static class HubLoad
{
    public const decimal QuietThresholdPercent = 30m;      // BR7: below 30% gives the discount
    public const decimal ProtectionThresholdPercent = 90m; // BR8: 90% or more refuses new orders

    public static decimal Percent(int activeOrders, int capacity)
    {
        if (capacity < 1) throw new BusinessRuleException("BR8", "Kitchen capacity must be at least 1.");
        return Math.Round(activeOrders * 100m / capacity, 2, MidpointRounding.AwayFromZero);
    }

    public static bool IsQuiet(decimal loadPercent) => loadPercent < QuietThresholdPercent;
    public static bool AcceptsNewOrders(decimal loadPercent) => loadPercent < ProtectionThresholdPercent;
}
