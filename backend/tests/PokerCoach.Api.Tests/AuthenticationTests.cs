using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace PokerCoach.Api.Tests;

public sealed class AuthenticationTests
{
    [Theory]
    [InlineData("GET", "/api/me")]
    [InlineData("PUT", "/api/me/preferences")]
    [InlineData("POST", "/api/auth/logout")]
    [InlineData("POST", "/api/import/files")]
    [InlineData("GET", "/api/import/batches/0199c5a8-0000-7000-8000-000000000000")]
    [InlineData("GET", "/api/poker-accounts")]
    [InlineData("POST", "/api/poker-accounts/0199c5a8-0000-7000-8000-000000000000/confirm")]
    [InlineData("DELETE", "/api/poker-accounts/0199c5a8-0000-7000-8000-000000000000")]
    [InlineData("GET", "/api/tournaments")]
    [InlineData("GET", "/api/tournaments/0199c5a8-0000-7000-8000-000000000000")]
    [InlineData("GET", "/api/hands/0199c5a8-0000-7000-8000-000000000000")]
    [InlineData("GET", "/api/performance")]
    [InlineData("GET", "/api/statistics")]
    [InlineData("GET", "/api/statistics/all-in")]
    [InlineData("GET", "/api/statistics/breakdowns")]
    [InlineData("GET", "/api/ranges/opening")]
    [InlineData("GET", "/api/ranges/defence")]
    [InlineData("GET", "/api/training/opening/spot")]
    [InlineData("POST", "/api/training/opening/answers")]
    [InlineData("GET", "/api/training/opening/progress")]
    [InlineData("GET", "/api/training/sizing/spot")]
    [InlineData("POST", "/api/training/sizing/answers")]
    [InlineData("GET", "/api/training/sizing/progress")]
    [InlineData("GET", "/api/training/sizing/played")]
    [InlineData("GET", "/api/leaks")]
    [InlineData("POST", "/api/leaks/explanations")]
    [InlineData("GET", "/api/bankroll")]
    [InlineData("GET", "/api/me/export")]
    [InlineData("DELETE", "/api/me")]
    [InlineData("GET", "/api/progress")]
    [InlineData("POST", "/api/progress/plan/rebuild")]
    [InlineData("PUT", "/api/bankroll/settings")]
    [InlineData("POST", "/api/bankroll/movements")]
    [InlineData("DELETE", "/api/bankroll/movements/0199c5a8-0000-7000-8000-000000000000")]
    [InlineData("GET", "/api/tournaments/0199c5a8-0000-7000-8000-000000000000/debrief")]
    [InlineData("POST", "/api/tournaments/0199c5a8-0000-7000-8000-000000000000/debrief")]
    [InlineData("GET", "/api/tournaments/0199c5a8-0000-7000-8000-000000000000/review")]
    [InlineData("POST", "/api/tournaments/0199c5a8-0000-7000-8000-000000000000/review")]
    [InlineData("POST", "/api/tournaments/0199c5a8-0000-7000-8000-000000000000/review/hands/0199c5a8-0000-7000-8000-000000000001")]
    [InlineData("GET", "/api/progress/review")]
    [InlineData("POST", "/api/progress/review")]
    [InlineData("GET", "/api/billing")]
    [InlineData("POST", "/api/billing/checkout")]
    [InlineData("POST", "/api/billing/topup")]
    [InlineData("POST", "/api/billing/portal")]
    [InlineData("POST", "/api/billing/change")]
    [InlineData("POST", "/api/auth/hud/revoke")]
    [InlineData("GET", "/api/opponents")]
    [InlineData("GET", "/api/opponents/0199c5a8-0000-7000-8000-000000000000")]
    [InlineData("PUT", "/api/opponents/0199c5a8-0000-7000-8000-000000000000/note")]
    [InlineData("DELETE", "/api/opponents/0199c5a8-0000-7000-8000-000000000000/note")]
    [InlineData("PUT", "/api/opponents/0199c5a8-0000-7000-8000-000000000000/tags")]
    [InlineData("GET", "/api/opponents/0199c5a8-0000-7000-8000-000000000000/exploit")]
    [InlineData("GET", "/api/opponents/0199c5a8-0000-7000-8000-000000000000/coaching")]
    [InlineData("POST", "/api/opponents/0199c5a8-0000-7000-8000-000000000000/coaching")]
    [InlineData("GET", "/api/hud/account")]
    [InlineData("POST", "/api/hud/ai-note")]
    [InlineData("POST", "/api/hud/exploit-tips")]
    [InlineData("POST", "/api/hud/sync")]
    [InlineData("GET", "/api/hud/opponents")]
    [InlineData("GET", "/api/hud/opponents/testplayer")]
    [InlineData("GET", "/api/admin")]
    [InlineData("GET", "/api/admin/ai-usage")]
    [InlineData("PUT", "/api/admin/grants")]
    [InlineData("DELETE", "/api/admin/grants/0199c5a8-0000-7000-8000-000000000000")]
    public async Task Api_endpoints_answer_401_problem_details_to_anonymous_callers(string method, string path)
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", await ErrorCodeAsync(response));
    }

    [Theory]
    [InlineData("POST", "/api/auth/logout")]
    [InlineData("PUT", "/api/me/preferences")]
    [InlineData("POST", "/api/import/files")]
    [InlineData("POST", "/api/poker-accounts/0199c5a8-0000-7000-8000-000000000000/confirm")]
    [InlineData("DELETE", "/api/poker-accounts/0199c5a8-0000-7000-8000-000000000000")]
    [InlineData("POST", "/api/leaks/explanations")]
    [InlineData("POST", "/api/training/opening/answers")]
    [InlineData("POST", "/api/training/sizing/answers")]
    [InlineData("PUT", "/api/bankroll/settings")]
    [InlineData("POST", "/api/bankroll/movements")]
    [InlineData("DELETE", "/api/bankroll/movements/0199c5a8-0000-7000-8000-000000000000")]
    [InlineData("DELETE", "/api/me")]
    [InlineData("POST", "/api/progress/plan/rebuild")]
    [InlineData("POST", "/api/tournaments/0199c5a8-0000-7000-8000-000000000000/debrief")]
    [InlineData("POST", "/api/tournaments/0199c5a8-0000-7000-8000-000000000000/review")]
    [InlineData("POST", "/api/tournaments/0199c5a8-0000-7000-8000-000000000000/review/hands/0199c5a8-0000-7000-8000-000000000001")]
    [InlineData("POST", "/api/progress/review")]
    [InlineData("POST", "/api/billing/checkout")]
    [InlineData("POST", "/api/billing/topup")]
    [InlineData("POST", "/api/billing/portal")]
    [InlineData("POST", "/api/billing/change")]
    [InlineData("PUT", "/api/me/display-name")]
    [InlineData("POST", "/api/me/password")]
    [InlineData("POST", "/api/me/reset")]
    [InlineData("PUT", "/api/opponents/0199c5a8-0000-7000-8000-000000000000/note")]
    [InlineData("DELETE", "/api/opponents/0199c5a8-0000-7000-8000-000000000000/note")]
    [InlineData("PUT", "/api/opponents/0199c5a8-0000-7000-8000-000000000000/tags")]
    [InlineData("POST", "/api/opponents/0199c5a8-0000-7000-8000-000000000000/coaching")]
    [InlineData("POST", "/api/auth/hud/revoke")]
    [InlineData("POST", "/api/hud/sync")]
    public async Task Unsafe_requests_without_an_anti_forgery_token_are_rejected(string method, string path)
    {
        await using var factory = new ApiFactory(signedIn: true);

        // HTTPS: outside Development the anti-forgery cookie is Secure-only, and the antiforgery system
        // refuses to run on a plain-HTTP request in that configuration.
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
        });

        // Each endpoint gets a body it accepts: the upload declares multipart/form-data only, and any
        // other media type is refused (415) by routing before the anti-forgery filter runs.
        HttpContent content = path == "/api/import/files"
            ? new MultipartFormDataContent { { new ByteArrayContent("hands"u8.ToArray()), "files", "hands.txt" } }
            : JsonContent.Create(new { language = "fr" });
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative)) { Content = content };
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("INVALID_ANTIFORGERY_TOKEN", await ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Unknown_routes_are_404_even_for_anonymous_callers()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/api/nothing-here", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("NOT_FOUND", await ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Sign_in_starts_a_google_authorization_code_flow_with_pkce()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync(
            new Uri("/api/auth/login?returnUrl=%2Fperformance&language=fr", UriKind.Relative),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location;
        Assert.NotNull(location);
        Assert.Equal("accounts.google.com", location.Host);
        Assert.Contains("response_type=code", location.Query, StringComparison.Ordinal);
        Assert.Contains("code_challenge=", location.Query, StringComparison.Ordinal);
        Assert.Contains("client_id=test-client-id", location.Query, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("http://localhost/signin-google"), location.Query, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://evil.example/steal")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    public async Task Sign_in_refuses_to_redirect_outside_the_site(string returnUrl)
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync(
            new Uri($"/api/auth/login?returnUrl={Uri.EscapeDataString(returnUrl)}", UriKind.Relative),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Startup_fails_fast_when_the_google_client_is_not_configured()
    {
        await using var factory = new ApiFactory(googleClientId: string.Empty);

        var exception = Record.Exception(() => factory.CreateClient());

        Assert.NotNull(exception);
        Assert.Contains("Authentication:Google:ClientId", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("GET", "/api/admin")]
    [InlineData("GET", "/api/admin/ai-usage")]
    [InlineData("PUT", "/api/admin/grants")]
    [InlineData("DELETE", "/api/admin/grants/0199c5a8-0000-7000-8000-000000000000")]
    public async Task Administration_is_refused_to_accounts_that_are_not_administrators(string method, string path)
    {
        await using var factory = new ApiFactory(signedIn: true);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        if (method != "GET")
        {
            request.Content = JsonContent.Create(new { email = "jo@example.com", reason = "test" });
        }

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("ADMIN_REQUIRED", await ErrorCodeAsync(response));
    }

    [Fact]
    public async Task The_stripe_webhook_needs_no_session_or_csrf_token_but_a_valid_signature()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var content = new StringContent("""{"id":"evt_1","type":"customer.subscription.updated","data":{"object":{"customer":"cus_1"}}}""");
        content.Headers.Add("Stripe-Signature", "t=1,v1=forged");

        var response = await client.PostAsync(new Uri("/api/billing/webhook", UriKind.Relative), content, TestContext.Current.CancellationToken);

        // Billing is off in tests (no Stripe key): the event is refused, never processed, and not a 401.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return body.RootElement.GetProperty("code").GetString();
    }
}
