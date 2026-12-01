using Microsoft.EntityFrameworkCore;
using SaigonBite.Core.Common;
using SaigonBite.Core.Domain;
using SaigonBite.Web.Data;

namespace SaigonBite.Web.Services;

/// <summary>Global settings: heavy-rain flag (BR5) and an optional demo clock.</summary>
public class SettingsService
{
    private readonly AppDbContext _db;
    public SettingsService(AppDbContext db) => _db = db;

    public async Task<SystemSetting> GetAsync()
    {
        var s = await _db.SystemSettings.FirstOrDefaultAsync(x => x.Id == 1);
        if (s == null)
        {
            s = new SystemSetting { Id = 1 };
            _db.SystemSettings.Add(s);
            await _db.SaveChangesAsync();
        }
        return s;
    }

    public async Task SetHeavyRainAsync(bool on)
    {
        var s = await GetAsync();
        s.HeavyRain = on;
        await _db.SaveChangesAsync();
    }

    public async Task SetSimulatedNowAsync(DateTime? now)
    {
        var s = await GetAsync();
        s.SimulatedNow = now;
        await _db.SaveChangesAsync();
    }
}

/// <summary>Vietnam time, or the Admin's demo time when one is set (used to demonstrate rush-hour pricing).</summary>
public class AppClock : IClock
{
    private readonly AppDbContext _db;
    private readonly VietnamClock _real = new();
    public AppClock(AppDbContext db) => _db = db;

    public DateTime Now
    {
        get
        {
            var simulated = _db.SystemSettings.AsNoTracking().Where(x => x.Id == 1).Select(x => x.SimulatedNow).FirstOrDefault();
            return simulated ?? _real.Now;
        }
    }
}
