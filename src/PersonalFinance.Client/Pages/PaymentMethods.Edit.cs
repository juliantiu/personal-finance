using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PersonalFinance.Contracts.Profiles;

namespace PersonalFinance.Client.Pages;

public partial class PaymentMethods
{
    private ProfilePaymentMethodDetailsResponse? _editMethod;
    private string _editNickname = "";
    private string _editNumber = "";
    private string? _editError;
    private string? _editNicknameError;
    private string? _editNumberError;
    private string? _editNotice;
    private bool _editSucceeded;
    private bool _editing;
    private bool _editNeedsRefresh;
    private bool _refreshingEdit;
    private int _editGeneration;
    private CancellationTokenSource? _editCancellation;

    private void OpenEdit(ProfilePaymentMethodDetailsResponse method)
    {
        if (_methods?.Role is not ("owner" or "editor") || method.Version is null) return;
        CloseReveal();
        CloseEdit();
        _editNotice = null;
        _editMethod = method;
        _editNickname = method.Nickname ?? "";
    }

    private void CloseEdit()
    {
        ++_editGeneration;
        _editCancellation?.Cancel();
        _editMethod = null;
        _editNickname = _editNumber = "";
        _editError = _editNumberError = _editNicknameError = null;
        _editing = _refreshingEdit = _editNeedsRefresh = false;
    }

    private void EditVisibilityChanged(bool visible)
    {
        if (!visible) CloseEdit();
    }

    private void EditNicknameChanged(string value)
    {
        _editNickname = value;
        _editNicknameError = null;
    }

    private void EditNumberChanged(string value)
    {
        _editNumber = value;
        _editNumberError = null;
    }

    private async Task RefreshEditAsync()
    {
        if (_editMethod is null || _refreshingEdit || !_editNeedsRefresh) return;
        var id = _editMethod.Id;
        var generation = _editGeneration;
        _refreshingEdit = true;
        await LoadAsync();
        if (generation != _editGeneration) return;
        _refreshingEdit = false;

        if (_methods is null)
        {
            _editError = "We couldn't refresh payment methods. Try refreshing again before saving.";
            return;
        }
        var current = _methods.Methods.SingleOrDefault(method => method.Id == id);
        if (current?.Version is null)
        {
            ShowUnavailableEdit();
            return;
        }
        _editMethod = current;
        _editNeedsRefresh = false;
        _editError = "Review the saved details and your draft before choosing whether to save again.";
    }

    private async Task SubmitEditAsync()
    {
        if (_editing || _editNeedsRefresh || _methods?.Role is not ("owner" or "editor") || _editMethod is not { Version: { } version } method)
            return;
        _editError = _editNumberError = _editNicknameError = null;
        if (_editNickname.Trim().Length > 100)
        {
            _editNicknameError = "Use at most 100 characters after trimming.";
            return;
        }

        var profile = ProfileId;
        var generation = ++_editGeneration;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _editCancellation = cancellation;
        var token = cancellation.Token;
        _editing = true;
        var sent = false;
        try
        {
            using var proofRequest = CardRequest(HttpMethod.Get, "api/auth/antiforgery");
            using var proofResponse = await Http.SendAsync(proofRequest, token);
            if (generation != _editGeneration) return;
            if (proofResponse.StatusCode == HttpStatusCode.Unauthorized) { CardSessionLost(profile); return; }
            proofResponse.EnsureSuccessStatusCode();
            var proof = await proofResponse.Content.ReadFromJsonAsync<CardProof>(cancellationToken: token);
            if (generation != _editGeneration) return;
            if (string.IsNullOrWhiteSpace(proof?.RequestToken)) throw new JsonException("Missing request proof.");

            using var request = CardRequest(HttpMethod.Put, $"api/budget-profiles/{profile}/payment-methods/{method.Id}");
            request.Headers.Add("X-CSRF-TOKEN", proof.RequestToken);
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
            request.Content = JsonContent.Create(new EditPaymentMethodRequest { Nickname = _editNickname, Number = method.Kind == "credit_card" ? _editNumber : null });
            sent = true;
            using var response = await Http.SendAsync(request, token);
            if (generation != _editGeneration) return;
            if (response.StatusCode == HttpStatusCode.Unauthorized) { CardSessionLost(profile); return; }
            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                ResetCardDraft();
                if (_methods is not null) _methods = _methods with { Role = "view_only" };
                return;
            }
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                ShowUnavailableEdit();
                await LoadAsync();
                return;
            }
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict)
            {
                var feedback = await response.Content.ReadFromJsonAsync<CardFeedback>(cancellationToken: token);
                if (generation == _editGeneration) ShowEditFeedback(response.StatusCode, feedback);
                return;
            }
            response.EnsureSuccessStatusCode();
            var updated = await response.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(cancellationToken: token);
            if (generation != _editGeneration) return;
            if (updated is null || updated.Id != method.Id || updated.Kind != method.Kind || string.IsNullOrWhiteSpace(updated.Version))
                throw new JsonException("Missing edited method details.");

            CloseEdit();
            _editSucceeded = true;
            _editNotice = "Payment method updated.";
            await LoadAsync();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            if (generation != _editGeneration) return;
            _editNeedsRefresh = sent;
            _editError = sent
                ? "We couldn't confirm whether your changes were saved. Refresh payment methods and review your draft."
                : "We couldn't prepare your request. Your changes weren't submitted. Please try again.";
        }
        finally
        {
            if (generation == _editGeneration) _editing = false;
            if (ReferenceEquals(_editCancellation, cancellation)) _editCancellation = null;
        }
    }

    // Comment ID: METHOD-172. Keeps field validation recoverable and blocks a stale edit until the list is refreshed.
    private void ShowEditFeedback(HttpStatusCode status, CardFeedback? feedback)
    {
        var errors = feedback?.Errors;
        _editNumberError = EditFieldMessage(errors, "Number");
        _editNicknameError = EditFieldMessage(errors, "Nickname");
        _editNeedsRefresh = EditFieldMessage(errors, "Version") is not null ||
            (status == HttpStatusCode.Conflict && (feedback?.Code == "stale_payment_method" || _editNumberError is null));
        _editError = _editNeedsRefresh
            ? "The saved details may have changed. Refresh payment methods and review your draft."
            : "Your changes weren't saved. Check the form and try again.";
    }

    // Comment ID: METHOD-173. Reads safe feedback for one edit field, regardless of JSON property casing.
    private static string? EditFieldMessage(Dictionary<string, string[]>? errors, string field) =>
        errors?.FirstOrDefault(error => error.Key.Equals(field, StringComparison.OrdinalIgnoreCase)).Value is { Length: > 0 } messages
            ? string.Join(" ", messages) : null;

    // Comment ID: METHOD-174. Discards the draft and reports that the selected method is unavailable.
    private void ShowUnavailableEdit()
    {
        CloseEdit();
        _editSucceeded = false;
        _editNotice = "This payment method is no longer available for editing.";
    }
}
