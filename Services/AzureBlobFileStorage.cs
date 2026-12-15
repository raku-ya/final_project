using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using Azure;
using Microsoft.Extensions.Options;

namespace FinalProject.Services
{
    public sealed class AzureBlobFileStorage : IFileStorage
    {
        private readonly BlobServiceClient _blobServiceClient;
        private readonly BlobContainerClient _containerClient;
        private readonly AzureFileStorageOptions _options;
        private readonly SemaphoreSlim _delegationKeyLock = new(1, 1);
        private UserDelegationKey? _cachedDelegationKey;
        private DateTimeOffset _delegationKeyExpiresAt;

        public AzureBlobFileStorage(
            BlobServiceClient blobServiceClient,
            IOptions<AzureFileStorageOptions> options)
        {
            _blobServiceClient = blobServiceClient;
            _options = options.Value;
            _containerClient = blobServiceClient.GetBlobContainerClient(
                _options.ContainerName);
        }

        public async Task UploadAsync(
            string blobName,
            ReadOnlyMemory<byte> content,
            string contentType,
            CancellationToken cancellationToken = default)
        {
            var blob = _containerClient.GetBlobClient(blobName);
            using var stream = new MemoryStream(content.ToArray(), writable: false);

            await blob.UploadAsync(
                stream,
                new BlobUploadOptions
                {
                    HttpHeaders = new BlobHttpHeaders
                    {
                        ContentType = contentType,
                        ContentDisposition = "inline",
                        CacheControl = $"private, max-age={_options.ReadSasDurationMinutes * 60}"
                    }
                },
                cancellationToken);
        }

        public async Task ValidateContainerIsPrivateAsync(
            CancellationToken cancellationToken = default)
        {
            if (_containerClient.Uri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException(
                    "Azure Blob Storage must use an HTTPS endpoint.");
            }

            var properties = await _containerClient.GetPropertiesAsync(
                cancellationToken: cancellationToken);

            if (properties.Value.PublicAccess is not null and not PublicAccessType.None)
            {
                throw new InvalidOperationException(
                    $"Azure Blob container '{_options.ContainerName}' must have public access disabled.");
            }
        }

        public async Task<Uri> GetReadUriAsync(
            string blobName,
            CancellationToken cancellationToken = default)
        {
            var blob = _containerClient.GetBlobClient(blobName);
            var now = DateTimeOffset.UtcNow;
            var builder = new BlobSasBuilder
            {
                BlobContainerName = _options.ContainerName,
                BlobName = blobName,
                Resource = "b",
                StartsOn = now.AddMinutes(-5),
                ExpiresOn = now.AddMinutes(_options.ReadSasDurationMinutes),
                Protocol = SasProtocol.Https
            };
            builder.SetPermissions(BlobSasPermissions.Read);

            if (_blobServiceClient.CanGenerateAccountSasUri)
                return blob.GenerateSasUri(builder);

            var delegationKey = await GetDelegationKeyAsync(now, cancellationToken);
            var sas = builder
                .ToSasQueryParameters(
                    delegationKey,
                    _blobServiceClient.AccountName)
                .ToString();

            var uriBuilder = new UriBuilder(blob.Uri)
            {
                Query = sas
            };

            return uriBuilder.Uri;
        }

        public async Task DeleteIfExistsAsync(
            string blobName,
            CancellationToken cancellationToken = default)
        {
            var blob = _containerClient.GetBlobClient(blobName);
            await blob.DeleteIfExistsAsync(
                DeleteSnapshotsOption.IncludeSnapshots,
                cancellationToken: cancellationToken);
        }

        private async Task<UserDelegationKey> GetDelegationKeyAsync(
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            if (_cachedDelegationKey != null &&
                _delegationKeyExpiresAt > now.AddMinutes(5))
            {
                return _cachedDelegationKey;
            }

            await _delegationKeyLock.WaitAsync(cancellationToken);

            try
            {
                now = DateTimeOffset.UtcNow;

                if (_cachedDelegationKey != null &&
                    _delegationKeyExpiresAt > now.AddMinutes(5))
                {
                    return _cachedDelegationKey;
                }

                var startsOn = now.AddMinutes(-5);
                var expiresOn = now.AddHours(1);
                Response<UserDelegationKey> response =
                    await _blobServiceClient.GetUserDelegationKeyAsync(
                        startsOn,
                        expiresOn,
                        cancellationToken);

                _cachedDelegationKey = response.Value;
                _delegationKeyExpiresAt = response.Value.SignedExpiresOn;
                return _cachedDelegationKey;
            }
            finally
            {
                _delegationKeyLock.Release();
            }
        }
    }
}
