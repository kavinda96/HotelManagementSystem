using Microsoft.AspNetCore.Identity;
using RazorPagesMovie.Models;
using QRCoder;

namespace Keeper.Provisioning;

internal sealed class CodeRejectedException : InvalidOperationException { }

internal static class Enrolment
{
    internal static bool[][] Modules(string hotel, string key)
    {
        var label = Uri.EscapeDataString(hotel);
        var uri = $"otpauth://totp/KEEPER:{label}?secret={Uri.EscapeDataString(key)}&issuer=KEEPER&digits=6&period=30&algorithm=SHA1";
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.Q);
        // Include the full white quiet zone. No image file or remote renderer.
        return data.ModuleMatrix.Select(row => row.Cast<bool>().ToArray()).ToArray();
    }

    internal static async Task<string> Password(UserManager<ApplicationUser> users,
        ApplicationUser sample, Func<string,string> read, Action<string> notify)
    {
        while (true)
        {
            var password = read("Password (16+ characters with uppercase, lowercase, digit and symbol): ");
            var valid = true;
            foreach (var validator in users.PasswordValidators)
            {
                var result = await validator.ValidateAsync(users,sample,password);
                if (result.Succeeded) continue;
                valid = false;
                foreach (var error in result.Errors)
                    notify(error.Code switch {
                        "PasswordTooShort" => "Use at least 16 characters.",
                        "PasswordRequiresDigit" => "Include a digit (0-9).",
                        "PasswordRequiresUpper" => "Include an uppercase letter (A-Z).",
                        "PasswordRequiresLower" => "Include a lowercase letter (a-z).",
                        "PasswordRequiresNonAlphanumeric" => "Include a symbol such as ! or #.",
                        _ => "Choose a stronger password with more distinct characters."
                    });
            }
            if (!valid) continue;
            if (password == read("Repeat password: ")) return password;
            notify("Passwords didn't match. Enter both again.");
        }
    }

    internal static async Task<string[]?> Verify(Func<string,string> read, Action<string> notify,
        Func<string,Task<string[]>> enrol)
    {
        for (int attempt=1; attempt<=3; attempt++)
        {
            var code = read($"Fresh six-digit code ({attempt}/3): ").Trim();
            if (code.Length!=6 || !code.All(char.IsAsciiDigit))
                notify("Enter exactly six digits from the new KEEPER account.");
            else
            {
                try { return await enrol(code); }
                catch (CodeRejectedException)
                {
                    notify("Code rejected. Check automatic time on both devices and wait for a new code.");
                }
            }
        }
        notify("Three unsuccessful attempts. Discard this phone entry and restart setup with a new QR code.");
        return null;
    }
}
