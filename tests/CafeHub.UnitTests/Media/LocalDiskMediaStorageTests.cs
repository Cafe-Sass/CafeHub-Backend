using System.Security.Cryptography;
using System.Text;
using CafeHub.Application.Media;
using CafeHub.Infrastructure.Media;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Media
{
    public sealed class LocalDiskMediaStorageTests : IDisposable
    {
        private readonly string rootPath;

        public LocalDiskMediaStorageTests()
        {
            rootPath = Path.Combine(Path.GetTempPath(), "cafehub-media-tests", Guid.NewGuid().ToString("N"));
        }

        public void Dispose()
        {
            if (Directory.Exists(rootPath))
            {
                Directory.Delete(rootPath, recursive: true);
            }
        }

        private LocalDiskMediaStorage CreateStorage(int maxBytes = MediaOptions.DefaultMaxBytes)
        {
            var options = new MediaOptions
            {
                RootPath = rootPath,
                MaxBytes = maxBytes,
                Local = new MediaLocalOptions
                {
                    SigningKey = "0123456789abcdef0123456789abcdef",
                },
            };

            return new LocalDiskMediaStorage(
                options,
                NullLogger<LocalDiskMediaStorage>.Instance,
                new HmacLocalMediaUploadSignature(options));
        }

        private static MemoryStream Content(string value)
        {
            return new MemoryStream(Encoding.UTF8.GetBytes(value));
        }

        private IReadOnlyList<string> StoredFiles()
        {
            return Directory.Exists(rootPath)
                ? Directory.GetFiles(rootPath, "*", SearchOption.AllDirectories)
                : Array.Empty<string>();
        }

        [Fact]
        public async Task SaveAsync_WritesTheFileUnderTheKeyAndReportsItsHash()
        {
            var storage = CreateStorage();
            var key = MediaKey.Create(MediaScope.Platform);
            var payload = Encoding.UTF8.GetBytes("bank transfer receipt");

            var result = await storage.SaveAsync(key, new MemoryStream(payload), CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(payload.Length, result.Value.Size);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(payload)), result.Value.Sha256);
            var storedPath = Path.Combine(rootPath, "platform", key.Id);
            Assert.True(File.Exists(storedPath));
            Assert.Equal(payload, await File.ReadAllBytesAsync(storedPath));
        }

        [Fact]
        public async Task SaveAsync_ForATenantScope_WritesUnderTheTenantFolder()
        {
            var storage = CreateStorage();
            var tenantId = Guid.NewGuid();
            var key = MediaKey.Create(MediaScope.ForTenant(tenantId));

            await storage.SaveAsync(key, Content("logo"), CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(rootPath, "tenants", tenantId.ToString("D"), key.Id)));
        }

        [Fact]
        public async Task SaveAsync_TwiceForTheSameKey_DoesNotOverwrite()
        {
            var storage = CreateStorage();
            var key = MediaKey.Create(MediaScope.Platform);
            await storage.SaveAsync(key, Content("first"), CancellationToken.None);

            var result = await storage.SaveAsync(key, Content("second"), CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(MediaErrors.KeyExistsCode, result.Error!.Code);
            await using var stream = await storage.OpenAsync(key, CancellationToken.None);
            using var reader = new StreamReader(stream!);
            Assert.Equal("first", await reader.ReadToEndAsync());
        }

        [Fact]
        public async Task SaveAsync_WithContentOverTheLimit_FailsAndLeavesNoFile()
        {
            var storage = CreateStorage(MediaOptions.MinMaxBytes);
            var key = MediaKey.Create(MediaScope.Platform);
            var oversized = new byte[MediaOptions.MinMaxBytes + 1];

            var result = await storage.SaveAsync(key, new MemoryStream(oversized), CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(MediaErrors.TooLargeCode, result.Error!.Code);
            Assert.False(await storage.ExistsAsync(key, CancellationToken.None));
            Assert.Empty(StoredFiles());
        }

        [Fact]
        public async Task SaveAsync_WithContentAtTheLimit_Succeeds()
        {
            var storage = CreateStorage(MediaOptions.MinMaxBytes);
            var key = MediaKey.Create(MediaScope.Platform);
            var content = new byte[MediaOptions.MinMaxBytes];

            var result = await storage.SaveAsync(key, new MemoryStream(content), CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(MediaOptions.MinMaxBytes, result.Value.Size);
        }

        [Fact]
        public async Task SaveAsync_WithEmptyContent_FailsAndLeavesNoFile()
        {
            var storage = CreateStorage();
            var key = MediaKey.Create(MediaScope.Platform);

            var result = await storage.SaveAsync(key, new MemoryStream(), CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(MediaErrors.InvalidFileCode, result.Error!.Code);
            Assert.Empty(StoredFiles());
        }

        [Fact]
        public async Task OpenAsync_ForAMissingKey_ReturnsNull()
        {
            var storage = CreateStorage();

            var stream = await storage.OpenAsync(MediaKey.Create(MediaScope.Platform), CancellationToken.None);

            Assert.Null(stream);
        }

        [Fact]
        public async Task ExistsAsync_And_DeleteAsync_ReflectTheStoredFile()
        {
            var storage = CreateStorage();
            var key = MediaKey.Create(MediaScope.Platform);
            await storage.SaveAsync(key, Content("receipt"), CancellationToken.None);

            Assert.True(await storage.ExistsAsync(key, CancellationToken.None));
            Assert.True(await storage.DeleteAsync(key, CancellationToken.None));
            Assert.False(await storage.DeleteAsync(key, CancellationToken.None));
            Assert.False(await storage.ExistsAsync(key, CancellationToken.None));
        }

        [Fact]
        public async Task SaveAsync_WhenTheContentStreamFails_LeavesNoFile()
        {
            var storage = CreateStorage();
            var key = MediaKey.Create(MediaScope.Platform);

            var result = await storage.SaveAsync(key, new FailingStream(), CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(MediaErrors.StorageFailedCode, result.Error!.Code);
            Assert.Empty(StoredFiles());
        }

        [Fact]
        public async Task CopyAsync_CopiesServerSideWithoutOverwritingTheDestination()
        {
            var storage = CreateStorage();
            var source = MediaKey.Create(MediaScope.Platform);
            var destination = MediaKey.Create(MediaScope.Platform);
            await storage.SaveAsync(source, Content("first"), CancellationToken.None);

            var copied = await storage.CopyAsync(source, destination, CancellationToken.None);

            Assert.True(copied.IsSuccess);
            Assert.Equal(
                await File.ReadAllBytesAsync(Path.Combine(rootPath, "platform", source.Id)),
                await File.ReadAllBytesAsync(Path.Combine(rootPath, "platform", destination.Id)));

            var overwrite = await storage.CopyAsync(source, destination, CancellationToken.None);

            Assert.Equal(MediaErrors.KeyExists(), overwrite.Error);
            await using var stream = await storage.OpenAsync(destination, CancellationToken.None);
            using var reader = new StreamReader(stream!);
            Assert.Equal("first", await reader.ReadToEndAsync());
        }

        [Fact]
        public async Task CopyAsync_WithAMissingSource_IsNotReady()
        {
            var storage = CreateStorage();

            var result = await storage.CopyAsync(
                MediaKey.Create(MediaScope.Platform),
                MediaKey.Create(MediaScope.Platform),
                CancellationToken.None);

            Assert.Equal(MediaErrors.UploadNotReady(), result.Error);
            Assert.Empty(StoredFiles());
        }

        [Fact]
        public async Task CreateUploadUrlAsync_ReturnsASignedTenantPathWithTheRequiredHeader()
        {
            var storage = CreateStorage();
            var tenantId = Guid.NewGuid();
            var key = MediaKey.Create(MediaScope.ForTenant(tenantId));
            var uploadId = Guid.NewGuid();
            var expiresAt = new DateTimeOffset(2027, 1, 2, 10, 5, 0, TimeSpan.Zero);

            var result = await storage.CreateUploadUrlAsync(
                new CafeHub.Application.Media.Contracts.MediaUploadUrlRequest(
                    key, uploadId, tenantId, "cafe-one", "PUT", "image/png", 1024, expiresAt),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.StartsWith(
                $"/t/cafe-one/api/v1/media/uploads/{uploadId:D}/content?expires={expiresAt.ToUnixTimeSeconds()}&signature=",
                result.Value.Url,
                StringComparison.Ordinal);
            Assert.Equal("PUT", result.Value.Method);
            Assert.Equal("image/png", result.Value.Headers["Content-Type"]);
        }

        private sealed class FailingStream : Stream
        {
            private bool written;

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush()
            {
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                throw new IOException("The content stream failed.");
            }

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                if (written)
                {
                    throw new IOException("The content stream failed.");
                }

                written = true;
                buffer.Span[0] = 0x01;

                return ValueTask.FromResult(1);
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
