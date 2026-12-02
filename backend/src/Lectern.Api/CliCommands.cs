using System.Globalization;
using Lectern.Api.Features.Auth;
using Microsoft.AspNetCore.Identity;

namespace Lectern.Api;

/// <summary>One-shot CLI commands invoked through the API assembly (container healthcheck and admin password reset).</summary>
public static class CliCommands
{
    public const string PasswordEnvVar = "LECTERN_NEW_PASSWORD";

    /// <summary>Handles commands that do not need the database or web host. Returns null to continue normal startup.</summary>
    public static async Task<int?> TryRunPreHostAsync(string[] args)
    {
        if (args.Length == 1 && args[0] == "--healthcheck")
        {
            return await RunHealthCheckAsync();
        }

        return null;
    }

    /// <summary>Handles host-backed admin commands without starting Kestrel. Returns null to continue normal startup.</summary>
    public static async Task<int?> TryRunPostBuildAsync(string[] args, IServiceProvider services)
    {
        if (args.Length == 0 || args[0] != "reset-password")
        {
            return null;
        }

        if (args.Length != 2 || string.IsNullOrWhiteSpace(args[1]))
        {
            await Console.Error.WriteLineAsync("Usage: dotnet Lectern.Api.dll reset-password <username> (pass the new password on stdin or in LECTERN_NEW_PASSWORD).");
            return 1;
        }

        var password = Environment.GetEnvironmentVariable(PasswordEnvVar);
        if (password is null)
        {
            password = await Console.In.ReadLineAsync();
        }

        var result = await ResetPasswordAsync(services, args[1].Trim(), password ?? string.Empty);
        if (!result.Succeeded)
        {
            await Console.Error.WriteLineAsync(result.Message);
            return 1;
        }

        await Console.Out.WriteLineAsync(result.Message);
        return 0;
    }

    public static async Task<CommandResult> ResetPasswordAsync(IServiceProvider services, string userName, string newPassword)
    {
        if (string.IsNullOrWhiteSpace(userName))
        {
            return CommandResult.Fail("Username is required.");
        }

        if (string.IsNullOrEmpty(newPassword))
        {
            return CommandResult.Fail("A non-empty new password is required.");
        }

        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByNameAsync(userName);
        if (user is null)
        {
            return CommandResult.Fail($"User '{userName}' was not found.");
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var reset = await users.ResetPasswordAsync(user, token, newPassword);
        if (!reset.Succeeded)
        {
            return CommandResult.Fail($"Password reset failed: {FormatErrors(reset)}");
        }

        var unlock = await users.SetLockoutEndDateAsync(user, lockoutEnd: null);
        if (!unlock.Succeeded)
        {
            return CommandResult.Fail($"Password was reset, but clearing lockout failed: {FormatErrors(unlock)}");
        }

        var clearFailed = await users.ResetAccessFailedCountAsync(user);
        if (!clearFailed.Succeeded)
        {
            return CommandResult.Fail($"Password was reset, but resetting failed-attempt count failed: {FormatErrors(clearFailed)}");
        }

        return CommandResult.Ok($"Password reset for '{user.UserName}'.");
    }

    private static string FormatErrors(IdentityResult result) =>
        string.Join(" ", result.Errors.Select(error => error.Description));

    private static async Task<int> RunHealthCheckAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            var url = new Uri($"http://127.0.0.1:{LocalPort()}/healthz");
            using var response = await http.GetAsync(url);
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (HttpRequestException)
        {
            return 1;
        }
        catch (TaskCanceledException)
        {
            return 1;
        }
    }

    private static int LocalPort()
    {
        var ports = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");
        if (!string.IsNullOrWhiteSpace(ports))
        {
            var first = ports.Split(';', StringSplitOptions.RemoveEmptyEntries)[0];
            if (int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }
        }

        return 8080;
    }

    public readonly record struct CommandResult(bool Succeeded, string Message)
    {
        public static CommandResult Ok(string message) => new(true, message);
        public static CommandResult Fail(string message) => new(false, message);
    }
}
