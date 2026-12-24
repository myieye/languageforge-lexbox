using FwLiteWeb.Routes;

namespace FwLiteProjectSync.Tests;

public class AuthRoutesTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/project/abc/browse?entryId=1&search=a%26b")]
    [InlineData("/project/abc/tasks?next=https://example.test")]
    [InlineData("/project/abc/browse?search=%C3%A9")]
    [InlineData("/project/abc/browse?search=/../api/auth/logout/lexbox.org")]
    public void SafeReturnUrl_KeepsPagesOfTheApp(string returnUrl)
    {
        AuthRoutes.SafeReturnUrl(returnUrl).Should().Be(returnUrl);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("project/abc")]
    [InlineData("https://example.test/")]
    [InlineData("javascript:alert(1)")]
    [InlineData("//example.test")]
    [InlineData("/\\example.test")]
    [InlineData("\\\\example.test")]
    [InlineData("/\t/example.test")]
    [InlineData("/\n/example.test")]
    [InlineData(" //example.test")]
    [InlineData("~//example.test")]
    [InlineData("/project/abc/browse?search=é")]
    [InlineData("/api/auth/login/lexbox.org")]
    [InlineData("/API/auth/logout/lexbox.org")]
    [InlineData("~/api/auth/logout/lexbox.org")]
    [InlineData("~/project/abc")]
    [InlineData("/%61pi/auth/logout/lexbox.org")]
    [InlineData("/project/../api/auth/logout/lexbox.org")]
    [InlineData("/project/%2e%2E/api/auth/logout/lexbox.org")]
    [InlineData("/project\\..\\api/auth/logout/lexbox.org")]
    [InlineData("/./api/auth/logout/lexbox.org")]
    public void SafeReturnUrl_GoesHomeForAnythingElse(string? returnUrl)
    {
        AuthRoutes.SafeReturnUrl(returnUrl).Should().Be("/");
    }
}
