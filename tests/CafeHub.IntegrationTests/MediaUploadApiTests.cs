using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Amazon.S3;
using Amazon.S3.Model;
using CafeHub.Application.Media.Contracts;
using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using static CafeHub.IntegrationTests.CriticalFlowScenario;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class MediaUploadApiTests(CafeHubAppFixture fixture)
    {
        private static readonly byte[] Png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        private static readonly byte[] OtherPng = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAFElEQVR42mP8z8AARAwMjDAGACcCAQA3f1J8AAAAAElFTkSuQmCC");
        private static readonly byte[] Pdf = "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n"u8.ToArray();

        [Fact]
        public async Task BrandingImage_PreSignedUpload_ConfirmAppliesFinalAndCleansReuploadedTemporary()
        {
            var tenant = fixture.Tenants[0];
            using var client = await LoginAsync(fixture, tenant);
            var upload = await InitiateAsync(
                client, tenant.Slug, "/api/v1/cafe-profile/logo/uploads", "image/png");

            Assert.StartsWith("http://", upload.UploadUrl, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("PUT", upload.Method);
            Assert.Equal("image/png", upload.Headers["Content-Type"]);
            Assert.Equal(CafeHubAppFixture.MediaMaxBytes, upload.MaxBytes);
            Assert.Contains("X-Amz-Expires=", upload.UploadUrl, StringComparison.OrdinalIgnoreCase);
            var expiresPart = upload.UploadUrl
                .Split('&')
                .Single(part => part.Contains("X-Amz-Expires=", StringComparison.OrdinalIgnoreCase));
            var expiresIndex = expiresPart.IndexOf("X-Amz-Expires=", StringComparison.OrdinalIgnoreCase);
            var expiresParam = expiresPart[(expiresIndex + "X-Amz-Expires=".Length)..];
            Assert.InRange(int.Parse(expiresParam), 295, 305);

            using (var uploadClient = new HttpClient())
            {
                using var put = await PutObjectAsync(uploadClient, upload, Png);
                Assert.True(put.IsSuccessStatusCode, $"Pre-signed PUT failed with {(int)put.StatusCode}.");
            }

            using var confirmResponse = await client.PostAsync(
                $"/t/{tenant.Slug}/api/v1/cafe-profile/logo/uploads/{upload.UploadId}/confirm",
                content: null);
            var profile = await ReadJsonAsync(confirmResponse, HttpStatusCode.OK);
            var finalKey = profile.GetProperty("logoMediaReference").GetString();
            Assert.False(string.IsNullOrWhiteSpace(finalKey));
            Assert.StartsWith($"tenants/{tenant.TenantId:D}/", finalKey);

            var storedUpload = await FindUploadAsync(tenant.Slug, upload.UploadId);
            Assert.Equal(MediaUploadStatus.Confirmed, storedUpload.Status);
            Assert.Equal(finalKey, storedUpload.FinalMediaKey);
            Assert.Equal(Png.Length, storedUpload.ConfirmedSizeBytes);
            Assert.Equal(
                Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Png)),
                storedUpload.ConfirmedSha256);
            Assert.False(await ExistsInS3Async(storedUpload.TemporaryMediaKey));
            Assert.True(await ExistsInS3Async(finalKey));

            using (var guest = fixture.CreateClient())
            using (var finalResponse = await guest.GetAsync($"/t/{tenant.Slug}/api/v1/guest/media/{finalKey}"))
            {
                Assert.Equal(HttpStatusCode.OK, finalResponse.StatusCode);
                Assert.Equal(Png, await finalResponse.Content.ReadAsByteArrayAsync());
            }

            using (var uploadClient = new HttpClient())
            {
                using var reupload = await PutObjectAsync(uploadClient, upload, OtherPng);
                Assert.True(reupload.IsSuccessStatusCode, $"Re-upload failed with {(int)reupload.StatusCode}.");
            }

            Assert.True(await ExistsInS3Async(storedUpload.TemporaryMediaKey));

            using (var guest = fixture.CreateClient())
            using (var finalResponse = await guest.GetAsync($"/t/{tenant.Slug}/api/v1/guest/media/{finalKey}"))
            {
                Assert.Equal(HttpStatusCode.OK, finalResponse.StatusCode);
                Assert.Equal(Png, await finalResponse.Content.ReadAsByteArrayAsync());
            }

            using (var scope = fixture.Services.CreateScope())
            {
                var runner = scope.ServiceProvider.GetRequiredService<IMediaUploadCleanupRunner>();
                await runner.RunOnceAsync(CancellationToken.None);
            }

            Assert.False(await ExistsInS3Async(storedUpload.TemporaryMediaKey));
            Assert.True(await ExistsInS3Async(finalKey));
            Assert.Equal(MediaUploadStatus.Confirmed, (await FindUploadAsync(tenant.Slug, upload.UploadId)).Status);
        }

        [Fact]
        public async Task BrandingImage_RejectsWrongTypeAndOversizedUploadsAtConfirmation()
        {
            var tenant = fixture.Tenants[0];
            using var client = await LoginAsync(fixture, tenant);
            var before = await GetLogoReferenceAsync(client, tenant.Slug);

            var wrongType = await InitiateAsync(
                client, tenant.Slug, "/api/v1/cafe-profile/logo/uploads", "image/png");
            using (var uploadClient = new HttpClient())
            using (var put = await PutObjectAsync(uploadClient, wrongType, Pdf))
            {
                Assert.True(put.IsSuccessStatusCode);
            }

            using (var confirm = await client.PostAsync(
                $"/t/{tenant.Slug}/api/v1/cafe-profile/logo/uploads/{wrongType.UploadId}/confirm",
                content: null))
            {
                Assert.Equal(HttpStatusCode.BadRequest, confirm.StatusCode);
                var problem = await ReadJsonAsync(confirm, HttpStatusCode.BadRequest);
                Assert.Equal("Media.InvalidFile", problem.GetProperty("code").GetString());
            }

            var wrongUpload = await FindUploadAsync(tenant.Slug, wrongType.UploadId);
            Assert.Equal(MediaUploadStatus.Pending, wrongUpload.Status);
            Assert.False(await ExistsInS3Async(wrongUpload.TemporaryMediaKey));
            Assert.False(await ExistsInS3Async(wrongUpload.FinalMediaKey));
            Assert.Equal(before, await GetLogoReferenceAsync(client, tenant.Slug));

            var oversized = await InitiateAsync(
                client, tenant.Slug, "/api/v1/cafe-profile/logo/uploads", "image/png");
            var oversizedBytes = new byte[CafeHubAppFixture.MediaMaxBytes + 1];
            Png.CopyTo(oversizedBytes, 0);
            using (var uploadClient = new HttpClient())
            using (var put = await PutObjectAsync(uploadClient, oversized, oversizedBytes))
            {
                Assert.True(put.IsSuccessStatusCode);
            }

            using (var confirm = await client.PostAsync(
                $"/t/{tenant.Slug}/api/v1/cafe-profile/logo/uploads/{oversized.UploadId}/confirm",
                content: null))
            {
                Assert.Equal(HttpStatusCode.BadRequest, confirm.StatusCode);
                var problem = await ReadJsonAsync(confirm, HttpStatusCode.BadRequest);
                Assert.Equal("Media.TooLarge", problem.GetProperty("code").GetString());
            }

            var oversizedUpload = await FindUploadAsync(tenant.Slug, oversized.UploadId);
            Assert.Equal(MediaUploadStatus.Pending, oversizedUpload.Status);
            Assert.False(await ExistsInS3Async(oversizedUpload.TemporaryMediaKey));
            Assert.False(await ExistsInS3Async(oversizedUpload.FinalMediaKey));
            Assert.Equal(before, await GetLogoReferenceAsync(client, tenant.Slug));

            using var badInitiate = await client.PostAsJsonAsync(
                $"/t/{tenant.Slug}/api/v1/cafe-profile/logo/uploads",
                new { contentType = "application/pdf" });
            Assert.Equal(HttpStatusCode.BadRequest, badInitiate.StatusCode);
            Assert.Equal(
                "Media.ContentTypeNotAllowed",
                (await ReadJsonAsync(badInitiate, HttpStatusCode.BadRequest)).GetProperty("code").GetString());
        }

        [Fact]
        public async Task MenuImport_PreSignedUploadConfirmCreatesAnUploadedSession()
        {
            var tenant = fixture.Tenants[1];
            using var client = await LoginAsync(fixture, tenant);
            var upload = await InitiateAsync(
                client, tenant.Slug, "/api/v1/menu/imports/uploads", "application/pdf");

            using (var uploadClient = new HttpClient())
            using (var put = await PutObjectAsync(uploadClient, upload, Pdf))
            {
                Assert.True(put.IsSuccessStatusCode);
            }

            using var confirm = await client.PostAsync(
                $"/t/{tenant.Slug}/api/v1/menu/imports/uploads/{upload.UploadId}/confirm",
                content: null);
            var session = await ReadJsonAsync(confirm, HttpStatusCode.Created);
            var sessionId = session.GetProperty("id").GetGuid();
            Assert.Equal("Uploaded", session.GetProperty("status").GetString());

            var storedUpload = await FindUploadAsync(tenant.Slug, upload.UploadId);
            Assert.Equal(MediaUploadStatus.Confirmed, storedUpload.Status);
            Assert.False(await ExistsInS3Async(storedUpload.TemporaryMediaKey));
            Assert.True(await ExistsInS3Async(storedUpload.FinalMediaKey));

            using var scope = fixture.Services.CreateScope();
            var db = await CafeHubAppFixture.CreateTenantDbContextAsync(scope.ServiceProvider, tenant.Slug);
            var storedSession = await db.MenuImportSessions.AsNoTracking().SingleAsync(item => item.Id == sessionId);
            Assert.Equal(storedUpload.FinalMediaKey, storedSession.MediaKey);
            Assert.StartsWith($"tenants/{tenant.TenantId:D}/", storedUpload.TemporaryMediaKey);
        }

        [Fact]
        public async Task UploadApis_DenyCrossTenantTamperedExpiredAndMalformedRequests()
        {
            var ownerTenant = fixture.Tenants[0];
            var otherTenant = fixture.Tenants[1];
            using var ownerClient = await LoginAsync(fixture, ownerTenant);
            using var otherClient = await LoginAsync(fixture, otherTenant);

            var crossTenant = await InitiateAsync(
                ownerClient, ownerTenant.Slug, "/api/v1/cafe-profile/logo/uploads", "image/png");
            using (var response = await otherClient.PostAsync(
                $"/t/{otherTenant.Slug}/api/v1/cafe-profile/logo/uploads/{crossTenant.UploadId}/confirm",
                content: null))
            {
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            }

            Assert.Equal(MediaUploadStatus.Pending, (await FindUploadAsync(ownerTenant.Slug, crossTenant.UploadId)).Status);

            var tampered = await InitiateAsync(
                ownerClient, ownerTenant.Slug, "/api/v1/cafe-profile/logo/uploads", "image/png");
            var tamperedUrl = TamperSignature(tampered.UploadUrl);
            using (var uploadClient = new HttpClient())
            using (var request = new HttpRequestMessage(HttpMethod.Put, tamperedUrl))
            {
                request.Content = new ByteArrayContent(Png);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                using var response = await uploadClient.SendAsync(request);
                var tamperedBody = await response.Content.ReadAsStringAsync();
                Assert.False(
                    response.IsSuccessStatusCode,
                    $"A tampered pre-signed URL must be refused; got {(int)response.StatusCode}: {tamperedBody}");
            }

            using (var confirm = await ownerClient.PostAsync(
                $"/t/{ownerTenant.Slug}/api/v1/cafe-profile/logo/uploads/{tampered.UploadId}/confirm",
                content: null))
            {
                Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);
                Assert.Equal(
                    "Media.UploadNotReady",
                    (await ReadJsonAsync(confirm, HttpStatusCode.Conflict)).GetProperty("code").GetString());
            }

            var expired = await InitiateAsync(
                ownerClient, ownerTenant.Slug, "/api/v1/cafe-profile/logo/uploads", "image/png");
            using (var uploadClient = new HttpClient())
            using (var put = await PutObjectAsync(uploadClient, expired, Png))
            {
                Assert.True(put.IsSuccessStatusCode);
            }

            using (var scope = fixture.Services.CreateScope())
            {
                var db = await CafeHubAppFixture.CreateTenantDbContextAsync(scope.ServiceProvider, ownerTenant.Slug);
                var past = DateTimeOffset.UtcNow;
                await db.MediaUploads
                    .Where(item => item.Id == expired.UploadId)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(item => item.CreatedAt, past.AddMinutes(-10))
                        .SetProperty(item => item.ExpiresAt, past.AddMinutes(-1)));
            }

            using (var confirm = await ownerClient.PostAsync(
                $"/t/{ownerTenant.Slug}/api/v1/cafe-profile/logo/uploads/{expired.UploadId}/confirm",
                content: null))
            {
                Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);
                Assert.Equal(
                    "Media.UploadExpired",
                    (await ReadJsonAsync(confirm, HttpStatusCode.Conflict)).GetProperty("code").GetString());
            }

            var expiredUpload = await FindUploadAsync(ownerTenant.Slug, expired.UploadId);
            Assert.Equal(MediaUploadStatus.Pending, expiredUpload.Status);
            Assert.False(await ExistsInS3Async(expiredUpload.TemporaryMediaKey));

            using var malformed = await ownerClient.PostAsJsonAsync(
                $"/t/{ownerTenant.Slug}/api/v1/cafe-profile/logo/uploads",
                new { contentType = "not-a-mime" });
            Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        }

        [Fact]
        public async Task ExistingMultipartLogoUpload_StillWorksOnTheS3Provider()
        {
            var tenant = fixture.Tenants[1];
            using var client = await LoginAsync(fixture, tenant);
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(Png);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(file, "File", "logo.png");

            using var response = await client.PutAsync(
                $"/t/{tenant.Slug}/api/v1/cafe-profile/logo", form);
            var profile = await ReadJsonAsync(response, HttpStatusCode.OK);
            var logoKey = profile.GetProperty("logoMediaReference").GetString();
            Assert.False(string.IsNullOrWhiteSpace(logoKey));
            Assert.True(await ExistsInS3Async(logoKey));

            using var guest = fixture.CreateClient();
            using var media = await guest.GetAsync($"/t/{tenant.Slug}/api/v1/guest/media/{logoKey}");
            Assert.Equal(HttpStatusCode.OK, media.StatusCode);
            Assert.Equal(Png, await media.Content.ReadAsByteArrayAsync());
        }

        private async Task<UploadResponse> InitiateAsync(
            HttpClient client, string slug, string path, string contentType)
        {
            using var response = await client.PostAsJsonAsync(
                $"/t/{slug}{path}",
                new { contentType });
            var json = await ReadJsonAsync(response, HttpStatusCode.OK);
            var headers = json.GetProperty("headers")
                .Deserialize<Dictionary<string, string>>()!
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
            return new UploadResponse(
                json.GetProperty("uploadId").GetGuid(),
                json.GetProperty("uploadUrl").GetString()!,
                json.GetProperty("method").GetString()!,
                headers,
                json.GetProperty("expiresAt").GetDateTimeOffset(),
                json.GetProperty("maxBytes").GetInt64());
        }

        private static async Task<HttpResponseMessage> PutObjectAsync(
            HttpClient client, UploadResponse upload, byte[] content)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, upload.UploadUrl);
            request.Content = new ByteArrayContent(content);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(upload.Headers["Content-Type"]);
            return await client.SendAsync(request);
        }

        private async Task<string?> GetLogoReferenceAsync(HttpClient client, string slug)
        {
            using var response = await client.GetAsync($"/t/{slug}/api/v1/cafe-profile");
            var profile = await ReadJsonAsync(response, HttpStatusCode.OK);
            return profile.GetProperty("logoMediaReference").GetString();
        }

        private static async Task<JsonElement> ReadJsonAsync(
            HttpResponseMessage response, HttpStatusCode expectedStatus)
        {
            var body = await response.Content.ReadAsStringAsync();
            if (response.StatusCode != expectedStatus)
            {
                throw new InvalidOperationException(
                    $"Expected HTTP {(int)expectedStatus} but received {(int)response.StatusCode}: {body}");
            }

            using var document = JsonDocument.Parse(body);
            return document.RootElement.Clone();
        }

        private async Task<MediaUpload> FindUploadAsync(string slug, Guid uploadId)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CafeHubAppFixture.CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            return await db.MediaUploads.AsNoTracking().SingleAsync(item => item.Id == uploadId);
        }

        private async Task<bool> ExistsInS3Async(string key)
        {
            var s3 = fixture.Services.GetRequiredService<IAmazonS3>();
            try
            {
                await s3.GetObjectMetadataAsync(new GetObjectMetadataRequest
                {
                    BucketName = CafeHubAppFixture.S3Bucket,
                    Key = key,
                });
                return true;
            }
            catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                return false;
            }
        }

        private static string TamperSignature(string url)
        {
            var marker = "X-Amz-Signature=";
            var index = url.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            Assert.True(index >= 0);
            var valueStart = index + marker.Length;
            var valueEnd = url.IndexOf('&', valueStart);
            var lastIndex = (valueEnd < 0 ? url.Length : valueEnd) - 1;
            var replacement = url[lastIndex] == '0' ? '1' : '0';
            return url[..lastIndex] + replacement + url[(lastIndex + 1)..];
        }

        private sealed record UploadResponse(
            Guid UploadId,
            string UploadUrl,
            string Method,
            IReadOnlyDictionary<string, string> Headers,
            DateTimeOffset ExpiresAt,
            long MaxBytes);
    }
}
