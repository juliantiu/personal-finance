using System.Net;
using System.Net.Http.Json;
using Bunit;
using PersonalFinance.Client;
using PersonalFinance.Contracts.Profiles;
using Xunit;

namespace PersonalFinance.Client.Tests.Profiles;

public sealed partial class PaymentMethodsPageTests
{
    [Theory]
    [InlineData("owner", true)]
    [InlineData("editor", true)]
    [InlineData("view_only", false)]
    public async Task Payment_methods_show_retired_history_and_offer_retirement_only_for_active_cards(string role, bool canWrite)
    {
        var handler = new LifecycleHandler { Role = role, IncludeHistory = true };
        await using var context = CreateContext(handler, Route(Guid.NewGuid()));
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("•••• 1111", page.Markup));
        var active = page.Find("[aria-label='Profile payment methods']");
        var retired = page.Find("[aria-label='Retired cards']");
        Assert.Contains("Cash", active.TextContent);
        Assert.DoesNotContain("•••• 4444", active.TextContent);
        Assert.Contains("•••• 4444", retired.TextContent);
        Assert.DoesNotContain("Retire card", retired.TextContent);
        Assert.Equal(canWrite, retired.TextContent.Contains("Reveal card", StringComparison.Ordinal));
        Assert.Equal(canWrite, retired.TextContent.Contains("Edit", StringComparison.Ordinal));
        Assert.Equal(canWrite ? 1 : 0, page.FindAll("button").Count(button => button.TextContent == "Retire card"));
    }

    [Theory]
    [InlineData("stale", false)]
    [InlineData("lost", true)]
    public async Task Retirement_refreshes_after_conflict_and_only_retries_an_active_card_by_explicit_action(string outcome, bool retiredRemotely)
    {
        var handler = new LifecycleHandler { RetirementOutcome = outcome };
        await using var context = CreateContext(handler, Route(Guid.NewGuid()));
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("•••• 1111", page.Markup));
        EditButton(page, "Retire card").Click();
        const string confirmation = "[aria-label='Confirm card retirement']";
        Assert.Contains("Travel", page.Find(confirmation).TextContent);
        EditButton(page, "Confirm retirement", confirmation).Click();
        page.WaitForAssertion(() => Assert.Contains("Refresh payment methods", page.Find(confirmation).TextContent));
        Assert.Single(handler.RetirementVersions);
        Assert.Equal(1, handler.Loads);
        Assert.DoesNotContain(page.FindAll(confirmation + " button"), button => button.TextContent == "Confirm retirement");

        handler.Retired = retiredRemotely;
        handler.Version = EditHandler.SecondVersion;
        EditButton(page, "Refresh payment methods", confirmation).Click();
        if (retiredRemotely)
        {
            page.WaitForAssertion(() => Assert.Contains("already retired", page.Markup));
            Assert.Contains("Travel", page.Find("[aria-label='Retired cards']").TextContent);
            Assert.Single(handler.RetirementVersions);
            Assert.DoesNotContain(page.FindAll("button"), button => button.TextContent == "Retire card");
            return;
        }

        page.WaitForAssertion(() => Assert.Contains("Confirm retirement", page.Find(confirmation).TextContent));
        Assert.Single(handler.RetirementVersions);
        EditButton(page, "Confirm retirement", confirmation).Click();
        page.WaitForAssertion(() => Assert.Contains("Card retired.", page.Markup));
        Assert.Equal(new[] { EditHandler.FirstVersion, EditHandler.SecondVersion }, handler.RetirementVersions);
        Assert.Contains("Travel", page.Find("[aria-label='Retired cards']").TextContent);
    }

    [Fact]
    public async Task Restore_conflict_keeps_draft_until_refresh_and_displays_the_masked_restored_card()
    {
        var handler = new LifecycleHandler { Retired = true, RestoreConflict = true };
        await using var context = CreateContext(handler, Route(Guid.NewGuid()));
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("•••• 1111", page.Markup));
        page.Find("#card-number").Input("4111-1111 1111 1111");
        page.Find("#card-nickname").Input("  New name  ");
        EditButton(page, "Save card").Click();
        page.WaitForAssertion(() => Assert.Contains("Refresh payment methods", page.Markup));
        Assert.Single(handler.SaveRequests);
        Assert.DoesNotContain(page.FindAll("button"), button => button.TextContent == "Retry save");
        EditButton(page, "Refresh payment methods").Click();
        page.WaitForAssertion(() => Assert.Contains("Retry save", page.Markup));
        Assert.Equal("4111-1111 1111 1111", page.Find("#card-number").GetAttribute("value"));
        Assert.Equal("  New name  ", page.Find("#card-nickname").GetAttribute("value"));
        Assert.Single(handler.SaveRequests);
        EditButton(page, "Retry save").Click();
        page.WaitForAssertion(() => Assert.Contains("Card restored.", page.Markup));
        Assert.Contains("New name", page.Find("[aria-label='Profile payment methods']").TextContent);
        Assert.Empty(page.FindAll("[aria-label='Retired cards']"));
        Assert.Equal("", page.Find("#card-number").GetAttribute("value") ?? "");
        Assert.Equal(2, handler.SaveRequests.Count);
    }

    private sealed class LifecycleHandler : HttpMessageHandler
    {
        private readonly Guid _cardId = Guid.NewGuid();
        private readonly Guid _cashId = Guid.NewGuid();
        private readonly Guid _otherId = Guid.NewGuid();
        private string _nickname = "Travel";
        public string Role { get; init; } = "owner";
        public bool IncludeHistory { get; init; }
        public bool Retired { get; set; }
        public string Version { get; set; } = EditHandler.FirstVersion;
        public string? RetirementOutcome { get; init; }
        public bool RestoreConflict { get; init; }
        public List<string> RetirementVersions { get; } = [];
        public List<SaveCardRequest> SaveRequests { get; } = [];
        public int Loads { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (path[^1] == "session") return Respond(new { authenticated = true, email = "person@example.test" });
            if (path[^1] == "antiforgery") return Respond(new { requestToken = "proof" });
            if (request.Method == HttpMethod.Get)
            {
                Loads++;
                var methods = new List<ProfilePaymentMethodDetailsResponse> { new(_cashId, "cash", Version: Version), Card() };
                if (IncludeHistory) methods.Add(new(_otherId, "credit_card", "•••• 4444", Version, true, "History"));
                return Respond(new ProfilePaymentMethodsResponse(Guid.Parse(path[2]), "Home", Role, methods));
            }

            Assert.Equal("proof", request.Headers.GetValues("X-CSRF-TOKEN").Single());
            if (request.Method == HttpMethod.Delete)
            {
                Assert.Equal(_cardId, Guid.Parse(path[^1]));
                RetirementVersions.Add(request.Headers.GetValues("If-Match").Single().Trim('"'));
                if (RetirementVersions.Count == 1 && RetirementOutcome == "stale") return Stale();
                if (RetirementVersions.Count == 1 && RetirementOutcome == "lost") throw new HttpRequestException("Synthetic lost response.");
                Retired = true;
            }
            else
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                var body = (await request.Content!.ReadFromJsonAsync<SaveCardRequest>(cancellationToken: cancellationToken))!;
                SaveRequests.Add(body);
                if (SaveRequests.Count == 1 && RestoreConflict) return Stale();
                Retired = false;
                _nickname = body.Nickname!.Trim();
            }
            Version = "AAAAAAAAAAM=";
            return Respond(Card());
        }

        private ProfilePaymentMethodDetailsResponse Card() => new(_cardId, "credit_card", "•••• 1111", Version, Retired, _nickname);

        private static HttpResponseMessage Stale() => Respond(new { code = "stale_payment_method" }, HttpStatusCode.Conflict);

        private static HttpResponseMessage Respond(object body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = JsonContent.Create(body) };
    }
}
