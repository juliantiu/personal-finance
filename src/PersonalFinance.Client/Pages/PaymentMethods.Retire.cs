using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PersonalFinance.Contracts.Profiles;

namespace PersonalFinance.Client.Pages;

public partial class PaymentMethods
{
    private ProfilePaymentMethodDetailsResponse? _retireMethod;
    private string? _retirementError;
    private string? _retirementNotice;
    private bool _retiring;
    private bool _retirementNeedsRefresh;
    private int _retirementGeneration;
    private CancellationTokenSource? _retirementCancellation;

    private void OpenRetirement(ProfilePaymentMethodDetailsResponse method)
    {
        if (_saving || _retireMethod is not null || _methods?.Role is not ("owner" or "editor") ||
            method.Kind != "credit_card" || method.IsRetired || method.Version is null) return;
        CloseReveal();
        CloseEdit();
        _editNotice = _retirementNotice = null;
        _retireMethod = method;
    }

    private void CloseRetirement()
    {
        ++_retirementGeneration;
        _retirementCancellation?.Cancel();
        _retireMethod = null;
        _retirementError = null;
        _retiring = _retirementNeedsRefresh = false;
    }

    private async Task RefreshRetirementAsync()
    {
        if (!_retirementNeedsRefresh || _loading || _retireMethod is not { } previous) return;
        var generation = _retirementGeneration;
        await LoadAsync();
        if (generation != _retirementGeneration) return;
        if (_methods is null)
        {
            _retirementError = "We couldn't refresh payment methods. Try refreshing again before retiring this card.";
            return;
        }

        var current = _methods.Methods.SingleOrDefault(method => method.Id == previous.Id && method.Kind == "credit_card");
        if (current?.Version is null || current.IsRetired)
        {
            CloseRetirement();
            _retirementNotice = current?.IsRetired == true
                ? "This card is already retired." : "This card is no longer available.";
            return;
        }

        _retireMethod = current;
        _retirementNeedsRefresh = false;
        _retirementError = "Review the current card details before choosing whether to retire it.";
    }

    // Comment ID: METHOD-184. Sends one versioned retirement and requires authoritative refresh for stale or uncertain outcomes.
    private async Task SubmitRetirementAsync()
    {
        if (_retiring || _retirementNeedsRefresh || _methods?.Role is not ("owner" or "editor") ||
            _retireMethod is not { Version: { } version } method) return;
        var generation = ++_retirementGeneration;
        var profile = ProfileId;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _retirementCancellation = cancellation;
        var token = cancellation.Token;
        _retiring = true;
        _retirementError = null;
        var sent = false;

        try
        {
            using var proofRequest = CardRequest(HttpMethod.Get, "api/auth/antiforgery");
            using var proofResponse = await Http.SendAsync(proofRequest, token);
            if (generation != _retirementGeneration) return;
            if (proofResponse.StatusCode == HttpStatusCode.Unauthorized) { CardSessionLost(profile); return; }
            proofResponse.EnsureSuccessStatusCode();
            var proof = await proofResponse.Content.ReadFromJsonAsync<CardProof>(cancellationToken: token);
            if (generation != _retirementGeneration) return;
            if (string.IsNullOrWhiteSpace(proof?.RequestToken)) throw new JsonException("Missing request proof.");

            using var request = CardRequest(HttpMethod.Delete, $"api/budget-profiles/{profile}/payment-methods/{method.Id}");
            request.Headers.Add("X-CSRF-TOKEN", proof.RequestToken);
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
            sent = true;
            using var response = await Http.SendAsync(request, token);
            if (generation != _retirementGeneration) return;
            if (response.StatusCode == HttpStatusCode.Unauthorized) { CardSessionLost(profile); return; }
            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                ResetCardDraft();
                if (_methods is not null) _methods = _methods with { Role = "view_only" };
                return;
            }
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                CloseRetirement();
                _retirementNotice = "This card is no longer available.";
                await LoadAsync();
                return;
            }
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict)
            {
                _retirementNeedsRefresh = true;
                _retirementError = "Refresh payment methods to review the card before trying again.";
                return;
            }
            response.EnsureSuccessStatusCode();
            var retired = await response.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(cancellationToken: token);
            if (generation != _retirementGeneration) return;
            if (retired is not { Kind: "credit_card", IsRetired: true } || retired.Id != method.Id ||
                string.IsNullOrWhiteSpace(retired.Version))
                throw new JsonException("Missing retired card details.");

            CloseRetirement();
            _retirementNotice = "Card retired.";
            await LoadAsync();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            if (generation != _retirementGeneration) return;
            _retirementNeedsRefresh = sent;
            _retirementError = sent
                ? "We couldn't confirm whether the card was retired. Refresh payment methods before trying again."
                : "We couldn't prepare your request. Please try again.";
        }
        finally
        {
            if (generation == _retirementGeneration) _retiring = false;
            if (ReferenceEquals(_retirementCancellation, cancellation)) _retirementCancellation = null;
        }
    }
}
