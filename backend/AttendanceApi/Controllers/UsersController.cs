using AttendanceApi.Data;
using AttendanceApi.Models;
using AttendanceApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Controllers;

public record UserResponse(
    int Id,
    string UserName,
    string DisplayName,
    bool IsActive,
    bool IsLocked,
    DateTime CreatedAt,
    DateTime? LastLoginAt);

public record CreateUserRequest(string UserName, string DisplayName, string Password);

public record UpdateUserRequest(string DisplayName, bool IsActive);

public record ResetPasswordRequest(string Password);

// IT user management. Any signed-in IT user may manage the others - there are no
// roles. Users are deactivated, never deleted.
[ApiController]
[Route("api/users")]
public class UsersController(AttendanceDbContext db, UserAccountService accounts) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<UserResponse>>> GetAll(CancellationToken ct)
    {
        var users = await db.AppUsers
            .AsNoTracking()
            .OrderByDescending(u => u.IsActive)
            .ThenBy(u => u.DisplayName)
            .ToListAsync(ct);
        var now = DateTime.UtcNow;
        return users.Select(u => ToResponse(u, now)).ToList();
    }

    [HttpPost]
    public async Task<ActionResult<UserResponse>> Create(CreateUserRequest request, CancellationToken ct)
    {
        var userName = request.UserName?.Trim() ?? "";
        var displayName = request.DisplayName?.Trim() ?? "";
        var password = request.Password ?? "";

        if (UserAccountService.ValidateUserName(userName) is { } userNameError) return BadRequest(userNameError);
        if (UserAccountService.ValidateDisplayName(displayName) is { } nameError) return BadRequest(nameError);
        if (UserAccountService.ValidatePassword(password, userName) is { } passwordError) return BadRequest(passwordError);

        if (await db.AppUsers.AnyAsync(u => u.UserName == userName, ct))
        {
            return Conflict($"There is already a user named {userName}.");
        }

        var user = new AppUser
        {
            UserName = userName,
            DisplayName = displayName,
            PasswordHash = "",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        };
        accounts.SetPassword(user, password);
        db.AppUsers.Add(user);
        await db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetAll), null, ToResponse(user, DateTime.UtcNow));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<UserResponse>> Update(int id, UpdateUserRequest request, CancellationToken ct)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();

        var displayName = request.DisplayName?.Trim() ?? "";
        if (UserAccountService.ValidateDisplayName(displayName) is { } nameError) return BadRequest(nameError);

        // Also guarantees one active user always remains: whoever is asking is active.
        if (!request.IsActive && id == User.GetUserId()) return BadRequest("You cannot deactivate your own account.");

        var deactivating = user.IsActive && !request.IsActive;
        user.DisplayName = displayName;
        user.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct);

        if (deactivating) await accounts.RevokeSessionsAsync(user.Id, keepSessionId: null, ct);
        return ToResponse(user, DateTime.UtcNow);
    }

    // For a forgotten password or a locked account: sets a new one, unlocks the
    // account and signs that user out everywhere. Your own password is changed with
    // /api/auth/change-password instead, which asks for the current one.
    [HttpPost("{id:int}/password")]
    public async Task<IActionResult> ResetPassword(int id, ResetPasswordRequest request, CancellationToken ct)
    {
        if (id == User.GetUserId()) return BadRequest("Change your own password on the Account page.");

        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();

        var password = request.Password ?? "";
        if (UserAccountService.ValidatePassword(password, user.UserName) is { } error) return BadRequest(error);

        accounts.SetPassword(user, password);
        await db.SaveChangesAsync(ct);
        await accounts.RevokeSessionsAsync(user.Id, keepSessionId: null, ct);
        return NoContent();
    }

    private static UserResponse ToResponse(AppUser user, DateTime now) => new(
        user.Id,
        user.UserName,
        user.DisplayName,
        user.IsActive,
        user.LockedUntil is { } until && until > now,
        user.CreatedAt,
        user.LastLoginAt);
}
