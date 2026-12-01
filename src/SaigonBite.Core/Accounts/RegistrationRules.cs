using System.Net.Mail;
using System.Text.RegularExpressions;

namespace SaigonBite.Core.Accounts;

/// <summary>Registration validation (BR18). Owner: 524K0028 (supporting module of UC1).</summary>
public static partial class RegistrationRules
{
    public const int MinPasswordLength = 8;

    [GeneratedRegex(@"^0[35789]\d{8}$")]
    private static partial Regex PhoneRegex();

    [GeneratedRegex(@"^[A-Za-z0-9]{6,9}$")]
    private static partial Regex PassportRegex();

    /// <summary>10 digits starting with 03, 05, 07, 08 or 09.</summary>
    public static bool IsValidVietnamesePhone(string? phone) => phone != null && PhoneRegex().IsMatch(phone.Trim());

    /// <summary>6 to 9 letters or digits.</summary>
    public static bool IsValidPassport(string? passport) => passport != null && PassportRegex().IsMatch(passport.Trim());

    public static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        try { return new MailAddress(email.Trim()).Address == email.Trim(); }
        catch (FormatException) { return false; }
    }

    public static bool IsValidPassword(string? password) => password != null && password.Length >= MinPasswordLength;

    /// <summary>Simulated OTP / email code: a 6-digit number shown on screen instead of being sent.</summary>
    public static string NewVerificationCode() => Random.Shared.Next(100000, 1000000).ToString();
}
