using System.Reflection;
using System.Security.Claims;
using Jellyfin.Plugin.PrerollAds.Api;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Moq;

namespace Jellyfin.Plugin.PrerollAds.Tests;

public class PrerollAdsControllerSecurityTests
{
    private readonly TestServices _s = new();

    private PrerollAdsController ControllerFor(Guid? userId)
    {
        var claims = userId is null ? [] : new[] { new Claim(PrerollAdsController.UserIdClaim, userId.Value.ToString()) };
        var controller = new PrerollAdsController(_s.CreateAdService(), _s.Preferences, Mock.Of<IUserManager>(), new Jellyfin.Plugin.PrerollAds.Injection.InjectionState())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) },
            },
        };
        controller.HttpContext.Request.Scheme = "https";
        controller.HttpContext.Request.Host = new HostString("media.example.com");
        return controller;
    }

    [Fact]
    public void SetPreference_OnlyChangesCallersOwnPreference()
    {
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        _s.Preferences.Set(bob, true);

        ControllerFor(alice).SetPreference(new PreferenceRequest { AdsEnabled = false });

        Assert.False(_s.Preferences.Get(alice)!.AdsEnabled);
        Assert.True(_s.Preferences.Get(bob)!.AdsEnabled);
    }

    [Fact]
    public void GetPreference_ReturnsCallersOwnPreference()
    {
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        _s.Preferences.Set(bob, true);

        var result = ControllerFor(alice).GetPreference();

        Assert.False(result.Value!.AdsEnabled);
        Assert.False(result.Value.IsExplicit);
    }

    [Fact]
    public void UserIdIsNeverTakenFromTheRequest()
    {
        // No user endpoint may accept a user id: it always comes from the token.
        var userBound = typeof(PrerollAdsController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any());
        foreach (var method in userBound)
        {
            Assert.DoesNotContain(method.GetParameters(), p => p.Name!.Contains("user", StringComparison.OrdinalIgnoreCase) && p.ParameterType == typeof(Guid));
        }

        Assert.DoesNotContain(typeof(PreferenceRequest).GetProperties(), p => p.Name.Contains("User", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void NoUserClaim_IsUnauthorized()
    {
        var controller = ControllerFor(null);

        Assert.IsType<UnauthorizedResult>(controller.GetPreference().Result);
        Assert.IsType<UnauthorizedResult>(controller.SetPreference(new PreferenceRequest { AdsEnabled = false }).Result);
        Assert.IsType<UnauthorizedResult>(controller.GetDecision(Guid.NewGuid()).Result);
        Assert.Empty(_s.Preferences.GetAll());
    }

    [Fact]
    public void EmptyGuidUserClaim_IsUnauthorized() =>
        Assert.IsType<UnauthorizedResult>(ControllerFor(Guid.Empty).SetPreference(new PreferenceRequest()).Result);

    [Fact]
    public void Controller_RequiresAuthentication()
    {
        Assert.NotNull(typeof(PrerollAdsController).GetCustomAttribute<AuthorizeAttribute>());
        var anonymous = typeof(PrerollAdsController).GetMethods()
            .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
            .Select(m => m.Name);
        Assert.Subset(new HashSet<string> { "GetClientScript", "GetVastClientScript" }, anonymous.ToHashSet());
    }

    [Theory]
    [InlineData(nameof(PrerollAdsController.GetAllPreferences))]
    [InlineData(nameof(PrerollAdsController.GetStats))]
    [InlineData(nameof(PrerollAdsController.GetStatus))]
    public void AdminEndpoints_RequireElevation(string methodName)
    {
        var attr = typeof(PrerollAdsController).GetMethod(methodName)!.GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal(Policies.RequiresElevation, attr?.Policy);
    }

    [Fact]
    public void Decision_UsesCallerIdentity()
    {
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        _s.Preferences.Set(bob, true); // Bob opted in, Alice did not (default opt-in policy).

        var forAlice = ControllerFor(alice).GetDecision(Guid.NewGuid()).Value!;
        var forBob = ControllerFor(bob).GetDecision(Guid.NewGuid()).Value!;

        Assert.False(forAlice.ShowAd);
        Assert.True(forBob.ShowAd);
    }
}

public class ClientScriptTests
{
    [Fact]
    public void ClientScript_IsServedWithThePluginVersion()
    {
        var s = new TestServices();
        var controller = new PrerollAdsController(s.CreateAdService(), s.Preferences, Mock.Of<IUserManager>(), new Jellyfin.Plugin.PrerollAds.Injection.InjectionState())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var result = Assert.IsType<ContentResult>(controller.GetClientScript());

        Assert.DoesNotContain(PrerollAdsController.ClientVersionPlaceholder, result.Content, StringComparison.Ordinal);
        Assert.Contains("var VERSION = '" + Jellyfin.Plugin.PrerollAds.Injection.WebTransformations.Version + "'", result.Content, StringComparison.Ordinal);
        Assert.StartsWith("text/javascript", result.ContentType, StringComparison.Ordinal);
    }
}
