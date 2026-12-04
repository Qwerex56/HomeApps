using System.Security.Cryptography;
using System.Text;
using HomeApps.BuildingBlocks.Domain.Errors;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Application.Events.RegisterWebhook;
using Jarvis.Domain.Events;
using Jarvis.Infrastructure.Events;

namespace Jarvis.Api.Tests;

/// <summary>household-events S4 without a database: webhook signing, registration guards and delivery bookkeeping.</summary>
public sealed class ExternalWebhookUnitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Signature_is_hmac_sha256_over_timestamp_dot_body_and_changes_with_the_body()
    {
        const string secret = "whsec-test";
        const string body = "{\"type\":\"wanted\"}";

        var signature = WebhookSender.Sign(secret, "1796385600", body);

        var expected = "sha256=" + Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes("1796385600." + body)));
        Assert.Equal(expected, signature);
        Assert.NotEqual(signature, WebhookSender.Sign(secret, "1796385600", body + " "));
        Assert.NotEqual(signature, WebhookSender.Sign(secret, "1796385601", body));
        Assert.NotEqual(signature, WebhookSender.Sign("other", "1796385600", body));
    }

    [Theory]
    [InlineData("http://example.com/hook")]
    [InlineData("http://127.0.0.1/hook")]
    [InlineData("https://127.0.0.1/hook")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://[::ffff:127.0.0.1]/hook")]
    [InlineData("https://localhost/hook")]
    [InlineData("https://service.localhost/hook")]
    [InlineData("https://user:pass@example.com/hook")]
    public async Task Registration_refuses_internal_and_non_https_addresses(string url)
    {
        var (handler, webhooks) = Handler();

        var result = await handler.Handle(Command(url: url, host: new Uri(url).Host), default);

        Assert.True(result.IsFailed);
        Assert.Equal("jarvis.invalid_webhook_url", result.Errors[0].Metadata[AppError.CodeKey]);
        Assert.Empty(webhooks.Webhooks);
    }

    [Fact]
    public async Task Registration_refuses_an_address_off_the_approved_host()
    {
        var (handler, webhooks) = Handler();

        var result = await handler.Handle(Command(url: "https://evil.example.org/hook", host: "example.com"), default);

        Assert.Equal("jarvis.webhook_host_mismatch", result.Errors[0].Metadata[AppError.CodeKey]);
        Assert.Empty(webhooks.Webhooks);
    }

    [Fact]
    public async Task Registration_without_the_account_consent_is_refused()
    {
        var (handler, webhooks) = Handler();

        var result = await handler.Handle(Command(scope: "ACCOUNT", account: false), default);

        Assert.Equal("jarvis.events_consent_required", result.Errors[0].Metadata[AppError.CodeKey]);
        Assert.Empty(webhooks.Webhooks);
    }

    [Fact]
    public async Task Registration_for_a_household_the_grant_does_not_cover_is_refused()
    {
        var (handler, webhooks) = Handler();

        var result = await handler.Handle(Command(scope: "HOUSEHOLD", household: Guid.NewGuid()), default);

        Assert.Equal("jarvis.events_consent_required", result.Errors[0].Metadata[AppError.CodeKey]);
        Assert.Empty(webhooks.Webhooks);
    }

    [Fact]
    public async Task Registration_stores_only_a_hash_and_an_encrypted_secret_and_returns_a_generated_secret_once()
    {
        var (handler, webhooks) = Handler();

        var result = await handler.Handle(Command(), default);

        Assert.True(result.IsSuccess);
        var stored = Assert.Single(webhooks.Webhooks);
        var secret = result.Value.Secret;
        Assert.NotNull(secret);
        Assert.Equal(secret, new PlainSecrets().Unprotect(stored.EncryptedSecret));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret!))), stored.SecretHash);
        Assert.Null(WebhookView.Of(stored).Secret);
    }

    [Fact]
    public void Webhook_without_location_consent_never_wants_location_events()
    {
        var webhook = Webhook(allowLocation: false);

        Assert.False(webhook.Wants("Household", Household, null, "where", isLocation: true));
        Assert.True(webhook.Wants("Household", Household, null, "wanted", isLocation: false));
    }

    [Fact]
    public void Webhook_with_location_consent_wants_location_events()
    {
        var webhook = Webhook(allowLocation: true);

        Assert.True(webhook.Wants("Household", Household, null, "where", isLocation: true));
    }

    [Fact]
    public void Webhook_wants_only_its_scope_household_and_its_chosen_types()
    {
        var webhook = Webhook(types: ["wanted"]);

        Assert.True(webhook.Wants("Household", Household, null, "wanted", false));
        Assert.False(webhook.Wants("Household", Household, null, "other", false));
        Assert.False(webhook.Wants("Household", Guid.NewGuid(), null, "wanted", false));
        Assert.False(webhook.Wants("Account", null, webhook.UserId, "wanted", false));
    }

    [Fact]
    public void Disabled_webhook_wants_nothing()
    {
        var webhook = Webhook();
        for (var i = 0; i < EventWebhook.MaxFailures; i++)
        {
            webhook.DeliveryFailed("no");
        }

        Assert.False(webhook.Wants("Household", Household, null, "wanted", false));
    }

    [Fact]
    public void A_successful_delivery_resets_the_failure_streak_so_the_webhook_stays_on()
    {
        var webhook = Webhook();
        for (var i = 0; i < EventWebhook.MaxFailures - 1; i++)
        {
            webhook.DeliveryFailed("no");
        }

        webhook.Delivered();
        var switched = webhook.DeliveryFailed("no");

        Assert.False(switched);
        Assert.True(webhook.Enabled);
        Assert.Equal(1, webhook.ConsecutiveFailures);
    }

    [Fact]
    public void Error_text_kept_on_the_webhook_is_capped()
    {
        var webhook = Webhook();

        webhook.DeliveryFailed(new string('x', EventWebhook.MaxErrorLength + 100));

        Assert.Equal(EventWebhook.MaxErrorLength, webhook.LastError!.Length);
    }

    [Fact]
    public void Public_https_receiver_passes_the_literal_address_check()
    {
        Assert.True(new SsrfGuard().Allows(new Uri("https://93.184.216.34/hook")));
        Assert.False(new SsrfGuard().Allows(new Uri("https://[::1]/hook")));
    }

    private const string Host = "example.com";
    private static readonly Guid Household = Guid.NewGuid();
    private static readonly Guid User = Guid.NewGuid();

    private static (RegisterWebhookHandler Handler, FakeEventWebhookRepository Webhooks) Handler()
    {
        var webhooks = new FakeEventWebhookRepository();
        var roles = new FakeHouseholdRoles();
        roles.Set[(Household, User)] = HouseholdRole.Owner;
        var handler = new RegisterWebhookHandler(webhooks, new SsrfGuard(), new PlainSecrets(), roles, new FixedTime(Now));
        return (handler, webhooks);
    }

    private static RegisterWebhookCommand Command(
        string url = "https://example.com/hook", string host = Host, string scope = "HOUSEHOLD", Guid? household = null, bool account = true)
    {
        var grant = new ExternalGrant(Guid.NewGuid(), Location: false, Account: account, [Household]);
        return new RegisterWebhookCommand(User, "app", grant, host, url, null, scope, household ?? (scope == "HOUSEHOLD" ? Household : null), null);
    }

    private static EventWebhook Webhook(bool allowLocation = false, string[]? types = null) => EventWebhook.Register(
        User, Guid.NewGuid(), "app", "https://example.com/hook", "hash", "encrypted", EventScope.Household, Household,
        allowLocation, types ?? [], Now);

    /// <summary>Stands in for the data protection key ring: the handler only needs a reversible value.</summary>
    private sealed class PlainSecrets : IWebhookSecrets
    {
        public string Protect(string secret) => "enc:" + secret;

        public string Unprotect(string encrypted) => encrypted[4..];
    }
}
