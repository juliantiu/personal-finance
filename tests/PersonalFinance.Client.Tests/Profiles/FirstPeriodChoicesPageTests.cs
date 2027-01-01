using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MudBlazor.Services;
using PersonalFinance.Client;
using PersonalFinance.Client.Accounts;
using Xunit;

namespace PersonalFinance.Client.Tests.Profiles;

public sealed class FirstPeriodChoicesPageTests
{
    [Theory]
    [InlineData("owner", "Owner")]
    [InlineData("editor", "Editor")]
    [InlineData("view_only", "View only")]
    public async Task Participants_see_authoritative_choices_and_only_writers_get_the_save_form(string role, string label)
    {
        var id = Guid.NewGuid();
        var handler = new ChoicesHandler((_, _) => Task.FromResult(Choices(id, role)));
        await using var context = CreateContext(handler, id);

        var page = context.Render<App>();

        page.WaitForAssertion(() => Assert.Contains("Salary", page.Markup));
        Assert.Contains("Your access: " + label, page.Markup);
        Assert.Contains("Main currency: EUR", page.Markup);
        Assert.Contains("Income: Income", page.Markup);
        if (role == "view_only") Assert.DoesNotContain("Save first budget period", page.Markup);
        else Assert.Contains("Save first budget period", page.Markup);
        Assert.True(handler.CredentialsIncluded);
        Assert.Equal($"/api/budget-profiles/{id}/first-period-choices", handler.Paths.Single());
    }

    [Fact]
    public async Task Writer_can_edit_the_period_and_successful_save_opens_the_saved_period()
    {
        var profileId = Guid.NewGuid();
        var periodId = Guid.NewGuid();
        var handler = new ChoicesHandler((id, _) => Task.FromResult(Choices(id, "owner")),
            _ => new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = JsonContent.Create(new PersonalFinance.Contracts.Profiles.CreatedBudgetPeriodResponse(periodId, profileId))
            });
        await using var context = CreateContext(handler, profileId);
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("Save first budget period", page.Markup));

        page.Find("input[aria-label='Select category Income']").Change(true);
        page.Find("input[aria-label='Select subcategory Salary']").Change(true);
        page.Find("input[aria-label='Allocation for Salary']").Change("1.245");
        page.Find("button[type='submit']").Click();

        page.WaitForAssertion(() => Assert.EndsWith($"/budget-profiles/{profileId}/periods/{periodId}",
            context.Services.GetRequiredService<NavigationManager>().Uri));
        Assert.True(handler.CredentialsIncluded);
        Assert.NotNull(handler.PostedBody);
        using var posted = System.Text.Json.JsonDocument.Parse(handler.PostedBody!);
        var allocation = posted.RootElement.GetProperty("categories")[0].GetProperty("subcategories")[0]
            .GetProperty("allocationAmount").GetDecimal();
        Assert.Equal(1.245m, allocation);
    }

    [Fact]
    public async Task Uncertain_save_requires_a_status_check_before_explicit_retry_and_keeps_the_draft()
    {
        var profileId = Guid.NewGuid();
        var periodId = Guid.NewGuid();
        var postCount = 0;
        var handler = new ChoicesHandler((id, _) => Task.FromResult(Choices(id, "owner")),
            _ => ++postCount == 1
                ? throw new HttpRequestException("The response was lost.")
                : new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = JsonContent.Create(new PersonalFinance.Contracts.Profiles.CreatedBudgetPeriodResponse(periodId, profileId))
                });
        await using var context = CreateContext(handler, profileId);
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("Save first budget period", page.Markup));
        page.Find("input[aria-label='Select category Income']").Change(true);
        page.Find("input[aria-label='Select subcategory Salary']").Change(true);
        page.Find("input[aria-label='Allocation for Salary']").Change("8.25");

        page.Find("button[type='submit']").Click();
        page.WaitForAssertion(() => Assert.Contains("We couldn't confirm whether the period was saved", page.Markup));
        Assert.True(page.Find("button[type='submit']").HasAttribute("disabled"));
        Assert.Equal(1, handler.PostCount);

        page.FindAll("button").Single(button => button.TextContent.Contains("Check save status", StringComparison.Ordinal)).Click();
        page.WaitForAssertion(() => Assert.Contains("No first period was found", page.Markup));
        Assert.Equal("8.25", page.Find("input[aria-label='Allocation for Salary']").GetAttribute("value"));
        Assert.False(page.Find("button[type='submit']").HasAttribute("disabled"));
        Assert.Equal(1, handler.PostCount);

        page.Find("button[type='submit']").Click();
        page.WaitForAssertion(() => Assert.EndsWith($"/budget-profiles/{profileId}/periods/{periodId}",
            context.Services.GetRequiredService<NavigationManager>().Uri));
        Assert.Equal(2, handler.PostCount);
    }

    [Fact]
    public async Task Existing_period_conflict_requires_status_check_and_opens_the_period()
    {
        var profileId = Guid.NewGuid();
        var periodId = Guid.NewGuid();
        var handler = new ChoicesHandler((id, _) => Task.FromResult(Choices(id, "owner")),
            _ => new HttpResponseMessage(HttpStatusCode.Conflict)
            {
                Content = JsonContent.Create(new { title = "A first budget period has already been created or is currently being created." })
            }) { FirstPeriodId = periodId };
        await using var context = CreateContext(handler, profileId);
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("Save first budget period", page.Markup));
        page.Find("input[aria-label='Select category Income']").Change(true);
        page.Find("input[aria-label='Select subcategory Salary']").Change(true);

        page.Find("button[type='submit']").Click();

        page.WaitForAssertion(() => Assert.Contains("Check save status", page.Markup));
        Assert.True(page.Find("button[type='submit']").HasAttribute("disabled"));
        page.FindAll("button").Single(button => button.TextContent.Contains("Check save status", StringComparison.Ordinal)).Click();
        page.WaitForAssertion(() => Assert.EndsWith($"/budget-profiles/{profileId}/periods/{periodId}",
            context.Services.GetRequiredService<NavigationManager>().Uri));
    }

    [Fact]
    public async Task Changed_selection_conflict_offers_refresh_while_preserving_matching_draft_values()
    {
        var profileId = Guid.NewGuid();
        var handler = new ChoicesHandler((id, attempt) => Task.FromResult(Choices(id, "owner", childName:
                attempt == 1 ? "Salary" : "Updated salary")),
            _ => new HttpResponseMessage(HttpStatusCode.Conflict)
            {
                Content = JsonContent.Create(new { title = "Some choices changed or stopped tracking. Reload the available choices before saving again." })
            });
        await using var context = CreateContext(handler, profileId);
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("Save first budget period", page.Markup));
        page.Find("input[aria-label='Select category Income']").Change(true);
        page.Find("input[aria-label='Select subcategory Salary']").Change(true);
        page.Find("input[aria-label='Allocation for Salary']").Change("8.25");

        page.Find("button[type='submit']").Click();

        page.WaitForAssertion(() => Assert.Contains("Refresh available choices", page.Markup));
        Assert.True(page.Find("button[type='submit']").HasAttribute("disabled"));
        page.FindAll("button").Single(button => button.TextContent.Contains("Refresh available choices", StringComparison.Ordinal)).Click();
        page.WaitForAssertion(() => Assert.Contains("Updated salary", page.Markup));
        Assert.Equal("8.25", page.Find("input[aria-label='Allocation for Updated salary']").GetAttribute("value"));
        Assert.False(page.Find("button[type='submit']").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Revoked_access_during_conflict_check_keeps_retry_blocked()
    {
        var profileId = Guid.NewGuid();
        var handler = new ChoicesHandler((id, _) => Task.FromResult(Choices(id, "owner")),
            _ => new HttpResponseMessage(HttpStatusCode.Conflict)
            {
                Content = JsonContent.Create(new { title = "A first budget period has already been created or is currently being created." })
            }) { ProfileStatusCode = HttpStatusCode.NotFound };
        await using var context = CreateContext(handler, profileId);
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("Save first budget period", page.Markup));
        page.Find("input[aria-label='Select category Income']").Change(true);
        page.Find("input[aria-label='Select subcategory Salary']").Change(true);
        page.Find("button[type='submit']").Click();
        page.WaitForAssertion(() => Assert.Contains("Check save status", page.Markup));

        page.FindAll("button").Single(button => button.TextContent.Contains("Check save status", StringComparison.Ordinal)).Click();

        page.WaitForAssertion(() => Assert.Contains("profile is unavailable or access was removed", page.Markup));
        Assert.True(page.Find("button[type='submit']").HasAttribute("disabled"));
        Assert.Equal(1, handler.PostCount);
    }

    [Fact]
    public async Task Loading_empty_result_failure_and_retry_are_distinct()
    {
        var id = Guid.NewGuid();
        var completion = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new ChoicesHandler((_, _) => completion.Task);
        await using var context = CreateContext(handler, id);
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("Loading first-period choices", page.Markup));
        Assert.DoesNotContain("No categories", page.Markup);
        completion.SetResult(Choices(id, "owner", empty: true));
        page.WaitForAssertion(() => Assert.Contains("No categories or subcategories are currently available to select.", page.Markup));
        Assert.DoesNotContain("role=\"alert\"", page.Markup);
    }

    [Fact]
    public async Task Profile_route_change_loads_the_new_profile()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var handler = new ChoicesHandler((profileId, attempt) => Task.FromResult(attempt == 1
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : Choices(profileId, "editor")));
        await using var context = CreateContext(handler, firstId);
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("We couldn't load first-period choices", page.Markup));

        context.Services.GetRequiredService<NavigationManager>().NavigateTo($"/budget-profiles/{secondId}/first-period-choices");
        page.WaitForAssertion(() => Assert.Contains("Salary", page.Markup));
        var otherId = Guid.Parse(context.Services.GetRequiredService<NavigationManager>().Uri.Split('/')[^2]);
        Assert.Equal(secondId, otherId);
        Assert.Equal($"/api/budget-profiles/{secondId}/first-period-choices", handler.Paths.Last());
        Assert.DoesNotContain(firstId.ToString(), page.Markup);
    }

    [Fact]
    public async Task Late_response_from_previous_profile_cannot_replace_current_choices()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var firstResponse = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondResponse = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new ChoicesHandler((profileId, _) => profileId == firstId ? firstResponse.Task : secondResponse.Task);
        await using var context = CreateContext(handler, firstId);
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("Loading first-period choices", page.Markup));

        context.Services.GetRequiredService<NavigationManager>().NavigateTo($"/budget-profiles/{secondId}/first-period-choices");
        secondResponse.SetResult(Choices(secondId, "editor", childName: "Second salary"));
        page.WaitForAssertion(() => Assert.Contains("Second salary", page.Markup));
        firstResponse.SetResult(Choices(firstId, "owner", childName: "First salary"));

        await Task.Delay(50, Xunit.TestContext.Current.CancellationToken);
        Assert.Contains("Second salary", page.Markup);
        Assert.DoesNotContain("First salary", page.Markup);
    }

    [Fact]
    public async Task Failed_load_can_be_retried()
    {
        var id = Guid.NewGuid();
        var handler = new ChoicesHandler((profileId, attempt) => Task.FromResult(attempt == 1
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : Choices(profileId, "owner")));
        await using var context = CreateContext(handler, id);
        var page = context.Render<App>();
        page.WaitForAssertion(() => Assert.Contains("We couldn't load first-period choices", page.Markup));
        page.FindAll("button").Single(button => button.TextContent.Contains("Try again")).Click();
        page.WaitForAssertion(() => Assert.Contains("Salary", page.Markup));
        Assert.Equal(2, handler.Paths.Count);
    }

    [Fact]
    public async Task Unavailable_profile_does_not_show_choices_and_session_loss_redirects()
    {
        var id = Guid.NewGuid();
        await using (var context = CreateContext(new ChoicesHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound))), id))
        {
            var page = context.Render<App>();
            page.WaitForAssertion(() => Assert.Contains("First-period choices unavailable", page.Markup));
            Assert.DoesNotContain("Main currency", page.Markup);
        }

        await using var unauthenticatedContext = CreateContext(new ChoicesHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized))), id);
        var signedOut = unauthenticatedContext.Render<App>();
        signedOut.WaitForAssertion(() => Assert.Contains("returnUrl=%2Fbudget-profiles%2F" + id + "%2Ffirst-period-choices",
            unauthenticatedContext.Services.GetRequiredService<NavigationManager>().Uri));
        Assert.DoesNotContain("Salary", signedOut.Markup);
    }

    private static HttpResponseMessage Choices(Guid id, string role, bool empty = false, string childName = "Salary") => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new
        {
            profileId = id,
            role,
            mainCurrency = "EUR",
            categories = empty ? Array.Empty<object>() : new object[]
            {
                new
                {
                    id = Guid.Parse("11111111-1111-1111-1111-111111111111"), name = "Income", kind = "income",
                    subcategories = new object[] { new { id = Guid.Parse("22222222-2222-2222-2222-222222222222"), name = childName } }
                }
            }
        })
    };

    private static BunitContext CreateContext(ChoicesHandler handler, Guid profileId)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddMudServices();
        context.Services.RemoveAll<IAuthorizationService>();
        context.Services.AddAuthorizationCore();
        context.Services.AddSingleton(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") });
        context.Services.AddSingleton<BffAuthenticationStateProvider>();
        context.Services.AddSingleton<AuthenticationStateProvider>(provider => provider.GetRequiredService<BffAuthenticationStateProvider>());
        context.Services.GetRequiredService<NavigationManager>().NavigateTo($"/budget-profiles/{profileId}/first-period-choices");
        return context;
    }

    private sealed class ChoicesHandler(Func<Guid, int, Task<HttpResponseMessage>> respond,
        Func<HttpRequestMessage, HttpResponseMessage>? postRespond = null) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public bool CredentialsIncluded { get; private set; }
        public string? PostedBody { get; private set; }
        public int PostCount { get; private set; }
        public Guid? FirstPeriodId { get; init; }
        public HttpStatusCode ProfileStatusCode { get; init; } = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/api/auth/session")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { authenticated = true, email = "person@example.test" }) };
            if (request.RequestUri.AbsolutePath == "/api/auth/antiforgery")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { requestToken = "synthetic-csrf" }) };
            Paths.Add(request.RequestUri.AbsolutePath);
            CredentialsIncluded = request.Options.TryGetValue(new HttpRequestOptionsKey<IDictionary<string, object>>("WebAssemblyFetchOptions"), out var options)
                && options.TryGetValue("credentials", out var credentials) && Equals(credentials, "include");
            if (request.Method == HttpMethod.Post)
            {
                PostCount++;
                PostedBody = await request.Content!.ReadAsStringAsync(cancellationToken);
                return postRespond?.Invoke(request) ?? new HttpResponseMessage(HttpStatusCode.BadRequest);
            }
            if (request.RequestUri.AbsolutePath.Trim('/').Split('/').Length == 3)
                return new HttpResponseMessage(ProfileStatusCode)
                {
                    Content = JsonContent.Create(new PersonalFinance.Contracts.Profiles.ProfileDetailsResponse(
                        Guid.Parse(request.RequestUri.Segments[^1].TrimEnd('/')), "Profile", "GBP", [], "owner", [], [], [], FirstPeriodId))
                };
            if (request.RequestUri.AbsolutePath.Contains("/periods/", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new
                    {
                        id = Guid.NewGuid(), profileId = Guid.Parse(request.RequestUri.Segments[3].TrimEnd('/')), startDate = "2026-11-21", endDate = "2026-11-21",
                        mainCurrency = "GBP", role = "owner", categories = Array.Empty<object>()
                    })
                };
            var id = Guid.Parse(request.RequestUri.Segments[^2].TrimEnd('/'));
            return await respond(id, Paths.Count);
        }
    }
}
