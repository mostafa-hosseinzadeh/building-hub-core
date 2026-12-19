using System.Text;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Building;

namespace BuildingHub.Api.Hosting;

/// <summary>
/// <c>--create-admin --phone 09120000000 --name "Full Name" [--user-name name] [--email address] [--month-basis
/// jalali|gregorian]</c>: creates an
/// administrator on the server, for installations whose wizard is off (<c>Setup:WizardEnabled=false</c>, R-0023 FR-1)
/// and as the way back when the only administrator is locked out. The password is read from standard input, never
/// from the arguments, so it does not end up in the shell history or the process list. Works on a migrated database. The month basis of
/// subscription periods (R-0026) is chosen with the first administrator only; Jalali unless given.
/// </summary>
internal static class CreateAdminCommand
{
    public const string Name = "--create-admin";

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        var phone = Option(args, "--phone");
        var displayName = Option(args, "--name");
        var basisText = Option(args, "--month-basis");
        Domain.Billing.MonthBasis? basis = null;
        if (basisText is not null)
        {
            if (!Enum.TryParse<Domain.Billing.MonthBasis>(basisText, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed) || char.IsAsciiDigit(basisText[0]))
            {
                phone = null;
            }
            else
            {
                basis = parsed;
            }
        }

        if (phone is null || displayName is null)
        {
            await Console.Error.WriteLineAsync($"Usage: {Name} --phone <mobile> --name <full name> [--user-name <name>] [--email <address>] [--month-basis jalali|gregorian]; the password is read from standard input.");
            return 2;
        }

        Console.Write("Password: ");
        var password = ReadPassword();
        await using var scope = services.CreateAsyncScope();
        var installation = scope.ServiceProvider.GetRequiredService<Installation>();
        var created = await installation.CreateAdministratorAsync(
            new NewAccount(Option(args, "--user-name"), displayName, phone, Option(args, "--email"), password),
            AdministratorSource.Command,
            basis,
            CancellationToken.None);
        if (!created.IsSuccess)
        {
            foreach (var error in created.Errors)
            {
                await Console.Error.WriteLineAsync(error.Field is null ? error.Code : $"{error.Field}: {error.Code}");
            }

            return 1;
        }

        Console.WriteLine($"Administrator created (user {created.Value}). Sign in and enrol two-factor authentication.");
        return 0;
    }

    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    /// <summary>Reads a line without echoing it when the input is a terminal.</summary>
    private static string ReadPassword()
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine() ?? "";
        }

        var text = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return text.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (text.Length > 0)
                {
                    text.Length--;
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                text.Append(key.KeyChar);
            }
        }
    }
}
