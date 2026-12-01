using Microsoft.AspNetCore.Mvc;
using SaigonBite.Core.Common;

namespace SaigonBite.Web.Controllers;

/// <summary>Controllers only translate HTTP to service calls; business rule errors are shown as messages.</summary>
public abstract class BaseController : Controller
{
    protected void Success(string message) => TempData["Success"] = message;
    protected void Error(string message) => TempData["Error"] = message;

    protected async Task<IActionResult> Try(Func<Task> action, Func<IActionResult> onSuccess, Func<IActionResult> onError, string? okMessage = null)
    {
        try
        {
            await action();
            if (okMessage != null) Success(okMessage);
            return onSuccess();
        }
        catch (BusinessRuleException ex)
        {
            Error($"[{ex.RuleCode}] {ex.Message}");
            return onError();
        }
    }
}
