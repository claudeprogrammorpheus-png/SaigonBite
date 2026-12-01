using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Core.Accounts;
using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;

namespace SaigonBite.Web.Services;

public record LocalRegistration(string FullName, string Phone, string Password);

public record TouristRegistration(string FullName, string PassportNo, string Nationality, string Email, string Password,
                                  string? HotelName, string? Room);

public record StaffAccount(string FullName, string Email, string Password, AccountType Type, int? HubId);

/// <summary>Manage User Accounts (FR22–FR25, BR18) – supporting module of UC1. Owner: 524K0028.</summary>
public class AccountService
{
    private readonly UserManager<AppUser> _users;
    private readonly AppDbContext _db;

    public AccountService(UserManager<AppUser> users, AppDbContext db) { _users = users; _db = db; }

    /// <summary>Local Customer: 10-digit Vietnamese mobile (03/05/07/08/09), unique; simulated OTP.</summary>
    public async Task<AppUser> RegisterLocalAsync(LocalRegistration r)
    {
        string phone = (r.Phone ?? "").Trim();
        if (string.IsNullOrWhiteSpace(r.FullName)) throw new BusinessRuleException("FR22", "Full name is required.");
        if (!RegistrationRules.IsValidVietnamesePhone(phone))
            throw new BusinessRuleException("BR18", "Phone must have 10 digits and start with 03, 05, 07, 08 or 09.");
        if (!RegistrationRules.IsValidPassword(r.Password))
            throw new BusinessRuleException("BR18", "Password must have at least 8 characters.");
        if (await _db.LocalCustomerProfiles.AnyAsync(p => p.Phone == phone))
            throw new BusinessRuleException("BR18", "This phone number is already registered.");

        var user = new AppUser
        {
            UserName = phone, PhoneNumber = phone, FullName = r.FullName.Trim(), AccountType = AccountType.LocalCustomer,
            PendingVerificationCode = RegistrationRules.NewVerificationCode()
        };
        await CreateAsync(user, r.Password, Roles.Customer);
        _db.LocalCustomerProfiles.Add(new LocalCustomerProfile { UserId = user.Id, Phone = phone });
        await _db.SaveChangesAsync();
        return user;
    }

    /// <summary>Foreign Tourist: passport 6–9 letters/digits (unique), nationality, valid email; simulated email code.</summary>
    public async Task<AppUser> RegisterTouristAsync(TouristRegistration r)
    {
        string passport = (r.PassportNo ?? "").Trim().ToUpperInvariant();
        string email = (r.Email ?? "").Trim();
        if (string.IsNullOrWhiteSpace(r.FullName)) throw new BusinessRuleException("FR23", "Full name is required.");
        if (!RegistrationRules.IsValidPassport(passport))
            throw new BusinessRuleException("BR18", "Passport number must be 6 to 9 letters or digits.");
        if (string.IsNullOrWhiteSpace(r.Nationality)) throw new BusinessRuleException("BR18", "Nationality is required.");
        if (!RegistrationRules.IsValidEmail(email)) throw new BusinessRuleException("BR18", "Please enter a valid email address.");
        if (!RegistrationRules.IsValidPassword(r.Password))
            throw new BusinessRuleException("BR18", "Password must have at least 8 characters.");
        if (await _db.TouristProfiles.AnyAsync(p => p.PassportNo == passport))
            throw new BusinessRuleException("BR18", "This passport number is already registered.");
        if (await _users.FindByNameAsync(email) != null)
            throw new BusinessRuleException("BR18", "This email is already registered.");

        var user = new AppUser
        {
            UserName = email, Email = email, FullName = r.FullName.Trim(), AccountType = AccountType.ForeignTourist,
            PendingVerificationCode = RegistrationRules.NewVerificationCode()
        };
        await CreateAsync(user, r.Password, Roles.Customer);
        _db.TouristProfiles.Add(new TouristProfile
        {
            UserId = user.Id, PassportNo = passport, Nationality = r.Nationality.Trim(), Email = email,
            HotelName = string.IsNullOrWhiteSpace(r.HotelName) ? null : r.HotelName.Trim(),
            Room = string.IsNullOrWhiteSpace(r.Room) ? null : r.Room.Trim()
        });
        await _db.SaveChangesAsync();
        return user;
    }

    public async Task<bool> VerifyAsync(string userId, string code)
    {
        var user = await _users.FindByIdAsync(userId);
        if (user == null || user.PendingVerificationCode == null || user.PendingVerificationCode != (code ?? "").Trim()) return false;
        user.PendingVerificationCode = null;
        if (user.AccountType == AccountType.LocalCustomer) user.PhoneNumberConfirmed = true; else user.EmailConfirmed = true;
        await _users.UpdateAsync(user);
        return true;
    }

    public async Task<AppUser> CreateStaffAsync(StaffAccount s)
    {
        if (s.Type is not (AccountType.KitchenStaff or AccountType.Shipper or AccountType.Admin))
            throw new BusinessRuleException("FR25", "Staff accounts are Kitchen Staff, Shipper or Admin.");
        if (s.Type == AccountType.KitchenStaff && s.HubId == null)
            throw new BusinessRuleException("FR25", "Kitchen Staff must belong to one hub.");
        if (!RegistrationRules.IsValidEmail(s.Email)) throw new BusinessRuleException("FR25", "Please enter a valid email address.");
        if (!RegistrationRules.IsValidPassword(s.Password)) throw new BusinessRuleException("BR18", "Password must have at least 8 characters.");
        var user = new AppUser
        {
            UserName = s.Email.Trim(), Email = s.Email.Trim(), EmailConfirmed = true, FullName = s.FullName.Trim(),
            AccountType = s.Type, HubId = s.Type == AccountType.KitchenStaff ? s.HubId : null
        };
        string role = s.Type switch { AccountType.KitchenStaff => Roles.KitchenStaff, AccountType.Shipper => Roles.Shipper, _ => Roles.Admin };
        await CreateAsync(user, s.Password, role);
        return user;
    }

    public Task<List<AppUser>> ListAsync() => _users.Users.OrderBy(u => u.AccountType).ThenBy(u => u.FullName).ToListAsync();

    public async Task UpdateAsync(string id, string fullName, int? hubId)
    {
        var user = await _users.FindByIdAsync(id) ?? throw new BusinessRuleException("FR25", "User not found.");
        if (string.IsNullOrWhiteSpace(fullName)) throw new BusinessRuleException("FR25", "Full name is required.");
        user.FullName = fullName.Trim();
        if (user.AccountType == AccountType.KitchenStaff)
            user.HubId = hubId ?? throw new BusinessRuleException("FR25", "Kitchen Staff must belong to one hub.");
        await _users.UpdateAsync(user);
    }

    /// <summary>Deactivation is the soft delete for accounts: orders keep pointing to the user.</summary>
    public async Task SetActiveAsync(string id, bool active, string currentUserId)
    {
        if (id == currentUserId && !active) throw new BusinessRuleException("FR25", "You cannot deactivate your own account.");
        var user = await _users.FindByIdAsync(id) ?? throw new BusinessRuleException("FR25", "User not found.");
        user.IsActive = active;
        await _users.UpdateAsync(user);
    }

    private async Task CreateAsync(AppUser user, string password, string role)
    {
        var result = await _users.CreateAsync(user, password);
        if (!result.Succeeded)
            throw new BusinessRuleException("BR18", string.Join(" ", result.Errors.Select(e => e.Description)));
        await _users.AddToRoleAsync(user, role);
    }
}
