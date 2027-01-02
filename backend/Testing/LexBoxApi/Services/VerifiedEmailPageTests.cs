using LexBoxApi.Services.Email;
using Microsoft.AspNetCore.WebUtilities;

namespace Testing.LexBoxApi.Services;

public class VerifiedEmailPageTests
{
    [Theory]
    [InlineData("/project/my-project")]
    [InlineData("/project/my-project?tab=a&b=%2F%2Fc")]
    [InlineData("/project/my-project?next=/api/x")]
    [InlineData("/project/caf%C3%A9")]
    public void OffersThePageToContinueTo(string returnTo)
    {
        var url = VerifiedEmailPage.Url(changedEmail: false, returnTo);

        url.Should().StartWith("/user?emailResult=verifiedEmail&returnTo=");
        var query = QueryHelpers.ParseQuery(url[url.IndexOf('?')..]);
        query["emailResult"].Should().Equal("verifiedEmail");
        query["returnTo"].Should().Equal(returnTo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("project/my-project")]
    [InlineData("https://evil.test")]
    [InlineData("//evil.test")]
    [InlineData("/\\evil.test")]
    [InlineData("/\t/evil.test")]
    [InlineData("/.//evil.test")]
    [InlineData("/%2Fevil.test")]
    [InlineData("~/project/my-project")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/api/oauth/open-id-auth?client_id=x")]
    [InlineData("/API/oauth/open-id-auth")]
    [InlineData("/%61pi/oauth/open-id-auth")]
    [InlineData("/api%2Foauth/open-id-auth")]
    [InlineData("/project/../api/oauth/open-id-auth")]
    [InlineData("/project/%2e%2E/api/oauth/open-id-auth")]
    [InlineData("/project\\..\\api/oauth/open-id-auth")]
    public void IgnoresAnythingElse(string? returnTo)
    {
        VerifiedEmailPage.Url(changedEmail: false, returnTo).Should().Be("/user?emailResult=verifiedEmail");
        VerifiedEmailPage.Url(changedEmail: true, returnTo).Should().Be("/user?emailResult=changedEmail");
    }

    [Fact]
    public void IgnoresAVeryLongAddress()
    {
        VerifiedEmailPage.Url(changedEmail: false, "/" + new string('a', 5000)).Should().Be("/user?emailResult=verifiedEmail");
    }
}
