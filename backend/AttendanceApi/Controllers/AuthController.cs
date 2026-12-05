using AttendanceApi.Data;
using AttendanceApi.Models;
using AttendanceApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Controllers;

public record LoginRequest(string UserName, string Password);

public record CurrentUserResponse(int Id, string UserName, string DisplayName);

// The token is returned once, here, and never stored server-side - only its hash.
public record LoginResponse(string Token, DateTime ExpiresAt, CurrentUserResponse User);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

[ApiController]
[Route("api/auth")]
public class AuthController(AttendanceDbContext db, UserAccountService accounts) : ControllerBase
{
    private const string InvalidCredentials = "Wrong user name or password.";

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var userName = request.UserName?.Trim() ?? "";
        var password = request.Password ?? "";
        if (userName.Length == 0 || password.Length == 0) return Unauthorized(InvalidCredentials);
        // Bound the PBKDF2 work an anonymous caller can ask for.
        if (password.Length > UserAccountService.MaxPasswordLength) return Unauthorized(InvalidCredentials);

        return await accounts.LoginAsync(userName, password, ct) switch
        {
            LoginResult.Success s => new LoginResponse(s.Token, s.ExpiresAt, ToResponse(s.User)),
            LoginResult.Locked l => Unauthorized(
                $"Too many wrong passwords. Try again in {MinutesUntil(l.Until)} minute(s), or ask another IT user to reset the password."),
            _ => Unauthorized(InvalidCredentials),
        };
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await accounts.SignOutAsync(User.GetSessionId(), ct);
        return NoContent();
    }

    [HttpGet("me")]
    public async Task<ActionResult<CurrentUserResponse>> Me(CancellationToken ct)
    {
        var user = await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == User.GetUserId(), ct);
        return user is null ? Unauthorized() : ToResponse(user);
    }

    // Signs every other browser out: a password is usually changed because it leaked.
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == User.GetUserId(), ct);
        if (user is null) return Unauthorized();

        var current = request.CurrentPassword ?? "";
        if (current.Length > UserAccountService.MaxPasswordLength || !accounts.VerifyPassword(user, current))
        {
            return BadRequest("Your current password is wrong.");
        }

        var newPassword = request.NewPassword ?? "";
        if (UserAccountService.ValidatePassword(newPassword, user.UserName) is { } error) return BadRequest(error);

        accounts.SetPassword(user, newPassword);
        await db.SaveChangesAsync(ct);
        await accounts.RevokeSessionsAsync(user.Id, User.GetSessionId(), ct);
        return NoContent();
    }

    private static CurrentUserResponse ToResponse(AppUser user) => new(user.Id, user.UserName, user.DisplayName);

    private static int MinutesUntil(DateTime until) =>
        Math.Max(1, (int)Math.Ceiling((until - DateTime.UtcNow).TotalMinutes));
}
