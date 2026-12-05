using System.Text;
using AttendanceApi.Data;
using AttendanceApi.Models;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Services;

// Command-line user management, for what the web UI cannot do: creating the very
// first IT user, and getting back in when nobody can sign in. Run on the server:
//
//   AttendanceApi.exe user set <username>   create a user, or reset its password,
//                                           unlock and reactivate it
//   AttendanceApi.exe user list
//
// deploy/set-user.ps1 runs it with the installed service's connection string. The
// password is read from the console, never from the command line (shell history).
public static class UserCommand
{
    public static bool IsUserCommand(string[] args) => args.Length > 0 && args[0] == "user";

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AttendanceDbContext>();
        var accounts = scope.ServiceProvider.GetRequiredService<UserAccountService>();

        switch (args)
        {
            case ["user", "list"]:
                await ListAsync(db);
                return 0;
            case ["user", "set", var userName]:
                return await SetAsync(db, accounts, userName.Trim());
            default:
                Console.Error.WriteLine("Usage: AttendanceApi user set <username> | user list");
                return 2;
        }
    }

    private static async Task ListAsync(AttendanceDbContext db)
    {
        var users = await db.AppUsers.AsNoTracking().OrderBy(u => u.UserName).ToListAsync();
        if (users.Count == 0) Console.WriteLine("No users yet. Create one with: user set <username>");
        foreach (var u in users)
        {
            var status = u.IsActive ? "active" : "deactivated";
            Console.WriteLine($"{u.UserName,-25} {u.DisplayName,-30} {status}");
        }
    }

    private static async Task<int> SetAsync(AttendanceDbContext db, UserAccountService accounts, string userName)
    {
        if (UserAccountService.ValidateUserName(userName) is { } userNameError)
        {
            Console.Error.WriteLine(userNameError);
            return 1;
        }

        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.UserName == userName);
        if (user is null)
        {
            Console.Write($"Full name for {userName}: ");
            var displayName = ReadLine().Trim();
            if (UserAccountService.ValidateDisplayName(displayName) is { } nameError)
            {
                Console.Error.WriteLine(nameError);
                return 1;
            }
            user = new AppUser
            {
                UserName = userName,
                DisplayName = displayName,
                PasswordHash = "",
                CreatedAt = DateTime.UtcNow,
            };
            db.AppUsers.Add(user);
        }

        var password = ReadHidden($"New password for {userName} (at least {UserAccountService.MinPasswordLength} characters): ");
        if (UserAccountService.ValidatePassword(password, userName) is { } passwordError)
        {
            Console.Error.WriteLine(passwordError);
            return 1;
        }
        if (ReadHidden("Repeat it: ") != password)
        {
            Console.Error.WriteLine("The passwords do not match. Nothing was changed.");
            return 1;
        }

        var isNew = user.Id == 0;
        accounts.SetPassword(user, password);
        user.IsActive = true;
        await db.SaveChangesAsync();
        if (!isNew) await accounts.RevokeSessionsAsync(user.Id, keepSessionId: null, CancellationToken.None);

        Console.WriteLine(isNew
            ? $"Created {userName}. Sign in to the web UI with it."
            : $"Reset the password for {userName}, unlocked and activated it, and signed it out everywhere.");
        return 0;
    }

    // Windows PowerShell 5.1 prefixes piped input with a UTF-8 byte order mark, which
    // would otherwise end up as the first character of a name or password.
    private static string ReadLine() => (Console.ReadLine() ?? "").TrimStart('﻿');

    private static string ReadHidden(string prompt)
    {
        Console.Write(prompt);
        // Redirected input (piped) cannot be masked; read it as a line.
        if (Console.IsInputRedirected) return ReadLine();

        var text = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace)
            {
                if (text.Length > 0) text.Length--;
            }
            else if (!char.IsControl(key.KeyChar))
            {
                text.Append(key.KeyChar);
            }
        }
        Console.WriteLine();
        return text.ToString();
    }
}
