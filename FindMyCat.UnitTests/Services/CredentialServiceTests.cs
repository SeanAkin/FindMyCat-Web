using System.Security.Cryptography;
using FindMyCat.Core.Entities;
using FindMyCat.Core.Errors;
using FindMyCat.Core.RepositoryContracts;
using FindMyCat.Core.Security;
using FindMyCat.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace FindMyCat.UnitTests.Services;

public class CredentialServiceTests
{
    private readonly Mock<ISharedCredentialRepository> _repository = new();
    private readonly AesGcmCredentialProtector _protector =
        new(RandomNumberGenerator.GetBytes(AesGcmCredentialProtector.KeySizeBytes));
    private readonly Mock<ITraccarCredentialChangeNotifier> _traccarCredentialChangeNotifier = new();
    private readonly CredentialService _sut;

    public CredentialServiceTests()
    {
        _sut = new CredentialService(_repository.Object, _protector, _traccarCredentialChangeNotifier.Object, NullLogger<CredentialService>.Instance);
    }

    [Fact]
    public async Task GetStatusAsync_ReturnsNone_WhenNoRowExists()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((SharedCredential?)null);

        var status = await _sut.GetStatusAsync(TestContext.Current.CancellationToken);

        status.TraccarConfigured.ShouldBeFalse();
        status.HologramConfigured.ShouldBeFalse();
    }

    [Fact]
    public async Task GetStatusAsync_ReflectsWhichCredentialsArePresent()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential
            {
                TraccarApiTokenProtected = _protector.Encrypt("token"),
                HologramApiKeyProtected = null
            });

        var status = await _sut.GetStatusAsync(TestContext.Current.CancellationToken);

        status.TraccarConfigured.ShouldBeTrue();
        status.HologramConfigured.ShouldBeFalse();
    }

    [Fact]
    public async Task SetTraccarTokenAsync_EncryptsBeforeStoring_WhenNoRowExists()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((SharedCredential?)null);

        SharedCredential? saved = null;
        _repository.Setup(r => r.UpsertAsync(It.IsAny<SharedCredential>(), It.IsAny<CancellationToken>()))
            .Callback<SharedCredential, CancellationToken>((c, _) => saved = c)
            .Returns(Task.CompletedTask);

        await _sut.SetTraccarTokenAsync("secret-token", TestContext.Current.CancellationToken);

        saved.ShouldNotBeNull();
        saved.Id.ShouldBe(SharedCredential.SingletonId);
        saved.TraccarApiTokenProtected.ShouldNotBeNull();
        saved.TraccarApiTokenProtected.ShouldNotBe("secret-token");
        _protector.Decrypt(saved.TraccarApiTokenProtected).ShouldBe("secret-token");
    }

    [Fact]
    public async Task SetHologramKeyAsync_UpdatesExistingRow_WithoutTouchingTraccarToken()
    {
        var existingTraccar = _protector.Encrypt("existing-traccar");
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential { TraccarApiTokenProtected = existingTraccar });

        SharedCredential? saved = null;
        _repository.Setup(r => r.UpsertAsync(It.IsAny<SharedCredential>(), It.IsAny<CancellationToken>()))
            .Callback<SharedCredential, CancellationToken>((c, _) => saved = c)
            .Returns(Task.CompletedTask);

        await _sut.SetHologramKeyAsync("hologram-key", TestContext.Current.CancellationToken);

        saved.ShouldNotBeNull();
        saved.TraccarApiTokenProtected.ShouldBe(existingTraccar);
        saved.HologramApiKeyProtected.ShouldNotBeNull();
        _protector.Decrypt(saved.HologramApiKeyProtected).ShouldBe("hologram-key");
    }

    [Fact]
    public async Task DeleteTraccarTokenAsync_Throws_WhenNothingConfigured()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((SharedCredential?)null);

        await Should.ThrowAsync<CredentialNotConfiguredException>(
            () => _sut.DeleteTraccarTokenAsync(TestContext.Current.CancellationToken));

        _repository.Verify(r => r.UpsertAsync(It.IsAny<SharedCredential>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteHologramKeyAsync_ClearsOnlyHologram()
    {
        var traccar = _protector.Encrypt("traccar");
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential
            {
                TraccarApiTokenProtected = traccar,
                HologramApiKeyProtected = _protector.Encrypt("hologram")
            });

        SharedCredential? saved = null;
        _repository.Setup(r => r.UpsertAsync(It.IsAny<SharedCredential>(), It.IsAny<CancellationToken>()))
            .Callback<SharedCredential, CancellationToken>((c, _) => saved = c)
            .Returns(Task.CompletedTask);

        await _sut.DeleteHologramKeyAsync(TestContext.Current.CancellationToken);

        saved.ShouldNotBeNull();
        saved.HologramApiKeyProtected.ShouldBeNull();
        saved.TraccarApiTokenProtected.ShouldBe(traccar);
    }

    [Fact]
    public async Task GetTraccarTokenAsync_DecryptsStoredCiphertext()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential { TraccarApiTokenProtected = _protector.Encrypt("plaintext-token") });

        var token = await _sut.GetTraccarTokenAsync(TestContext.Current.CancellationToken);

        token.ShouldBe("plaintext-token");
    }

    [Fact]
    public async Task GetHologramKeyAsync_ReturnsNull_WhenNotConfigured()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential());

        var key = await _sut.GetHologramKeyAsync(TestContext.Current.CancellationToken);

        key.ShouldBeNull();
    }

    [Fact]
    public async Task GetTraccarTokenAsync_ReturnsNull_WhenKeyCannotDecryptCiphertext()
    {
        var otherKeyProtector = new AesGcmCredentialProtector(
            RandomNumberGenerator.GetBytes(AesGcmCredentialProtector.KeySizeBytes));
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential
            {
                TraccarApiTokenProtected = otherKeyProtector.Encrypt("token-from-old-key")
            });

        var token = await _sut.GetTraccarTokenAsync(TestContext.Current.CancellationToken);

        token.ShouldBeNull();
    }

    [Fact]
    public async Task SetTraccarTokenAsync_SignalsTraccarCredentialChange()
    {
        await _sut.SetTraccarTokenAsync("secret-token", TestContext.Current.CancellationToken);

        _traccarCredentialChangeNotifier.Verify(n => n.NotifyChanged(), Times.Once);
    }

    [Fact]
    public async Task DeleteTraccarTokenAsync_SignalsTraccarCredentialChange()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential { TraccarApiTokenProtected = _protector.Encrypt("traccar") });

        await _sut.DeleteTraccarTokenAsync(TestContext.Current.CancellationToken);

        _traccarCredentialChangeNotifier.Verify(n => n.NotifyChanged(), Times.Once);
    }

    [Fact]
    public async Task SetHologramKeyAsync_DoesNotSignalTraccarCredentialChange()
    {
        await _sut.SetHologramKeyAsync("secret-key", TestContext.Current.CancellationToken);

        _traccarCredentialChangeNotifier.Verify(n => n.NotifyChanged(), Times.Never);
    }

    [Fact]
    public async Task RotateIngestKeyAsync_ReturnsPlaintextButStoresOnlyAHash()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((SharedCredential?)null);

        SharedCredential? saved = null;
        _repository.Setup(r => r.UpsertAsync(It.IsAny<SharedCredential>(), It.IsAny<CancellationToken>()))
            .Callback<SharedCredential, CancellationToken>((c, _) => saved = c)
            .Returns(Task.CompletedTask);

        var apiKey = await _sut.RotateIngestKeyAsync(TestContext.Current.CancellationToken);

        apiKey.ShouldNotBeNullOrWhiteSpace();
        saved.ShouldNotBeNull();
        saved.IngestApiKeyHash.ShouldNotBeNull();
        saved.IngestApiKeyHash.ShouldNotContain(apiKey);
    }

    [Fact]
    public async Task ValidateIngestKeyAsync_AcceptsTheKeyItJustIssued()
    {
        SharedCredential? saved = null;
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => saved);
        _repository.Setup(r => r.UpsertAsync(It.IsAny<SharedCredential>(), It.IsAny<CancellationToken>()))
            .Callback<SharedCredential, CancellationToken>((c, _) => saved = c)
            .Returns(Task.CompletedTask);

        var apiKey = await _sut.RotateIngestKeyAsync(TestContext.Current.CancellationToken);

        (await _sut.ValidateIngestKeyAsync(apiKey, TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await _sut.ValidateIngestKeyAsync("not-the-key", TestContext.Current.CancellationToken)).ShouldBeFalse();
    }

    [Fact]
    public async Task ValidateIngestKeyAsync_ReturnsFalse_WhenNoKeyConfigured()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential());

        (await _sut.ValidateIngestKeyAsync("anything", TestContext.Current.CancellationToken)).ShouldBeFalse();
    }

    [Fact]
    public async Task DeleteIngestKeyAsync_Throws_WhenNothingConfigured()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential());

        await Should.ThrowAsync<CredentialNotConfiguredException>(
            () => _sut.DeleteIngestKeyAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetStatusAsync_ReflectsIngestKeyPresence()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential { IngestApiKeyHash = "aGFzaA==" });

        var status = await _sut.GetStatusAsync(TestContext.Current.CancellationToken);

        status.IngestConfigured.ShouldBeTrue();
        status.TraccarConfigured.ShouldBeFalse();
    }

    [Fact]
    public async Task GetStatusAsync_ReflectsHologramOrgAndGeolocationPresence()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential
            {
                HologramOrgId = "57606",
                GeolocationApiKeyProtected = _protector.Encrypt("geo-key")
            });

        var status = await _sut.GetStatusAsync(TestContext.Current.CancellationToken);

        status.HologramOrgIdConfigured.ShouldBeTrue();
        status.GeolocationConfigured.ShouldBeTrue();
        status.HologramConfigured.ShouldBeFalse();
    }

    [Fact]
    public async Task SetGeolocationKeyAsync_EncryptsBeforeStoring()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((SharedCredential?)null);

        SharedCredential? saved = null;
        _repository.Setup(r => r.UpsertAsync(It.IsAny<SharedCredential>(), It.IsAny<CancellationToken>()))
            .Callback<SharedCredential, CancellationToken>((c, _) => saved = c)
            .Returns(Task.CompletedTask);

        await _sut.SetGeolocationKeyAsync("geo-secret", TestContext.Current.CancellationToken);

        saved.ShouldNotBeNull();
        saved.GeolocationApiKeyProtected.ShouldNotBeNull();
        saved.GeolocationApiKeyProtected.ShouldNotBe("geo-secret");
        _protector.Decrypt(saved.GeolocationApiKeyProtected).ShouldBe("geo-secret");
    }

    [Fact]
    public async Task GetGeolocationKeyAsync_DecryptsStoredCiphertext()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential { GeolocationApiKeyProtected = _protector.Encrypt("geo-plain") });

        var key = await _sut.GetGeolocationKeyAsync(TestContext.Current.CancellationToken);

        key.ShouldBe("geo-plain");
    }

    [Fact]
    public async Task SetHologramOrgIdAsync_StoresAsPlainText()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((SharedCredential?)null);

        SharedCredential? saved = null;
        _repository.Setup(r => r.UpsertAsync(It.IsAny<SharedCredential>(), It.IsAny<CancellationToken>()))
            .Callback<SharedCredential, CancellationToken>((c, _) => saved = c)
            .Returns(Task.CompletedTask);

        await _sut.SetHologramOrgIdAsync("57606", TestContext.Current.CancellationToken);

        saved.ShouldNotBeNull();
        saved.HologramOrgId.ShouldBe("57606");
    }

    [Fact]
    public async Task GetHologramOrgIdAsync_ReturnsStoredValue()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential { HologramOrgId = "57606" });

        var orgId = await _sut.GetHologramOrgIdAsync(TestContext.Current.CancellationToken);

        orgId.ShouldBe("57606");
    }

    [Fact]
    public async Task DeleteGeolocationKeyAsync_Throws_WhenNothingConfigured()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential());

        await Should.ThrowAsync<CredentialNotConfiguredException>(
            () => _sut.DeleteGeolocationKeyAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DeleteHologramOrgIdAsync_Throws_WhenNothingConfigured()
    {
        _repository.Setup(r => r.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedCredential());

        await Should.ThrowAsync<CredentialNotConfiguredException>(
            () => _sut.DeleteHologramOrgIdAsync(TestContext.Current.CancellationToken));
    }
}
