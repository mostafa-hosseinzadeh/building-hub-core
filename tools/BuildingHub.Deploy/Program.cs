using BuildingHub.Deploy;

using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancel.Cancel();
};
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
var command = new DeployCommand(
    Console.Out,
    Console.Error,
    ReadPassword,
    (site, password) => new FtpsTransport(site, password),
    site => new HttpSiteProbe(site.Url, http),
    TimeProvider.System);
return await command.RunAsync(args, cancel.Token);

static string? ReadPassword()
{
    var fromEnvironment = Environment.GetEnvironmentVariable(DeployCommand.PasswordVariable);
    if (!string.IsNullOrEmpty(fromEnvironment) || Console.IsInputRedirected)
    {
        return fromEnvironment;
    }

    Console.Error.Write("FTPS password: ");
    var password = new System.Text.StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter)
        {
            break;
        }

        if (key.Key == ConsoleKey.Backspace)
        {
            if (password.Length > 0)
            {
                password.Length--;
            }
        }
        else if (!char.IsControl(key.KeyChar))
        {
            password.Append(key.KeyChar);
        }
    }

    Console.Error.WriteLine();
    return password.ToString();
}
