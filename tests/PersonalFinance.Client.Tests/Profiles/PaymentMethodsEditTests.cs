using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using PersonalFinance.Client;
using Xunit;

namespace PersonalFinance.Client.Tests.Profiles;

public sealed partial class PaymentMethodsPageTests
{
    [Theory]
    [InlineData("owner", 2)]
    [InlineData("editor", 2)]
    [InlineData("view_only", 0)]
    public async Task Edit_controls_follow_role_and_cash_has_only_a_nickname(string role, int buttons)
    {
        var handler = new EditHandler { Role = role };
        await using var context = CreateContext(handler, Route(Guid.NewGuid()));
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("•••• 1111", page.Markup));
        Assert.Equal(buttons, page.FindAll("button").Count(button => button.TextContent == "Edit"));
        if (buttons == 0) return;

        page.Find("li:first-child button").Click();
        page.WaitForAssertion(() => Assert.NotNull(page.Find("#edit-payment-method-nickname")));
        Assert.Empty(page.FindAll("#edit-payment-method-number"));
        page.Find("#edit-payment-method-nickname").Input("  Wallet  ");
        EditButton(page, "Save changes").Click();
        page.WaitForAssertion(() => Assert.Contains("Payment method updated.", page.Markup));
        var edit = Assert.Single(handler.Writes);
        Assert.Equal(handler.CashId, edit.Id);
        Assert.Equal("  Wallet  ", edit.Body.GetProperty("nickname").GetString());
        Assert.Equal(JsonValueKind.Null, edit.Body.GetProperty("number").ValueKind);
        Assert.Equal(0, handler.Reveals);
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("lost")]
    public async Task Edit_draft_waits_for_a_successful_explicit_refresh_and_separate_submission(string outcome)
    {
        var handler = new EditHandler { Outcome = outcome };
        await using var context = CreateContext(handler, Route(Guid.NewGuid()));
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("•••• 1111", page.Markup));
        EditButton(page, "Edit", "li:last-child").Click();
        Assert.Equal("password", page.Find("#edit-payment-method-number").GetAttribute("type"));
        Assert.Equal("off", page.Find("#edit-payment-method-number").GetAttribute("autocomplete"));
        Assert.Equal("", page.Find("#edit-payment-method-number").GetAttribute("value") ?? "");
        Assert.Equal("Original", page.Find("#edit-payment-method-nickname").GetAttribute("value"));
        page.Find("#edit-payment-method-number").Input("5555-5555 5555 4444");
        page.Find("#edit-payment-method-nickname").Input("My draft");
        EditButton(page, "Save changes").Click();
        page.WaitForAssertion(() => Assert.Contains("Refresh payment methods", page.Markup));
        Assert.True(EditButton(page, "Save changes").HasAttribute("disabled"));
        Assert.Single(handler.Writes);
        Assert.Equal(1, handler.Lists);

        handler.FailList = true;
        EditButton(page, "Refresh payment methods", "[role=dialog]").Click();
        page.WaitForAssertion(() => Assert.Contains("couldn't refresh", page.Find("[role=dialog]").TextContent));
        Assert.True(EditButton(page, "Save changes").HasAttribute("disabled"));
        handler.FailList = false;
        handler.Version = EditHandler.SecondVersion;
        handler.CardNickname = "Other editor";
        EditButton(page, "Refresh payment methods", "[role=dialog]").Click();
        page.WaitForAssertion(() => Assert.Contains("Other editor", page.Find("[role=dialog]").TextContent));
        Assert.Equal("My draft", page.Find("#edit-payment-method-nickname").GetAttribute("value"));
        Assert.Equal("5555-5555 5555 4444", page.Find("#edit-payment-method-number").GetAttribute("value"));
        Assert.Single(handler.Writes);
        EditButton(page, "Save changes").Click();
        page.WaitForAssertion(() => Assert.Contains("Payment method updated.", page.Markup));
        Assert.Empty(page.FindAll("[role=dialog]"));
        Assert.Equal(new[] { $"\"{EditHandler.FirstVersion}\"", $"\"{EditHandler.SecondVersion}\"" }, handler.Writes.Select(write => write.Version));
        Assert.All(handler.Writes, write => Assert.True(write.HasProof));
        Assert.Equal(0, handler.Reveals);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "Nickname")]
    [InlineData(HttpStatusCode.Conflict, "Number")]
    public async Task Edit_field_feedback_allows_a_corrected_submission_without_refresh(HttpStatusCode status, string field)
    {
        var handler = new EditHandler { FieldError = (status, field) };
        await using var context = CreateContext(handler, Route(Guid.NewGuid()));
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("•••• 1111", page.Markup));
        EditButton(page, "Edit", "li:last-child").Click();
        EditButton(page, "Save changes").Click();
        page.WaitForAssertion(() => Assert.Contains("Check the " + field, page.Find("[role=dialog]").TextContent));
        Assert.False(EditButton(page, "Save changes").HasAttribute("disabled"));
        Assert.Equal(1, handler.Lists);
        Assert.Single(handler.Writes);
    }

    [Theory]
    [InlineData("close")]
    [InlineData("route")]
    [InlineData("signout")]
    public async Task Leaving_edit_discards_the_draft_and_ignores_delayed_responses(string action)
    {
        var handler = new EditHandler { Pending = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var context = CreateContext(handler, Route(Guid.NewGuid()));
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("•••• 1111", page.Markup));
        EditButton(page, "Edit", "li:last-child").Click();
        page.Find("#edit-payment-method-number").Input("5555555555554444");
        var submit = EditButton(page, "Save changes").ClickAsync(new());
        page.WaitForAssertion(() => Assert.Single(handler.Writes));
        if (action == "close") EditButton(page, "Close", "[role=dialog]").Click();
        if (action == "route") context.Services.GetRequiredService<NavigationManager>().NavigateTo(Route(Guid.NewGuid()));
        if (action == "signout") await page.InvokeAsync(() => context.Services.GetRequiredService<PersonalFinance.Client.Accounts.BffAuthenticationStateProvider>().NotifySignedOut());
        handler.Pending.SetResult(new(HttpStatusCode.Forbidden));
        await submit;
        Assert.Empty(page.FindAll("[role=dialog]"));
        Assert.DoesNotContain("5555555555554444", page.Markup);
        Assert.DoesNotContain("Payment method updated.", page.Markup);
    }

    private static AngleSharp.Dom.IElement EditButton(IRenderedComponent<App> page, string name, string scope = "") =>
        page.FindAll($"{scope} button").Single(button => button.TextContent == name);

    private sealed class EditHandler : HttpMessageHandler
    {
        internal const string FirstVersion = "AAAAAAAAAAE=";
        internal const string SecondVersion = "AAAAAAAAAAI=";
        public Guid CashId { get; } = Guid.NewGuid();
        public Guid CardId { get; } = Guid.NewGuid();
        public string Role { get; init; } = "owner";
        public string? Outcome { get; init; }
        public string Version { get; set; } = FirstVersion;
        public string CardNickname { get; set; } = "Original";
        public int Lists { get; private set; }
        public int Reveals { get; private set; }
        public bool FailList { get; set; }
        public (HttpStatusCode Status, string Field)? FieldError { get; init; }
        public List<(Guid Id, string Version, JsonElement Body, bool HasProof)> Writes { get; } = [];
        public TaskCompletionSource<HttpResponseMessage>? Pending { get; init; }
        private string? _cashNickname = "Cash";
        private string _suffix = "1111";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var parts = request.RequestUri!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts[^1] == "session") return Respond(new { authenticated = true, email = "editor@example.test" });
            if (parts[^1] == "antiforgery") return Respond(new { requestToken = "proof" });
            if (parts[^1] == "reveal") { Reveals++; return Respond(new { number = "4111111111111111" }); }
            if (request.Method == HttpMethod.Get)
            {
                Lists++;
                if (FailList) return new(HttpStatusCode.ServiceUnavailable);
                return Respond(new { profileId = Guid.Parse(parts[2]), profileName = "Home", role = Role, methods = new[] { Method(CashId), Method(CardId) } });
            }

            Assert.Equal(HttpMethod.Put, request.Method);
            var id = Guid.Parse(parts[^1]);
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
            Writes.Add((id, request.Headers.GetValues("If-Match").Single(), body, request.Headers.GetValues("X-CSRF-TOKEN").Single() == "proof"));
            if (Pending is not null) return await Pending.Task;
            if (FieldError is { } error) return Respond(new { errors = new Dictionary<string, string[]> { [error.Field] = ["Check the " + error.Field] } }, error.Status);
            if (Writes.Count == 1 && Outcome == "lost") throw new HttpRequestException("Synthetic lost response.");
            if (Writes.Count == 1 && Outcome == "stale") return Respond(new { code = "stale_payment_method" }, HttpStatusCode.Conflict);
            var nickname = body.GetProperty("nickname").GetString()?.Trim();
            if (id == CashId) _cashNickname = nickname;
            else
            {
                CardNickname = nickname!;
                if (!string.IsNullOrWhiteSpace(body.GetProperty("number").GetString())) _suffix = "4444";
            }
            Version = "AAAAAAAAAAM=";
            return Respond(Method(id));
        }

        private object Method(Guid id) => new
        {
            id, kind = id == CashId ? "cash" : "credit_card", nickname = id == CashId ? _cashNickname : CardNickname,
            maskedIdentifier = id == CashId ? null : "•••• " + _suffix, version = Version, isRetired = false
        };

        private static HttpResponseMessage Respond(object body, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = JsonContent.Create(body) };
    }
}
