using System.Security.Cryptography;
using System.Text;
using FindMyCat.Core.Entities;
using FindMyCat.Core.Errors;
using FindMyCat.Core.Models;
using FindMyCat.Core.RepositoryContracts;
using FindMyCat.Core.Security;
using Microsoft.Extensions.Logging;

namespace FindMyCat.Core.Services;

public interface ICredentialService
{
    Task<CredentialStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    Task SetTraccarTokenAsync(string apiToken, CancellationToken cancellationToken = default);

    Task SetHologramKeyAsync(string apiKey, CancellationToken cancellationToken = default);

    Task SetHologramOrgIdAsync(string orgId, CancellationToken cancellationToken = default);

    Task SetGeolocationKeyAsync(string apiKey, CancellationToken cancellationToken = default);

    Task DeleteTraccarTokenAsync(CancellationToken cancellationToken = default);

    Task DeleteHologramKeyAsync(CancellationToken cancellationToken = default);

    Task DeleteHologramOrgIdAsync(CancellationToken cancellationToken = default);

    Task DeleteGeolocationKeyAsync(CancellationToken cancellationToken = default);

    Task<string?> GetTraccarTokenAsync(CancellationToken cancellationToken = default);

    Task<string?> GetHologramKeyAsync(CancellationToken cancellationToken = default);

    Task<string?> GetHologramOrgIdAsync(CancellationToken cancellationToken = default);

    Task<string?> GetGeolocationKeyAsync(CancellationToken cancellationToken = default);

    Task<string> RotateIngestKeyAsync(CancellationToken cancellationToken = default);

    Task SetIngestKeyAsync(string apiKey, CancellationToken cancellationToken = default);

    Task DeleteIngestKeyAsync(CancellationToken cancellationToken = default);

    Task<bool> ValidateIngestKeyAsync(string presentedKey, CancellationToken cancellationToken = default);
}

public sealed class CredentialService(
    ISharedCredentialRepository credentialRepository,
    ICredentialProtector protector,
    ITraccarCredentialChangeNotifier traccarCredentialChangeNotifier,
    ILogger<CredentialService> logger) : ICredentialService
{
    private const int IngestKeySizeBytes = 32;

    public async Task<CredentialStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var credential = await credentialRepository.GetAsync(cancellationToken);
        if (credential is null)
        {
            return CredentialStatus.None;
        }

        return new CredentialStatus(
            credential.TraccarApiTokenProtected is not null,
            credential.HologramApiKeyProtected is not null,
            credential.HologramOrgId is not null,
            credential.GeolocationApiKeyProtected is not null,
            credential.IngestApiKeyHash is not null);
    }

    public async Task SetTraccarTokenAsync(string apiToken, CancellationToken cancellationToken = default)
    {
        var credential = await GetOrCreateAsync(cancellationToken);
        credential.TraccarApiTokenProtected = protector.Encrypt(apiToken);
        await SaveAsync(credential, cancellationToken);
        traccarCredentialChangeNotifier.NotifyChanged();
    }

    public async Task SetHologramKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        var credential = await GetOrCreateAsync(cancellationToken);
        credential.HologramApiKeyProtected = protector.Encrypt(apiKey);
        await SaveAsync(credential, cancellationToken);
    }

    public async Task SetHologramOrgIdAsync(string orgId, CancellationToken cancellationToken = default)
    {
        var credential = await GetOrCreateAsync(cancellationToken);
        credential.HologramOrgId = orgId;
        await SaveAsync(credential, cancellationToken);
    }

    public async Task SetGeolocationKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        var credential = await GetOrCreateAsync(cancellationToken);
        credential.GeolocationApiKeyProtected = protector.Encrypt(apiKey);
        await SaveAsync(credential, cancellationToken);
    }

    public async Task DeleteTraccarTokenAsync(CancellationToken cancellationToken = default)
    {
        var credential = await credentialRepository.GetAsync(cancellationToken);
        if (credential?.TraccarApiTokenProtected is null)
        {
            throw new CredentialNotConfiguredException("Traccar API token");
        }

        credential.TraccarApiTokenProtected = null;
        await SaveAsync(credential, cancellationToken);
        traccarCredentialChangeNotifier.NotifyChanged();
    }

    public async Task DeleteHologramKeyAsync(CancellationToken cancellationToken = default)
    {
        var credential = await credentialRepository.GetAsync(cancellationToken);
        if (credential?.HologramApiKeyProtected is null)
        {
            throw new CredentialNotConfiguredException("Hologram API key");
        }

        credential.HologramApiKeyProtected = null;
        await SaveAsync(credential, cancellationToken);
    }

    public async Task DeleteHologramOrgIdAsync(CancellationToken cancellationToken = default)
    {
        var credential = await credentialRepository.GetAsync(cancellationToken);
        if (credential?.HologramOrgId is null)
        {
            throw new CredentialNotConfiguredException("Hologram organisation ID");
        }

        credential.HologramOrgId = null;
        await SaveAsync(credential, cancellationToken);
    }

    public async Task DeleteGeolocationKeyAsync(CancellationToken cancellationToken = default)
    {
        var credential = await credentialRepository.GetAsync(cancellationToken);
        if (credential?.GeolocationApiKeyProtected is null)
        {
            throw new CredentialNotConfiguredException("Google geolocation API key");
        }

        credential.GeolocationApiKeyProtected = null;
        await SaveAsync(credential, cancellationToken);
    }

    public async Task<string?> GetTraccarTokenAsync(CancellationToken cancellationToken = default)
    {
        var credential = await credentialRepository.GetAsync(cancellationToken);
        return Decrypt(credential?.TraccarApiTokenProtected, "Traccar API token");
    }

    public async Task<string?> GetHologramKeyAsync(CancellationToken cancellationToken = default)
    {
        var credential = await credentialRepository.GetAsync(cancellationToken);
        return Decrypt(credential?.HologramApiKeyProtected, "Hologram API key");
    }

    public async Task<string?> GetHologramOrgIdAsync(CancellationToken cancellationToken = default)
    {
        var credential = await credentialRepository.GetAsync(cancellationToken);
        return credential?.HologramOrgId;
    }

    public async Task<string?> GetGeolocationKeyAsync(CancellationToken cancellationToken = default)
    {
        var credential = await credentialRepository.GetAsync(cancellationToken);
        return Decrypt(credential?.GeolocationApiKeyProtected, "Google geolocation API key");
    }

    public async Task<string> RotateIngestKeyAsync(CancellationToken cancellationToken = default)
    {
        var apiKey = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(IngestKeySizeBytes));
        await SetIngestKeyAsync(apiKey, cancellationToken);
        return apiKey;
    }

    public async Task SetIngestKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        var credential = await GetOrCreateAsync(cancellationToken);
        credential.IngestApiKeyHash = HashIngestKey(apiKey);
        await SaveAsync(credential, cancellationToken);
    }

    public async Task DeleteIngestKeyAsync(CancellationToken cancellationToken = default)
    {
        var credential = await credentialRepository.GetAsync(cancellationToken);
        if (credential?.IngestApiKeyHash is null)
        {
            throw new CredentialNotConfiguredException("ingest API key");
        }

        credential.IngestApiKeyHash = null;
        await SaveAsync(credential, cancellationToken);
    }

    public async Task<bool> ValidateIngestKeyAsync(string presentedKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(presentedKey))
        {
            return false;
        }

        var credential = await credentialRepository.GetAsync(cancellationToken);
        if (credential?.IngestApiKeyHash is null)
        {
            return false;
        }

        byte[] expectedHash;
        try
        {
            expectedHash = Convert.FromBase64String(credential.IngestApiKeyHash);
        }
        catch (FormatException)
        {
            return false;
        }

        var presentedHash = SHA256.HashData(Encoding.UTF8.GetBytes(presentedKey));
        return CryptographicOperations.FixedTimeEquals(presentedHash, expectedHash);
    }

    private static string HashIngestKey(string apiKey) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey)));

    private string? Decrypt(string? ciphertext, string description)
    {
        if (string.IsNullOrWhiteSpace(ciphertext))
        {
            return null;
        }

        try
        {
            return protector.Decrypt(ciphertext);
        }
        catch (CryptographicException ex)
        {
            logger.LogWarning(ex,
                "Failed to decrypt stored {Credential}; the encryption key may be missing, rotated, or mismatched. Treating the credential as not configured.",
                description);
            return null;
        }
    }

    private async Task<SharedCredential> GetOrCreateAsync(CancellationToken cancellationToken) =>
        await credentialRepository.GetAsync(cancellationToken) ?? new SharedCredential { Id = SharedCredential.SingletonId, CreatedAt = DateTimeOffset.UtcNow };

    private Task SaveAsync(SharedCredential credential, CancellationToken cancellationToken)
    {
        credential.UpdatedAt = DateTimeOffset.UtcNow;
        return credentialRepository.UpsertAsync(credential, cancellationToken);
    }
}
