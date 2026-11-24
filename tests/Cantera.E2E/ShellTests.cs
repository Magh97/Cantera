using Microsoft.Playwright;

namespace Cantera.E2E;

/// <summary>
/// The browser suite is provisioned here and switched on with T-009, when there is
/// a shell to drive. Browsers are installed by <c>pwsh bin/Debug/net10.0/playwright.ps1 install</c>;
/// a suite that needs a download before it can run is not allowed to fail the default build.
/// </summary>
public sealed class ShellTests
{
    [Fact(Skip = "The React shell arrives with T-009; Playwright browsers are installed in that task.")]
    public async Task The_shell_serves_the_login_screen()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await browser.NewPageAsync();

        await page.GotoAsync("http://localhost:5173");

        Assert.Equal("Cantera", await page.TitleAsync());
    }
}
